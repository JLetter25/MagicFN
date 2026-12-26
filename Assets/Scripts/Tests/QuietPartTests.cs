using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Abilities of real cards that neither a test nor a test game had used before, each used once as its text says.</summary>
    public sealed class QuietPartTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string name) => RealTwoFacedCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);
        private static CardDefinition Named(string name, int power, int toughness, string subtype = "Beast") => MockDecks.Creature(name, "{G}", subtype, power, toughness);
        private static CardDefinition Artifact(string name, int cost = 1) => MockDecks.Card(name, "{" + cost + "}", "Artifact", "");

        private static void AnswerAll(TestGame game, int option = 0)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(option);
                else game.ResolveStack();
            }
        }

        /// <summary>Lets everything resolve. Each question gets the first of these words that one of its answers contains, or else its first answer.</summary>
        private static void Finish(TestGame game, params string[] wanted)
        {
            game.Notice();
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null)
                {
                    game.ResolveStack();
                    continue;
                }
                var options = game.Options;
                game.Choose(System.Math.Max(0, wanted.Select(w => options.FindIndex(o => o.Contains(w))).Where(o => o >= 0).DefaultIfEmpty(0).First()));
            }
        }

        /// <summary>The others pass until this player may act.</summary>
        private static void HandOver(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        private static void EmptyHand(TestGame game, int player) =>
            Effects(game).MoveCards(game.Player(player).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Library);

        private static bool CanUse(TestGame game, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, card.ControllerId).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId);

        private static void Kill(TestGame game, params CardInstance[] cards)
        {
            Effects(game).Destroy(cards.Select(c => c.InstanceId).ToList());
            Finish(game);
        }

        /// <summary>Goes on until this turn and step, and answers everything with its first answer.</summary>
        private static void GoTo(TestGame game, TurnStep step, int player)
        {
            for (var i = 0; i < 200 && !game.State.IsGameOver && !(game.State.Step == step && game.State.ActivePlayerId == player && game.State.Stack.Count == 0 && game.State.PendingChoice == null); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else if (game.State.Decision == DecisionType.Priority) game.Pass();
                else game.AdvanceTo(step, player);
            }
        }

        private static bool IsAttacking(TestGame game, CardInstance card) => game.State.Combat.Attackers.Any(a => a.CardId == card.InstanceId);

        /// <summary>A player gets control of a permanent for as long as an Aura is there.</summary>
        private static void Take(TestGame game, int player, CardInstance card)
        {
            Effects(game).Attach(game.Put(player, Aura("Enchant permanent\nYou control enchanted permanent.")).InstanceId, card.InstanceId);
            game.Notice();
        }

        /// <summary>Answers all questions, before anything else resolves.</summary>
        private static void Answer(TestGame game, params string[] wanted)
        {
            for (var i = 0; i < 30 && game.State.PendingChoice != null; i++)
            {
                var options = game.Options;
                game.Choose(System.Math.Max(0, wanted.Select(w => options.FindIndex(o => o.Contains(w))).Where(o => o >= 0).DefaultIfEmpty(0).First()));
            }
        }

        /// <summary>A player casts a free instant, so that whatever counts spells sees one.</summary>
        private static TestGame CastFree(TestGame game, int player)
        {
            HandOver(game, player);
            game.Cast(player, Instant("You gain 1 life.", "{0}"), "");
            return game;
        }

        /// <summary>Answers until nobody is asked any more, and checks before each answer that nothing has happened yet.</summary>
        private static string AnswerFirst(TestGame game, System.Func<bool> isUntouched, params string[] wanted)
        {
            var asked = new System.Collections.Generic.List<int>();
            while (game.State.PendingChoice != null)
            {
                Assert.That(isUntouched(), Is.True, "Nothing happens before everybody has chosen.");
                if (asked.Count == 0 || asked[asked.Count - 1] != game.State.DecisionPlayerId) asked.Add(game.State.DecisionPlayerId);
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => wanted.Any(o.Contains))));
            }
            return string.Join(",", asked);
        }

        /// <summary>A player casts a card from a hand or another place, with these choices.</summary>
        private static CardInstance Play(TestGame game, int player, CardInstance card, string mana, string option = null, int? x = null, params GameTarget[] targets) =>
            PlayFace(game, player, card, 0, mana, option, x, targets);

        private static CardInstance Play(TestGame game, int player, CardDefinition card, string mana, params GameTarget[] targets) =>
            Play(game, player, game.Put(player, card, ZoneType.Hand), mana, null, null, targets);

        /// <summary>The same for the other half or side of a card.</summary>
        private static CardInstance PlayFace(TestGame game, int player, CardInstance card, int face, string mana, string option = null, int? x = null, params GameTarget[] targets)
        {
            game.GiveMana(player, mana);
            HandOver(game, player);
            game.Submit(new CastSpell(player, card.InstanceId, face, targets, option: option, x: x));
            return card;
        }

        private static CardInstance Second(TestGame game, int player, CardDefinition card, string mana, params GameTarget[] targets) =>
            PlayFace(game, player, game.Put(player, card, ZoneType.Hand), 1, mana, null, null, targets);

        /// <summary>A permanent that lies there with its other side up.</summary>
        private static CardInstance Turned(TestGame game, int player, CardDefinition card)
        {
            var permanent = game.Put(player, card);
            Effects(game).Transform(permanent.InstanceId);
            permanent.SummoningSickness = false;
            return permanent;
        }

        private static int Tokens(TestGame game, int player, string name = null) => game.Player(player).Battlefield.Count(c => c.IsToken && (name == null || c.Name == name));

        private static void FillHand(TestGame game, int player, int cards)
        {
            EmptyHand(game, player);
            for (var i = 0; i < cards; i++) game.Put(player, Forest, ZoneType.Hand);
        }

        private static CardInstance Equip(TestGame game, int player, CardDefinition equipment, CardInstance creature)
        {
            var card = game.Put(player, equipment);
            Effects(game).Attach(card.InstanceId, creature.InstanceId);
            return card;
        }

        /// <summary>Uses an ability, pays for it with this mana, and lets everything resolve.</summary>
        private static void Spend(TestGame game, CardInstance card, string text, string mana, GameTarget? target = null, params string[] answers)
        {
            game.GiveMana(card.ControllerId, mana);
            HandOver(game, card.ControllerId);
            if (target == null) game.Use(card.ControllerId, card, text);
            else game.Use(card.ControllerId, card, text, target.Value);
            Finish(game, answers);
        }

        private static CardDefinition Spell(string kind) => kind switch
        {
            "creature" => Named("Wolf", 2, 2, "Wolf"),
            "red creature" => MockDecks.Creature("Imp", "{R}", "Imp", 2, 2),
            "sliver" => MockDecks.Creature("Crawler", "{G}", "Sliver", 2, 2),
            "artifact" => Artifact("Ring"),
            "enchantment" => MockDecks.Card("Charm", "{G}", "Enchantment", ""),
            "aura" => MockDecks.Card("Halo", "{G}", "Enchantment — Aura", "Enchant creature"),
            "equipment" => MockDecks.Card("Club", "{1}", "Artifact — Equipment", "Equip {1}"),
            "instant" => Instant("You gain 5 life."),
            _ => Sorcery("You gain 5 life."),
        };

        // ---------------------------------------------------------------- The same sentence on many cards

        private static readonly string[] AllKinds = { "creature", "red creature", "artifact", "enchantment", "aura", "equipment", "instant", "sorcery" };

        /// <summary>Whether a counterspell works on a spell of this kind.</summary>
        private static bool CanCounter(TestGame game, string kind)
        {
            if (kind == "aura" && !game.Player(0).Battlefield.Any(c => c.IsCreature)) game.Put(0, Named("Host", 3, 3));
            var life = game.Player(0).Life;
            var target = kind == "aura" ? new[] { On(game.Player(0).Battlefield.First(c => c.IsCreature)) } : new GameTarget[0];
            var spell = Play(game, 0, Spell(kind), "WUBRGCC", target);
            Play(game, 1, TestCards.Counterspell, "UU", On(spell));
            Finish(game);
            return spell.Zone == ZoneType.Graveyard && game.Player(0).Life == life;
        }

        [Test]
        public void SpellsThatCannotBeCountered()
        {
            var cards = new[]
            {
                (Card: Real("Rhythm of the Wild"), Kinds: "creature,red creature"),
                (Card: Real("Chimil, the Inner Sun"), Kinds: string.Join(",", AllKinds)),
                (Card: Real("Destiny Spinner"), Kinds: "creature,red creature,enchantment,aura"),
                (Card: Real("Allosaurus Shepherd"), Kinds: "creature,enchantment,aura,instant,sorcery"),
                (Card: Real("Frenzied Baloth"), Kinds: "creature,red creature"),
                (Card: Real("Lier, Disciple of the Drowned"), Kinds: string.Join(",", AllKinds)),
                (Card: Real("Surrak Dragonclaw"), Kinds: "creature,red creature"),
                (Card: Real("Prowling Serpopard"), Kinds: "creature,red creature"),
            };
            var wrong = cards.SelectMany(c => AllKinds.Where(kind =>
            {
                var game = new TestGame(2).Main();
                game.Put(0, c.Card);
                return CanCounter(game, kind) == c.Kinds.Split(',').Contains(kind);
            }).Select(kind => c.Card.Name + ": " + kind));
            Assert.That(string.Join("; ", wrong), Is.Empty);
        }

        [Test]
        public void TheGhostOfAHermitProtectsNoncreatureSpells()
        {
            foreach (var kind in AllKinds)
            {
                var game = new TestGame(2).Main();
                var hermit = Turned(game, 0, Two("Malevolent Hermit"));
                Assert.That((hermit.Name, CanCounter(game, kind)), Is.EqualTo(("Benevolent Geist", kind.Contains("creature"))), kind);
            }
        }

        [Test]
        public void OnlyTheNextSpellOfTheTurnCannotBeCountered()
        {
            var game = new TestGame(2).Main();
            var village = game.Put(0, Real("Mistrise Village"));
            Spend(game, village, "can't be countered", "U");
            Assert.That((CanCounter(game, "creature"), CanCounter(game, "creature")), Is.EqualTo((false, true)));
            var domri = game.Put(0, Real("Domri, Anarch of Bolas"));
            Effects(game).AddCounters(domri.InstanceId, "loyalty", 4);
            Spend(game, domri, "can't be countered", "", null, "{R}");
            Assert.That(string.Join(",", AllKinds.Where(k => !CanCounter(game, k))), Is.EqualTo("creature,red creature"), "For the whole turn.");
            game = new TestGame(2).Main();
            Play(game, 0, Real("Overmaster"), "R");
            Finish(game);
            Assert.That((CanCounter(game, "creature"), CanCounter(game, "sorcery"), CanCounter(game, "sorcery")), Is.EqualTo((true, false, true)));
        }

        /// <summary>The kinds of spells that this player may cast now.</summary>
        private static string Castable(TestGame game, int player)
        {
            if (!game.Player(player).Battlefield.Any(c => c.IsCreature)) game.Put(player, Named("Host", 3, 3));
            HandOver(game, player);
            game.GiveMana(player, "WUBRGCC");
            var cards = AllKinds.Append("sliver").Select(kind => (kind, card: game.Put(player, Spell(kind), ZoneType.Hand))).ToList();
            var casts = LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().Select(c => c.CardId).ToList();
            return string.Join(",", cards.Where(c => casts.Contains(c.card.InstanceId)).Select(c => c.kind));
        }

        [Test]
        public void SpellsAsThoughTheyHadFlash()
        {
            var all = string.Join(",", AllKinds) + ",sliver";
            var cards = new[]
            {
                (Card: Real("Valley Floodcaller"), Kinds: "artifact,enchantment,aura,equipment,instant,sorcery"),
                (Card: Real("Leyline of Anticipation"), Kinds: all),
                (Card: Real("High Fae Trickster"), Kinds: all),
                (Card: Real("Vedalken Orrery"), Kinds: all),
                (Card: Real("Sigarda's Aid"), Kinds: "aura,equipment,instant"),
                (Card: Real("Shimmer Myr"), Kinds: "artifact,equipment,instant"),
                (Card: Real("Yeva, Nature's Herald"), Kinds: "creature,instant,sliver"),
                (Card: Real("Skittering Cicada"), Kinds: "artifact,equipment,instant"),
                (Card: Real("Vivien, Champion of the Wilds"), Kinds: "creature,red creature,instant,sliver"),
                (Card: Real("Wizards of Thay"), Kinds: "instant,sorcery"),
                (Card: Real("Quick Sliver"), Kinds: "instant,sliver"),
            };
            foreach (var (card, kinds) in cards)
            {
                var game = new TestGame(2).Main();
                game.Put(0, card);
                var others = game.Put(1, Forest);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.Pass();
                Assert.That(Castable(game, 0), Is.EqualTo(kinds), card.Name);
            }
        }

        [Test]
        public void QuickSliverHelpsEverybodyWithSlivers()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Quick Sliver"));
            Assert.That(Castable(game, 1), Is.EqualTo("instant,sliver"));
        }

        [Test]
        public void FlashForOneTurn()
        {
            var all = string.Join(",", AllKinds) + ",sliver";
            var game = new TestGame(2).Main();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Pass();
            Assert.That(Castable(game, 0), Is.EqualTo("instant"));
            Spend(game, game.Put(0, Real("Emergence Zone")), "flash", "C");
            game.Pass();
            Assert.That(Castable(game, 0), Is.EqualTo(all));

            game = new TestGame(2).Main(1);
            Play(game, 0, Real("Borne Upon a Wind"), "UC");
            Finish(game);
            game.Pass();
            Assert.That(Castable(game, 0), Is.EqualTo(all));

            game = new TestGame(2).Main(1);
            Spend(game, game.Put(0, Real("Alchemist's Refuge")), "flash", "GU");
            game.Pass();
            Assert.That(Castable(game, 0), Is.EqualTo(all));

            game = new TestGame(2).Main(1);
            Turned(game, 0, Two("Heliod, the Radiant Dawn"));
            game.Pass();
            Assert.That(Castable(game, 0), Is.EqualTo(all));

            game = new TestGame(2).Main();
            var teferi = game.Put(0, Real("Teferi, Time Raveler"));
            Effects(game).AddCounters(teferi.InstanceId, "loyalty", 4);
            Spend(game, teferi, "sorcery", "");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Pass();
            Assert.That(Castable(game, 0), Is.EqualTo("instant,sorcery"));
        }

        [Test]
        public void WhoSeesTheTopOfALibrary()
        {
            var hidden = new[]
            {
                Real("Bolas's Citadel"), Real("Mystic Forge"), Real("Realmwalker"), Real("The Reality Chip"), Real("Augur of Autumn"), Real("Elven Chorus"), Real("Traveling Chocobo"),
                Real("Crystal Skull, Isu Spyglass"), Real("One with the Multiverse"), Real("Eladamri, Korvecdal"), Real("Thundermane Dragon"), Real("Sigarda, Font of Blessings"),
                Real("Fortune Teller's Talent"), Real("Glarb, Calamity's Augur"), Real("Korlessa, Scale Singer"), Real("Vizier of the Menagerie"), Real("Emperor Mihail II"),
                Real("Hakoda, Selfless Commander"), Real("Mm'menon, the Right Hand"), Real("Assemble the Players"),
            };
            foreach (var card in hidden)
            {
                var game = new TestGame(3).Main();
                game.Put(1, card);
                Assert.That(string.Join(";", game.State.TopCardViews.Select(v => v.PlayerId + " by " + v.ViewerId)), Is.EqualTo("1 by 1"), card.Name);
            }
            foreach (var card in new[] { Real("Oracle of Mul Daya"), Real("Courser of Kruphix"), Real("Conspicuous Snoop") })
            {
                var game = new TestGame(3).Main();
                game.Put(1, card);
                var views = game.State.TopCardViews.ToList();
                Assert.That((views.Count, views[0].PlayerId, views[0].ViewerId == null), Is.EqualTo((1, 1, true)), card.Name);
            }
        }

        [Test]
        public void TheCaseOfTheLockedHothouseShowsTheTopOnceItIsSolved()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Case of the Locked Hothouse"));
            for (var i = 0; i < 7; i++) game.Put(0, Forest);
            Assert.That(game.State.TopCardViews.Any(), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.State.TopCardViews.Count(), Is.EqualTo(1), "Seven lands at the end of the turn solve it.");
            game.PutOnTop(0, Bear);
            game.AdvanceTo(TurnStep.Draw, 0);
            var bear = game.PutOnTop(0, Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var top = game.PutOnTop(0, Bear);
            game.GiveMana(0, "GC");
            game.Submit(new CastSpell(0, top.InstanceId));
        }

        /// <summary>The mana that a player gets from tapping something once.</summary>
        private static string ManaFrom(TestGame game, CardInstance card, params string[] answers)
        {
            game.Player(card.ControllerId).ManaPool.Clear();
            HandOver(game, card.ControllerId);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, card.ControllerId).OfType<TapForMana>().First(t => t.CardId == card.InstanceId));
            Answer(game, answers);
            var pool = game.Player(card.ControllerId).ManaPool;
            return string.Concat("WUBRGC".Select((c, i) => new string(c, pool[(ManaType)i])));
        }

        [Test]
        public void LandsAndCreaturesThatGiveMoreMana()
        {
            TestGame With(CardDefinition card, out CardInstance forest, out CardInstance elf, out CardInstance theirs)
            {
                var game = new TestGame(2).Main();
                game.Put(0, card);
                forest = game.Put(0, Forest);
                elf = game.Put(0, TestCards.WithStats(MockDecks.Card("Elf", "{G}", "Creature \u2014 Elf Druid", "{T}: Add {G}."), "1", "1"));
                theirs = game.Put(1, Forest);
                return game;
            }
            var cards = new[]
            {
                (Card: Real("Badgermole Cub"), Expected: "G,GG,G"), (Card: Real("Mana Reflection"), Expected: "GG,GG,G"), (Card: Real("Zendikar Resurgent"), Expected: "GG,G,G"),
                (Card: Real("Leyline of Abundance"), Expected: "G,GG,G"), (Card: Real("Heartbeat of Spring"), Expected: "GG,G,GG"), (Card: Real("Nirkana Revenant"), Expected: "G,G,G"),
            };
            foreach (var (card, expected) in cards)
            {
                var game = With(card, out var forest, out var elf, out var theirs);
                Assert.That(string.Join(",", new[] { forest, elf, theirs }.Select(c => ManaFrom(game, c))), Is.EqualTo(expected), card.Name);
            }
            var swamps = new TestGame(2).Main();
            swamps.Put(0, Real("Nirkana Revenant"));
            Assert.That(ManaFrom(swamps, swamps.Put(0, MockDecks.BasicLand('B'))), Is.EqualTo("BB"));
        }

        [Test]
        public void AurasOnLandsGiveMoreMana()
        {
            var game = new TestGame(2).Main();
            CardInstance Land(CardDefinition aura, params string[] answers)
            {
                var land = game.Put(0, Forest);
                Play(game, 0, aura, "GGGCC", On(land));
                Finish(game, answers);
                return land;
            }
            Assert.That(ManaFrom(game, Land(Real("Utopia Sprawl"), "Red")), Is.EqualTo("RG"));
            Assert.That(ManaFrom(game, Land(Real("Fertile Ground")), "Blue", "{U}"), Is.EqualTo("UG"));
            Assert.That(ManaFrom(game, Land(Real("Overgrowth"))), Is.EqualTo("GGG"));
            Assert.That(ManaFrom(game, Land(Real("Wolfwillow Haven"))), Is.EqualTo("GG"));
        }

        [Test]
        public void AbilitiesOfCreaturesThatHaveJustCome()
        {
            foreach (var card in new[] { Real("Thousand-Year Elixir"), Real("Tyvar, Jubilant Brawler"), Real("Shang-Chi, Master of Kung Fu") })
            {
                var game = new TestGame(2).Main();
                var healer = game.Cast(0, Creature(1, 1, "{T}: You gain 1 life."), "G");
                Finish(game);
                Assert.That(CanUse(game, healer), Is.False, card.Name);
                game.Put(0, card);
                Assert.That(CanUse(game, healer), Is.True, card.Name);
                game.Use(0, healer, "gain 1 life");
                Finish(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(41));
                var theirs = game.Put(1, Creature(1, 1, "{T}: You gain 1 life."));
                theirs.SummoningSickness = true;
                Assert.That(CanUse(game, theirs), Is.False, "Only your own creatures.");
            }
        }

        [Test]
        public void NinjasReplaceAnAttackerThatWasNotBlocked()
        {
            var ninjas = new[]
            {
                (Card: Real("Fallen Shinobi"), Mana: "UBCC"), (Card: Real("Nashi, Moon Sage's Scion"), Mana: "BCCC"), (Card: Real("Prosperous Thief"), Mana: "UC"), (Card: Real("Silent-Blade Oni"), Mana: "UBCCCC"),
                (Card: Real("Silver-Fur Master"), Mana: "UB"), (Card: Real("Ink-Eyes, Servant of Oni"), Mana: "BBCCC"), (Card: Real("Mistblade Shinobi"), Mana: "U"), (Card: Real("Ninja of the Deep Hours"), Mana: "UC"),
                (Card: Real("Sakashima's Student"), Mana: "UC"), (Card: Real("Moon-Circuit Hacker"), Mana: "U"), (Card: Real("Orochi Soul-Reaver"), Mana: "BCCC"), (Card: Real("Throat Slitter"), Mana: "BCC"),
                (Card: Real("Mist-Syndicate Naga"), Mana: "UCC"), (Card: Real("Yuriko, the Tiger's Shadow"), Mana: "UB"),
            };
            foreach (var (card, mana) in ninjas)
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                game.Put(1, Named("Guard", 1, 1));
                for (var i = 0; i < 3; i++) game.PutOnTop(1, Forest);
                var ninja = game.Put(0, card, ZoneType.Hand);
                game.GiveMana(0, mana);
                Assert.That(CanUse(game, ninja), Is.False, "Not before the blocks.");
                game.Fight(bear, At(1));
                game.GiveMana(0, mana);
                game.Use(0, ninja, "injutsu");
                Answer(game);
                Assert.That((bear.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 0)), card.Name);
                Answer(game);
                for (var i = 0; i < 20 && ninja.Zone != ZoneType.Battlefield; i++) { if (game.State.PendingChoice != null) game.Choose(0); else game.PassAround(); }
                Assert.That((ninja.IsTapped, IsAttacking(game, ninja)), Is.EqualTo((true, true)), card.Name);
                var power = ninja.Power;
                var life = game.Player(1).Life;
                for (var i = 0; i < 20 && game.State.Step < TurnStep.CombatDamage; i++) game.PassAround();
                Assert.That(life - game.Player(1).Life, Is.GreaterThanOrEqualTo(power), card.Name);
            }
        }

        [Test]
        public void YurikoComesFromTheCommandZoneAsWell()
        {
            var game = new TestGame(3).Main();
            var bear = game.Put(0, Bear);
            var yuriko = game.Put(0, Real("Yuriko, the Tiger's Shadow"), ZoneType.Command, isCommander: true);
            game.Fight(bear, At(1));
            game.GiveMana(0, "UB");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == yuriko.InstanceId));
            Finish(game);
            var top = game.PutOnTop(0, Named("Top", 3, 3));
            Assert.That((yuriko.Zone, IsAttacking(game, yuriko)), Is.EqualTo((ZoneType.Battlefield, true)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Finish(game);
            Assert.That((top.Zone, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((ZoneType.Hand, 38, 39)), "One damage, and each opponent loses the mana value of 1.");
        }

        // ---------------------------------------------------------------- Places 1 to 1,000

        [Test]
        public void ATappedManaVaultHurtsInTheDrawStep([Values] bool isPaid)
        {
            var game = new TestGame(2).Main();
            var vault = game.Put(0, Real("Mana Vault"));
            vault.IsTapped = true;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            if (isPaid) game.GiveMana(0, "CCCC");
            while (game.State.PendingChoice == null && game.State.Step == TurnStep.Upkeep) game.Pass();
            if (isPaid) game.Say("Pay");
            else if (game.State.PendingChoice != null) game.Say("Don't");
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((vault.IsTapped, game.Player(0).Life), Is.EqualTo((!isPaid, isPaid ? 40 : 39)));
        }

        [Test]
        public void CreaturesThatComeBackWhenTheyDie()
        {
            var spells = new[]
            {
                (Card: Two("Malakir Rebirth"), Life: 38, Counters: 0, Power: 2, Treasures: 0), (Card: Real("Undying Malice"), Life: 40, Counters: 1, Power: 3, Treasures: 0),
                (Card: Real("Feign Death"), Life: 40, Counters: 1, Power: 3, Treasures: 0), (Card: Real("Fake Your Own Death"), Life: 40, Counters: 0, Power: 2, Treasures: 1),
                (Card: Real("Undying Evil"), Life: 40, Counters: 1, Power: 3, Treasures: 0),
            };
            foreach (var spell in spells)
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(1, Bear);
                Play(game, 0, spell.Card, "BC", On(bear));
                Finish(game);
                Kill(game, bear);
                Assert.That((bear.Zone, bear.ControllerId, bear.IsTapped || spell.Card.Name == "Undying Evil", Counters(bear), bear.Power), Is.EqualTo((ZoneType.Battlefield, 1, true, spell.Counters, spell.Power)), spell.Card.Name);
                Assert.That((game.Player(0).Life, Tokens(game, 0) + Tokens(game, 1)), Is.EqualTo((spell.Life, spell.Treasures)), spell.Card.Name);
                Kill(game, bear);
                Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard), "It is a new creature.");
            }
        }

        [Test]
        public void EiganjoHitsAnAttackerFromTheHand()
        {
            var game = new TestGame(2).Main();
            var eiganjo = game.Put(1, Real("Eiganjo, Seat of the Empire"), ZoneType.Hand);
            game.Put(1, TestCards.WithStats(MockDecks.Card("Hero", "{W}", "Legendary Creature \u2014 Human", ""), "1", "1"));
            var (giant, idle) = (game.Put(0, Named("Giant", 4, 4)), game.Put(0, Named("Idle", 1, 1)));
            game.Fight(giant, At(1));
            HandOver(game, 1);
            game.GiveMana(1, "WC");
            var index = eiganjo.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("4 damage"));
            game.AssertRejected(new ActivateAbility(1, eiganjo.InstanceId, index, new[] { On(idle) }), "");
            game.Use(1, eiganjo, "4 damage", On(giant));
            Assert.That((eiganjo.Zone, game.Player(1).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, 0)), "It costs {1} less for the legendary creature.");
            Finish(game);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void MinasTirithDrawsAfterAnAttackOfTwo([Values(1, 2)] int attackers)
        {
            var game = new TestGame(2).Main();
            var city = game.Put(0, Real("Minas Tirith"));
            var bears = Enumerable.Range(0, attackers).Select(i => game.Put(0, Bear)).ToList();
            game.Attack(bears.Select(b => (b, At(1))).ToArray());
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "WC");
            Assert.That(CanUse(game, city), Is.EqualTo(attackers == 2));
            if (attackers < 2) return;
            var hand = game.Player(0).Hand.Count;
            Spend(game, city, "Draw a card", "");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void HarnfelTurnsCardsIntoOthers()
        {
            var game = new TestGame(2).Main();
            var horn = Turned(game, 0, Two("Birgi, God of Storytelling"));
            FillHand(game, 0, 1);
            var top = new[] { game.PutOnTop(0, Bear), game.PutOnTop(0, Bear) };
            Spend(game, horn, "Discard a card", "");
            Assert.That((game.Player(0).Hand.Count, top.All(c => c.Zone == ZoneType.Exile)), Is.EqualTo((0, true)));
            Play(game, 0, top[1], "GC");
            Finish(game);
            Assert.That(top[1].Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GC");
            game.AssertRejected(new CastSpell(0, top[0].InstanceId), "");
        }

        [Test]
        public void EscapeTunnelHelpsSmallCreatures()
        {
            var game = new TestGame(2).Main();
            var tunnel = game.Put(0, Real("Escape Tunnel"));
            var (bear, giant, guard) = (game.Put(0, Bear), game.Put(0, Named("Giant", 3, 3)), game.Put(1, Named("Guard", 1, 1)));
            var index = tunnel.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("can't be blocked"));
            game.AssertRejected(new ActivateAbility(0, tunnel.InstanceId, index, new[] { On(giant) }), "");
            Spend(game, tunnel, "can't be blocked", "", On(bear));
            game.Attack((bear, At(1)), (giant, At(1)));
            game.PassAround();
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<DeclareBlockers>().Any(), Is.True);
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(guard.InstanceId, bear.InstanceId)), "");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(guard.InstanceId, giant.InstanceId)));
        }

        [Test]
        public void TemplesOfTheGodsTurnBack()
        {
            var game = new TestGame(2).Main();
            var temple = Turned(game, 0, Two("Ojer Taq, Deepest Foundation"));
            Assert.That(temple.Name, Is.EqualTo("Temple of Civilization"));
            var bears = Enumerable.Range(0, 3).Select(i => game.Put(0, Bear)).ToList();
            game.GiveMana(0, "WCC");
            Assert.That(CanUse(game, temple), Is.False, "Nobody has attacked.");
            game.Attack(bears.Select(b => (b, At(1))).ToArray());
            game.GiveMana(0, "WCC");
            Assert.That(CanUse(game, temple), Is.False, "Only at the time of a sorcery.");
            game.AdvanceTo(TurnStep.PostcombatMain);
            Spend(game, temple, "Transform", "WCC");
            Assert.That(temple.Name, Is.EqualTo("Ojer Taq, Deepest Foundation"));

            game = new TestGame(2).Main();
            temple = Turned(game, 0, Two("Ojer Axonil, Deepest Might"));
            game.Cast(0, TestCards.LightningBolt, "R", At(1));
            Finish(game);
            game.GiveMana(0, "RCC");
            Assert.That(CanUse(game, temple), Is.False, "Three damage are not enough.");
            game.Cast(0, TestCards.LightningBolt, "R", At(0));
            Finish(game);
            Spend(game, temple, "Transform", "");
            Assert.That(temple.Name, Is.EqualTo("Ojer Axonil, Deepest Might"));

            game = new TestGame(2).Main();
            temple = Turned(game, 0, Two("Ojer Kaslem, Deepest Growth"));
            for (var i = 0; i < 8; i++) game.Put(0, Forest);
            game.GiveMana(0, "GCC");
            Assert.That(CanUse(game, temple), Is.False, "Nine permanents are not enough.");
            game.Put(0, Forest);
            Spend(game, temple, "Transform", "");
            Assert.That(temple.Name, Is.EqualTo("Ojer Kaslem, Deepest Growth"));

            game = new TestGame(2).Main();
            temple = Turned(game, 0, Two("Aclazotz, Deepest Betrayal"));
            game.GiveMana(0, "BCC");
            Assert.That(CanUse(game, temple), Is.False, "Everybody has more cards.");
            FillHand(game, 1, 1);
            Spend(game, temple, "Transform", "");
            Assert.That(temple.Name, Is.EqualTo("Aclazotz, Deepest Betrayal"));

            game = new TestGame(2).Main();
            temple = Turned(game, 0, Two("Ojer Pakpatiq, Deepest Epoch"));
            Effects(game).AddCounters(temple.InstanceId, "time", 1);
            game.GiveMana(0, "UCC");
            Assert.That(CanUse(game, temple), Is.False, "It has a time counter.");
            game.Submit(new TapForMana(0, temple.InstanceId));
            Finish(game);
            Assert.That(temple.GetCounters("time"), Is.Zero, "Each use takes one off.");
            temple.IsTapped = false;
            Spend(game, temple, "Transform", "");
            Assert.That(temple.Name, Is.EqualTo("Ojer Pakpatiq, Deepest Epoch"));
        }

        [Test]
        public void DawnBringsSmallCreaturesBackToTheHand()
        {
            var game = new TestGame(2).Main();
            var card = game.Put(0, Two("Dusk"), ZoneType.Graveyard);
            var (bear, giant) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Named("Giant", 3, 3), ZoneType.Graveyard));
            var land = game.Put(0, Forest, ZoneType.Graveyard);
            PlayFace(game, 0, card, 1, "WWCCC");
            Finish(game);
            Assert.That((bear.Zone, giant.Zone, land.Zone, card.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Exile)), "Aftermath exiles the card.");
        }

        [Test]
        public void CountersForSomeKindsOfSpells()
        {
            var spells = new[]
            {
                (Card: Real("Dispel"), Kinds: "instant"), (Card: Real("Strix Serenade"), Kinds: "creature,artifact"), (Card: Real("Disdainful Stroke"), Kinds: ""), (Card: Real("Annul"), Kinds: "artifact,enchantment"),
                (Card: Real("Withering Boon"), Kinds: "creature"),
            };
            foreach (var (card, kinds) in spells)
            {
                foreach (var kind in new[] { "creature", "artifact", "enchantment", "instant", "sorcery" })
                {
                    var game = new TestGame(2).Main();
                    var spell = Play(game, 0, Spell(kind), "GC");
                    var counter = game.Put(1, card, ZoneType.Hand);
                    game.GiveMana(1, "WUUBBCC");
                    HandOver(game, 1);
                    var action = new CastSpell(1, counter.InstanceId, targets: new[] { On(spell) });
                    var name = card.Name + " on a spell of the kind " + kind;
                    if (!kinds.Split(',').Contains(kind)) game.AssertRejected(action, "");
                    else
                    {
                        Assert.That(game.Engine.SubmitAction(action).IsAccepted, Is.True, name);
                        Finish(game, "No ", "Don't");
                        Assert.That((spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 40)), name);
                        Assert.That((Tokens(game, 0, "Bird"), game.Player(1).Life), Is.EqualTo((card.Name == "Strix Serenade" ? 1 : 0, card.Name == "Withering Boon" ? 37 : 40)), name);
                    }
                }
            }
        }

        [Test]
        public void DisdainfulStrokeNeedsAManaValueOfFour()
        {
            var game = new TestGame(2).Main();
            var large = Play(game, 0, Artifact("Large", 4), "CCCC");
            Play(game, 1, Real("Disdainful Stroke"), "UC", On(large));
            Finish(game);
            Assert.That(large.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void LongRiversPullWithAGiftCountersAnything()
        {
            var game = new TestGame(3).Main();
            var spell = Play(game, 0, Spell("sorcery"), "G");
            var hand = game.Player(2).Hand.Count;
            game.GiveMana(1, "UU");
            HandOver(game, 1);
            var pull = game.Put(1, Real("Long River's Pull"), ZoneType.Hand);
            game.AssertRejected(new CastSpell(1, pull.InstanceId, 0, new[] { On(spell) }, option: CastSpell.Normally), "");
            var way = LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().First(c => c.CardId == pull.InstanceId);
            game.Submit(new CastSpell(1, pull.InstanceId, 0, new[] { On(spell) }, option: way.Option));
            Finish(game, "P2");
            Assert.That((spell.Zone, game.Player(0).Life, game.Player(2).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 40, hand + 1)));
        }

        [Test]
        public void CountersForWhatIsAimedAtYou()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(1, Bear);
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", On(bear));
            Play(game, 1, Real("Rebuff the Wicked"), "W", On(bolt));
            Finish(game);
            Assert.That((bear.Zone, bolt.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
            var stormtamer = game.Put(1, Real("Siren Stormtamer"));
            var own = game.Put(0, Bear);
            var other = game.Cast(0, TestCards.LightningBolt, "R", On(own));
            game.GiveMana(1, "U");
            HandOver(game, 1);
            game.AssertRejected(new ActivateAbility(1, stormtamer.InstanceId, 0, new[] { On(other) }), "");
            Finish(game);
            var pinger = game.Put(0, Creature(1, 1, "{T}: This creature deals 1 damage to any target."));
            game.Use(0, pinger, "1 damage", At(1));
            HandOver(game, 1);
            game.Use(1, stormtamer, "Counter target", GameTarget.Ability(game.State.Stack.Last().Id));
            Finish(game);
            Assert.That((game.Player(1).Life, stormtamer.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void ReactorRaidIsAChoiceWhileItResolves([Values] bool isWanted)
        {
            var game = new TestGame(2).Main();
            var ring = game.Put(0, Artifact("Ring"));
            var hand = game.Player(0).Hand.Count;
            var city = Second(game, 0, Two("Midgar, City of Mako"), "BCC");
            Finish(game, isWanted ? "Ring" : "Don't", isWanted ? "Sacrifice" : "No");
            Assert.That((ring.Zone, game.Player(0).Hand.Count - hand, city.Zone), Is.EqualTo((isWanted ? ZoneType.Graveyard : ZoneType.Battlefield, isWanted ? 2 : 0, ZoneType.Exile)));
            game.Submit(new PlayLand(0, city.InstanceId));
        }

        [Test]
        public void MagdaTurnsTreasuresIntoADragon()
        {
            var game = new TestGame(2).Main();
            var magda = game.Put(0, Real("Magda, Brazen Outlaw"));
            game.Cast(0, Instant("Create four Treasure tokens."), "G");
            Finish(game);
            Assert.That(CanUse(game, magda), Is.False);
            var dwarf = game.Put(0, Named("Dwarf", 1, 1, "Dwarf"));
            Assert.That(dwarf.Power, Is.EqualTo(2));
            game.Attack((dwarf, At(1)));
            Finish(game);
            Assert.That(Tokens(game, 0, "Treasure"), Is.EqualTo(5));
            var dragon = game.PutOnTop(0, Named("Drake", 5, 5, "Dragon"));
            var ring = game.PutOnTop(0, Artifact("Ring"));
            HandOver(game, 0);
            game.Use(0, magda, "Sacrifice five");
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Forest")), Is.False);
            Finish(game, "Drake");
            Assert.That((dragon.Zone, ring.Zone, Tokens(game, 0)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Library, 0)));
        }

        [Test]
        public void KoglaHidesBehindAHuman()
        {
            var game = new TestGame(2).Main();
            var kogla = game.Put(0, Real("Kogla, the Titan Ape"));
            var human = game.Put(0, Named("Human", 1, 1, "Human"));
            Spend(game, kogla, "Return target Human", "GC", On(human));
            Kill(game, kogla);
            Assert.That((human.Zone, kogla.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void ArtifactsThatGiveACardAsTheyGo()
        {
            var game = new TestGame(3).Main();
            var hand = game.Player(0).Hand.Count;
            Spend(game, game.Put(0, Real("Soul-Guide Lantern")), "Draw a card", "C");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
            Spend(game, game.Put(0, Real("Aether Spellbomb")), "Draw a card", "C");
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count), Is.EqualTo((2, 2)));
        }

        [Test]
        public void ExploreTheVastlandsIsForEverybody()
        {
            var game = new TestGame(3).Main();
            for (var p = 0; p < 3; p++)
            {
                EmptyHand(game, p);
                for (var i = 0; i < 4; i++) game.PutOnTop(p, Bear);
            }
            game.PutOnTop(1, TestCards.LightningBolt);
            game.PutOnTop(2, Forest);
            PlayFace(game, 0, game.Put(0, Two("Wandering Archaic"), ZoneType.Hand), 1, "CCC");
            Finish(game, "Lightning Bolt", "Forest", "Reveal");
            Assert.That(string.Join(";", game.State.Players.Select(p => string.Join(",", p.Hand.Select(c => c.Name).OrderBy(n => n)))), Is.EqualTo("Forest;Lightning Bolt;Forest"), "P0 had a land as the fifth card.");
            Assert.That(game.State.Players.All(p => p.Life == 43), Is.True);
        }

        [Test]
        public void MageSiegeMakesAWizardThatShoots()
        {
            var game = new TestGame(3).Main();
            Second(game, 0, Two("Lindblum, Industrial Regency"), "RCC");
            Finish(game);
            Assert.That(Tokens(game, 0, "Wizard"), Is.EqualTo(1));
            Play(game, 0, Spell("sorcery"), "G");
            Finish(game);
            Play(game, 0, Bear, "GC");
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((39, 39)));
        }

        [Test]
        public void KeeperOfTheAccordCatchesUp()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Keeper of the Accord"));
            game.Put(1, Bear);
            game.Put(1, Bear);
            game.AdvanceTo(TurnStep.EndStep, 1);
            Finish(game);
            Assert.That(Tokens(game, 0, "Soldier"), Is.EqualTo(1), "Two against one.");
            game.AdvanceTo(TurnStep.EndStep, 2);
            Finish(game);
            Assert.That(Tokens(game, 0, "Soldier"), Is.EqualTo(1), "P2 has no creatures.");
        }

        [Test]
        public void BaralLootsWhenYouCounterASpell()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Baral, Chief of Compliance"));
            FillHand(game, 1, 1);
            var bear = game.Cast(0, Bear, "GC");
            Play(game, 1, TestCards.Counterspell, "UU", On(bear));
            Finish(game, "Draw", "Yes");
            Assert.That((bear.Zone, game.Player(1).Hand.Count, game.Player(1).Graveyard.Count), Is.EqualTo((ZoneType.Graveyard, 1, 2)), "Drew one and discarded one.");
        }

        [Test]
        public void WhoeverCastTheAdventurePlaysTheCardFromExile()
        {
            var game = new TestGame(2).Main();
            for (var i = 0; i < 3; i++) game.PutOnTop(1, Bear);
            var rider = game.PutOnTop(1, Two("Murderous Rider"));
            Play(game, 0, Real("Gonti, Lord of Luxury"), "BBCC");
            Finish(game, "Murderous Rider");
            var giant = game.Put(1, Named("Giant", 5, 5));
            PlayFace(game, 0, rider, 1, "GGG", null, null, On(giant));
            Finish(game);
            Assert.That((giant.Zone, rider.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, 38)));
            game.GiveMana(0, "BBC");
            game.AssertRejected(new CastSpell(0, rider.InstanceId, 1, new[] { On(game.Player(0).Battlefield.First(c => c.IsCreature)) }), "");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "BBC");
            game.AssertRejected(new CastSpell(1, rider.InstanceId), "");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Play(game, 0, rider, "BBC");
            Finish(game);
            Assert.That((rider.Zone, rider.ControllerId, rider.HasKeyword(Keyword.Lifelink)), Is.EqualTo((ZoneType.Battlefield, 0, true)));
        }

        // ---------------------------------------------------------------- Places 1,000 to 2,000

        [Test]
        public void FaithAndGriefReturnsArtifactsAndEnchantments()
        {
            var game = new TestGame(2).Main();
            var (ring, charm, bear) = (game.Put(0, Artifact("Ring"), ZoneType.Graveyard), game.Put(0, Spell("enchantment"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
            var city = game.Put(0, Two("Ishgard, the Holy See"), ZoneType.Hand);
            game.GiveMana(0, "WWCCC");
            game.AssertRejected(new CastSpell(0, city.InstanceId, 1, new[] { On(bear) }), "");
            game.Submit(new CastSpell(0, city.InstanceId, 1, new[] { On(ring), On(charm) }));
            Finish(game);
            Assert.That((ring.Zone, charm.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));
        }

        [Test]
        public void OminousSeasTurnsEightCountersIntoAKraken()
        {
            var game = new TestGame(2).Main();
            var seas = game.Put(0, Real("Ominous Seas"));
            Effects(game).DrawCards(0, 7);
            Finish(game);
            Assert.That((seas.GetCounters("foreshadow"), CanUse(game, seas)), Is.EqualTo((7, false)));
            Effects(game).DrawCards(0, 2);
            Finish(game);
            Spend(game, seas, "Remove eight", "");
            Assert.That((seas.GetCounters("foreshadow"), game.Player(0).Battlefield.Single(c => c.IsToken).Power), Is.EqualTo((1, 8)));
        }

        [Test]
        public void PlanetsNeedTwelveCounters()
        {
            var game = new TestGame(2).Main();
            var adagia = game.Put(0, Real("Adagia, Windswept Bastion"));
            var ring = game.Put(0, Artifact("Ring"));
            Effects(game).AddCounters(adagia.InstanceId, "charge", 11);
            game.GiveMana(0, "WCCC");
            Assert.That(adagia.Effective.Activated.Any(a => a.Text.Contains("copy of target")) && LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == adagia.InstanceId), Is.False);
            Effects(game).AddCounters(adagia.InstanceId, "charge", 1);
            Spend(game, adagia, "copy of target", "", On(ring));
            var copy = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((copy.Name, copy.Effective.HasType("Legendary"), ring.Effective.HasType("Legendary")), Is.EqualTo(("Ring", true, false)));

            var altar = game.Put(0, Real("Susur Secundi, Void Altar"));
            Effects(game).AddCounters(altar.InstanceId, "charge", 12);
            game.Put(0, Named("Giant", 5, 5));
            var hand = game.Player(0).Hand.Count;
            Spend(game, altar, "Draw cards equal", "BC");
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((5, 38)));
        }

        [Test]
        public void GhostlyPilfererDrawsForSpellsFromElsewhere()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Ghostly Pilferer"));
            var hand = game.Player(1).Hand.Count;
            game.Cast(0, Spell("instant"), "G");
            Finish(game);
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(hand));
            Play(game, 0, game.Put(0, Bear, ZoneType.Command, isCommander: true), "GC");
            Finish(game);
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void LegolasShootsWhenTheCreatureIsTapped()
        {
            var game = new TestGame(2).Main();
            var (giant, victim) = (game.Put(0, Named("Giant", 5, 5)), game.Put(1, Named("Victim", 4, 4)));
            giant.IsTapped = true;
            Play(game, 0, Real("Legolas's Quick Reflexes"), "G", On(giant));
            Finish(game);
            Assert.That((giant.IsTapped, giant.HasKeyword(Keyword.Reach), giant.HasKeyword(Keyword.Hexproof)), Is.EqualTo((false, true, true)));
            game.Attack((giant, At(1)));
            Finish(game, "Victim");
            Assert.That(victim.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ASiegeThatIsDefeatedIsCastFromExile([Values("Invasion of Ikoria", "Invasion of Zendikar")] string name)
        {
            var isIkoria = name == "Invasion of Ikoria";
            var game = new TestGame(2).Main();
            var siege = PlayFace(game, 0, game.Put(0, isIkoria ? Two("Invasion of Ikoria") : Two("Invasion of Zendikar"), ZoneType.Hand), 0, isIkoria ? "GG" : "GCCC", null, isIkoria ? (int?)0 : null);
            Finish(game);
            Assert.That((siege.Zone, siege.ProtectorId), Is.EqualTo((ZoneType.Battlefield, (int?)1)));
            Effects(game).DealDamage(game.Put(0, Bear).InstanceId, On(siege), siege.GetCounters("defense"));
            Finish(game, "Cast", "Yes");
            Assert.That((siege.Zone, siege.Name, siege.ControllerId), Is.EqualTo((ZoneType.Battlefield, isIkoria ? "Zilortha, Apex of Ikoria" : "Awakened Skyclave", 0)));
            if (!isIkoria)
            {
                Assert.That((siege.Effective.HasType("Land"), siege.IsCreature, siege.HasKeyword(Keyword.Vigilance), siege.HasKeyword(Keyword.Haste)), Is.EqualTo((true, true, true, true)));
                Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(t => t.CardId == siege.InstanceId), Is.True);
                return;
            }
        }

        [Test]
        public void ZilorthaLetsCreaturesDealDamageAsThoughTheyWereNotBlocked()
        {
            var game = new TestGame(2, options: new GameOptions()).Main();
            Turned(game, 0, Two("Invasion of Ikoria"));
            var (beast, guard) = (game.Put(0, Named("Beast", 4, 4)), game.Put(1, Named("Guard", 1, 1)));
            game.Fight(beast, At(1), guard);
            game.PassAround();
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.AssignDamage));
            game.Submit(new AssignDamage(0, beast.InstanceId, new DamageAssignment(At(1), 4)));
            Assert.That((game.Player(1).Life, guard.Zone), Is.EqualTo((36, ZoneType.Battlefield)));
        }

        [Test]
        public void FrostcliffSiegeOfTheTemur()
        {
            var game = new TestGame(2).Main();
            Play(game, 0, Real("Frostcliff Siege"), "URC");
            Finish(game, "Temur");
            var bear = game.Cast(0, Bear, "GC");
            Finish(game);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Trample), bear.HasKeyword(Keyword.Haste)), Is.EqualTo((3, true, true)));
        }

        [Test]
        public void TergridsLanternLeavesAChoice()
        {
            var game = new TestGame(2).Main();
            var lantern = Turned(game, 0, Two("Tergrid, God of Fright"));
            FillHand(game, 1, 1);
            var ring = game.Put(1, Artifact("Ring"));
            game.Put(1, Forest);
            Spend(game, lantern, "loses 3 life", "", At(1), "Ring");
            Assert.That((ring.Zone, lantern.IsTapped), Is.EqualTo((ZoneType.Graveyard, true)));
            Spend(game, lantern, "Untap", "BCCC");
            Assert.That(lantern.IsTapped, Is.False);
            Spend(game, lantern, "loses 3 life", "", At(1), "iscard");
            Assert.That((game.Player(1).Hand.Count, game.Player(1).Life), Is.EqualTo((0, 40)));
            lantern.IsTapped = false;
            Spend(game, lantern, "loses 3 life", "", At(1));
            Assert.That((game.Player(1).Life, game.Player(1).Battlefield.Count), Is.EqualTo((37, 1)), "A land cannot be sacrificed for it.");
        }

        [Test]
        public void TecutlanDiscoversForPermanentSpells()
        {
            var game = new TestGame(2).Main();
            var rift = Turned(game, 0, Two("Brass's Tunnel-Grinder"));
            Assert.That(rift.Name, Is.EqualTo("Tecutlan, the Searing Rift"));
            var found = game.PutOnTop(0, MockDecks.Creature("Found", "{1}", "Beast", 1, 1));
            game.PutOnTop(0, Named("Large", 5, 5)).GetType();
            var three = game.PutOnTop(0, MockDecks.Creature("Three", "{3}", "Beast", 3, 3));
            game.Submit(new TapForMana(0, rift.InstanceId));
            var bear = game.Put(0, MockDecks.Creature("Imp", "{R}", "Imp", 1, 1), ZoneType.Hand);
            game.Submit(new CastSpell(0, bear.InstanceId));
            Finish(game, "Cast", "Yes");
            Assert.That((game.Named(0, "Large").Count, three.Zone, found.Zone), Is.EqualTo((1, ZoneType.Library, ZoneType.Library)), "Discover 1 goes past the card for three mana, and the first that costs one is cast.");
        }

        [Test]
        public void WildMagicSorcererGivesCascadeToTheFirstSpellFromExile()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Wild-Magic Sorcerer"));
            Play(game, 0, Sorcery("Exile the top two cards of your library. Until end of turn, you may play those cards."), "G");
            var small = game.PutOnTop(0, MockDecks.Creature("Small", "{1}", "Beast", 1, 1));
            var cards = new[] { game.PutOnTop(0, Named("Second", 2, 2)), game.PutOnTop(0, MockDecks.Creature("Three", "{3}", "Beast", 3, 3)) };
            Finish(game);
            Assert.That(cards.All(c => c.Zone == ZoneType.Exile), Is.True);
            Play(game, 0, cards[1], "CCC");
            Finish(game, "Cast", "Yes");
            Assert.That((cards[1].Zone, small.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)), "Cascade finds the small one.");
            var next = game.PutOnTop(0, Artifact("Zero", 0));
            Play(game, 0, cards[0], "G");
            Finish(game, "Cast", "Yes");
            Assert.That(next.Zone, Is.EqualTo(ZoneType.Library), "Only the first.");
        }

        [Test]
        public void SwiftEndDestroysAPlaneswalkerToo()
        {
            var game = new TestGame(2).Main();
            var walker = game.Put(1, Planeswalker(5));
            Effects(game).AddCounters(walker.InstanceId, "loyalty", 5);
            Second(game, 0, Two("Murderous Rider"), "BBC", On(walker));
            Finish(game);
            Assert.That((walker.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 38)));
        }

        [Test]
        public void KaldraCompleatExilesWhatBlocksIt()
        {
            var game = new TestGame(2).Main();
            Play(game, 0, Real("Kaldra Compleat"), "CCCCCCC");
            Finish(game);
            var germ = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((germ.Power, germ.HasKeyword(Keyword.Haste)), Is.EqualTo((5, true)));
            germ.SummoningSickness = false;
            var guard = game.Put(1, Creature(9, 9, "Indestructible"));
            game.Fight(germ, At(1), guard);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(guard.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void ReflectionOfKikiJikiCopiesUntilTheEndStep()
        {
            var game = new TestGame(2).Main();
            var kiki = Turned(game, 0, Two("Fable of the Mirror-Breaker"));
            var bear = game.Put(0, Bear);
            Spend(game, kiki, "copy of another", "C", On(bear));
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((token.Name, token.HasKeyword(Keyword.Haste)), Is.EqualTo(("Bear", true)));
            kiki.IsTapped = false;
            game.GiveMana(0, "C");
            var index = kiki.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("copy of another"));
            game.AssertRejected(new ActivateAbility(0, kiki.InstanceId, index, new[] { On(kiki) }), "");
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((Tokens(game, 0), bear.Zone), Is.EqualTo((0, ZoneType.Battlefield)));
        }

        [Test]
        public void GlenElendraCountersTwice()
        {
            var game = new TestGame(2).Main();
            var archmage = game.Put(1, Real("Glen Elendra Archmage"));
            for (var i = 0; i < 2; i++)
            {
                var spell = Play(game, 0, Spell("sorcery"), "G");
                Spend(game, archmage, "Counter", "U", On(spell));
                Assert.That((spell.Zone, game.Player(0).Life, archmage.Zone), Is.EqualTo((ZoneType.Graveyard, 40, i == 0 ? ZoneType.Battlefield : ZoneType.Graveyard)), "Persist brings it back once.");
            }
            var guardian = game.Put(1, Real("Glen Elendra Guardian"));
            Effects(game).AddCounters(guardian.InstanceId, CounterType.MinusOneMinusOne, 1);
            var hand = game.Player(0).Hand.Count;
            var charm = Play(game, 0, Spell("enchantment"), "G");
            Spend(game, guardian, "Counter", "UC", On(charm));
            Assert.That((charm.Zone, game.Player(0).Hand.Count - hand, guardian.GetCounters(CounterType.MinusOneMinusOne)), Is.EqualTo((ZoneType.Graveyard, 1, 0)));
        }

        [Test]
        public void CopiesOfAbilitiesAndSpells()
        {
            // Lithoform Engine, Weaver of Harmony, Virtue of Knowledge and Mirrorpool.
            var game = new TestGame(2).Main();
            var engine = game.Put(0, Real("Lithoform Engine"));
            var healer = game.Put(0, Creature(1, 1, "{T}: You gain 3 life."));
            game.Use(0, healer, "gain 3 life");
            Spend(game, engine, "activated or triggered", "CC", GameTarget.Ability(game.State.Stack.Last().Id));
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
            engine.IsTapped = false;
            var sorcery = Play(game, 0, Spell("sorcery"), "G");
            Spend(game, engine, "instant or sorcery", "CCC", On(sorcery));
            Assert.That(game.Player(0).Life, Is.EqualTo(56));
            engine.IsTapped = false;
            var bear = Play(game, 0, Bear, "GC");
            Spend(game, engine, "permanent spell", "CCCC", On(bear));
            Assert.That((bear.Zone, Tokens(game, 0, "Bear")), Is.EqualTo((ZoneType.Battlefield, 1)));

            var pool = game.Put(0, Real("Mirrorpool"));
            sorcery = Play(game, 0, Spell("sorcery"), "G");
            Spend(game, pool, "instant or sorcery", "CCC", On(sorcery));
            Assert.That((game.Player(0).Life, pool.Zone), Is.EqualTo((66, ZoneType.Graveyard)));

            var weaver = game.Put(0, Real("Weaver of Harmony"));
            healer.IsTapped = false;
            game.Use(0, healer, "gain 3 life");
            var index = weaver.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Copy"));
            game.GiveMana(0, "G");
            game.AssertRejected(new ActivateAbility(0, weaver.InstanceId, index, new[] { GameTarget.Ability(game.State.Stack.Last().Id) }), "");
            Finish(game);
            var shrine = game.Put(0, MockDecks.Card("Shrine", "{G}", "Enchantment", "{1}: You gain 3 life."));
            game.GiveMana(0, "C");
            game.Use(0, shrine, "gain 3 life");
            Spend(game, weaver, "Copy", "", GameTarget.Ability(game.State.Stack.Last().Id));
            Assert.That(game.Player(0).Life, Is.EqualTo(75));

            healer.IsTapped = false;
            game.Use(0, healer, "gain 3 life");
            Second(game, 0, Two("Virtue of Knowledge"), "UC", GameTarget.Ability(game.State.Stack.Last().Id));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(81));
        }

        [Test]
        public void SkrelvsHiveIsCorrupted()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Skrelv's Hive"));
            var (mite, bear) = (game.Put(0, Creature(1, 1, "Toxic 1")), game.Put(0, Bear));
            void Poison()
            {
                game.Cast(0, Instant("Target player gets a poison counter."), "G", At(1));
                Finish(game);
            }
            Poison();
            Poison();
            Assert.That(mite.HasKeyword(Keyword.Lifelink), Is.False);
            Poison();
            Assert.That((mite.HasKeyword(Keyword.Lifelink), bear.HasKeyword(Keyword.Lifelink)), Is.EqualTo((true, false)));
        }

        [Test]
        public void RazorgrassAmbushOnlyHitsFighters()
        {
            var game = new TestGame(2).Main();
            var (bear, idle) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Fight(bear, At(1));
            var ambush = game.Put(1, Two("Razorgrass Ambush"), ZoneType.Hand);
            HandOver(game, 1);
            game.GiveMana(1, "WC");
            game.AssertRejected(new CastSpell(1, ambush.InstanceId, 0, new[] { On(idle) }), "");
            game.Submit(new CastSpell(1, ambush.InstanceId, 0, new[] { On(bear) }));
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void PassionateArchaeologistShootsForSpellsFromExile()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Bear, isCommander: true);
            game.Put(0, Real("Passionate Archaeologist"));
            Play(game, 0, Sorcery("Exile the top card of your library. Until end of turn, you may play that card."), "G");
            var three = game.PutOnTop(0, Artifact("Three", 3));
            Finish(game);
            Play(game, 0, three, "CCC");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void HaloFountainUntapsCreaturesAsACost()
        {
            var game = new TestGame(2).Main();
            var fountain = game.Put(0, Real("Halo Fountain"));
            var bears = Enumerable.Range(0, 15).Select(i => game.Put(0, Bear)).ToList();
            foreach (var bear in bears.Take(2)) bear.IsTapped = true;
            var hand = game.Player(0).Hand.Count;
            Spend(game, fountain, "Draw a card", "WW");
            Assert.That((game.Player(0).Hand.Count - hand, bears.Count(b => b.IsTapped)), Is.EqualTo((1, 0)));
            fountain.IsTapped = false;
            foreach (var bear in bears.Take(14)) bear.IsTapped = true;
            game.GiveMana(0, "WWWWW");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == fountain.InstanceId && fountain.Effective.Activated[a.AbilityIndex].Text.Contains("win the game")), Is.False);
            bears[14].IsTapped = true;
            Spend(game, fountain, "win the game", "");
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((true, (int?)0)));
        }

        [Test]
        public void ZoologicalStudyReturnsACreatureThatWasMilled()
        {
            var game = new TestGame(2).Main();
            var old = game.Put(0, Named("Old", 1, 1), ZoneType.Graveyard);
            var bear = game.PutOnTop(0, Bear);
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Forest);
            var manual = Second(game, 0, Two("Monster Manual"), "GCC");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice == null || game.Options.All(o => !o.Contains("Old")), Is.True);
            Finish(game, "Bear");
            Assert.That((bear.Zone, old.Zone, manual.Zone, game.Player(0).Graveyard.Count(c => c.Name == "Forest")), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Exile, 4)));
        }

        [Test]
        public void LathrilNeedsTenOtherElves()
        {
            var game = new TestGame(3).Main();
            var lathril = game.Put(0, Real("Lathril, Blade of the Elves"));
            for (var i = 0; i < 9; i++) game.Put(0, Named("Elf", 1, 1, "Elf"));
            Assert.That(CanUse(game, lathril), Is.False, "Lathril is tapped already and cannot count.");
            game.Cast(0, Named("Elf", 1, 1, "Elf"), "G");
            Finish(game);
            Spend(game, lathril, "loses 10 life", "");
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("50,30,30"), "An elf that has just come can be tapped for it.");
        }

        [Test]
        public void DoorsThatAreUnlockedLater()
        {
            foreach (var (card, second) in new[] { (Two("Walk-In Closet"), "GGCCC"), (Two("Dazzling Theater"), "WCC"), (Two("Funeral Room"), "BBCCCCCC"), (Two("Dollmaker's Shop"), "WWCCCC"), (Two("Charred Foyer"), "RRCCCC"), (Two("Unholy Annex"), "BBCCC"), (Two("Mirror Room"), "UUCCCCC"), (Two("Spiked Corridor"), "RCCC") })
            {
                foreach (var face in new[] { 0, 1 })
                {
                    var game = new TestGame(2).Main();
                    var room = PlayFace(game, 0, game.Put(0, card, ZoneType.Hand), face, "WWUUBBRRGGCCCCCC");
                    Finish(game);
                    var other = room.Definition.CardFaces[1 - face].Name;
                    Assert.That((room.Zone, room.Name), Is.EqualTo((ZoneType.Battlefield, room.Definition.CardFaces[face].Name)));
                    game.Player(0).ManaPool.Clear();
                    Spend(game, room, "Unlock " + other, "WWUUBBRRGGCCCCCC");
                    Assert.That(string.Join(",", room.Names), Is.EqualTo(room.Definition.CardFaces[0].Name + "," + room.Definition.CardFaces[1].Name));
                }
            }
        }

        [Test]
        public void VarragothBoastsWithATutorForAnybody()
        {
            var game = new TestGame(2).Main();
            var varragoth = game.Put(0, Real("Varragoth, Bloodsky Sire"));
            var bear = game.PutOnTop(1, Bear);
            for (var i = 0; i < 5; i++) game.PutOnTop(1, Forest);
            game.GiveMana(0, "BC");
            Assert.That(CanUse(game, varragoth), Is.False);
            game.Attack((varragoth, At(1)));
            Spend(game, varragoth, "searches their library", "BC", At(1), "Bear");
            Assert.That(game.Player(1).Library[0], Is.SameAs(bear));
            game.GiveMana(0, "BC");
            Assert.That(CanUse(game, varragoth), Is.False, "Once each turn.");
        }

        [Test]
        public void NecrogenRotpriestAddsPoisonForCreaturesWithToxic()
        {
            var game = new TestGame(2).Main();
            var rotpriest = game.Put(0, Real("Necrogen Rotpriest"));
            var mite = game.Put(0, Creature(1, 1, "Toxic 1"));
            Spend(game, rotpriest, "deathtouch", "BGC", On(mite));
            Assert.That(mite.HasKeyword(Keyword.Deathtouch), Is.True);
            game.Attack((mite, At(1)), (rotpriest, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Finish(game);
            Assert.That(game.Player(1).PoisonCounters, Is.EqualTo(1 + 2 + 2), "One from the Mite, two from the Rotpriest, and one more for each.");
        }

        // ---------------------------------------------------------------- Places 2,000 to 3,500

        [Test]
        public void GlintHornBuccaneerDiscardsOnlyWhileItAttacks()
        {
            var game = new TestGame(3).Main();
            var pirate = game.Put(0, Real("Glint-Horn Buccaneer"));
            game.GiveMana(0, "RC");
            Assert.That(CanUse(game, pirate), Is.False);
            game.Attack((pirate, At(1)));
            var hand = game.Player(0).Hand.Count;
            Spend(game, pirate, "Discard a card", "RC");
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((hand, 39, 39)));
        }

        [Test]
        public void AlchemistsTalentCountsTheManaOfTreasures()
        {
            var game = new TestGame(2).Main();
            var talent = Play(game, 0, Real("Alchemist's Talent"), "RCCC");
            Finish(game);
            Assert.That(Tokens(game, 0, "Treasure"), Is.EqualTo(2));
            Spend(game, talent, "Level 2", "RC");
            Spend(game, talent, "Level 3", "RCCCC");
            foreach (var one in game.Named(0, "Treasure")) one.IsTapped = false;
            Play(game, 0, Artifact("Free", 2), "CC");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "No Treasure was used.");
            var treasure = game.Named(0, "Treasure")[0];
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Last(t => t.CardId == treasure.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            Play(game, 0, Artifact("Three", 3), "C");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void HalvesOfTheMiddleOfTheList()
        {
            // Overture
            var game = new TestGame(2).Main();
            var library = game.Player(1).Library.Count;
            Second(game, 0, Two("Jidoor, Aristocratic Capital"), "UUCCCC", At(1));
            Finish(game);
            Assert.That(game.Player(1).Library.Count, Is.EqualTo(library - library / 2));

            // Locthwain Scorn
            var bear = game.Put(1, Named("Giant", 3, 3));
            Second(game, 0, Two("Virtue of Persistence"), "BC", On(bear));
            Finish(game);
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 42)));

            // Sweeping Cleave
            var own = game.Put(0, Bear);
            Second(game, 0, Two("Two-Handed Axe"), "RC", On(own));
            Finish(game);
            Assert.That(own.HasKeyword(Keyword.DoubleStrike), Is.True);

            // Fertile Footsteps: untapped.
            Second(game, 0, Two("Beanstalk Giant"), "GCC");
            Finish(game, "Forest");
            Assert.That(game.Named(0, "Forest").Single().IsTapped, Is.False);

            // Petty Theft
            var ring = game.Put(1, Artifact("Ring"));
            Second(game, 0, Two("Brazen Borrower"), "UC", On(ring));
            Finish(game);
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Hand));

            // Ardenvale Fealty
            Second(game, 0, Two("Virtue of Loyalty"), "WC");
            Finish(game);
            var knight = game.Named(0, "Knight").Single();
            Assert.That((knight.Power, knight.HasKeyword(Keyword.Vigilance)), Is.EqualTo((2, true)));

            // Garenbrig Growth
            var dead = game.Put(0, Forest, ZoneType.Graveyard);
            Second(game, 0, Two("Virtue of Strength"), "G", On(dead));
            Finish(game);
            Assert.That(dead.Zone, Is.EqualTo(ZoneType.Hand));

            // Birthright Boon
            var club = game.PutOnTop(0, Spell("equipment"));
            Second(game, 0, Two("Kellan, the Fae-Blooded"), "WC");
            Finish(game, "Club");
            Assert.That(club.Zone, Is.EqualTo(ZoneType.Hand));

            // Claim Territory is an Omen, so its card is shuffled away.
            var hand = game.Player(0).Hand.Count;
            var regent = Second(game, 0, Two("Bloomvine Regent"), "GCC");
            Finish(game, "Forest");
            Assert.That((game.Named(0, "Forest").Count(l => l.IsTapped), game.Player(0).Hand.Count - hand, regent.Zone), Is.EqualTo((1, 1, ZoneType.Library)));

            // Embereth Blaze and Fungus Frolic
            Second(game, 0, Two("Virtue of Courage"), "RC", At(1));
            Finish(game);
            Second(game, 0, Two("Brightcap Badger"), "GCC");
            Finish(game);
            Assert.That((game.Player(1).Life, Tokens(game, 0, "Saproling")), Is.EqualTo((38, 2)));
        }

        [Test]
        public void MemoryRefillsEveryHand()
        {
            var game = new TestGame(3).Main();
            var commit = game.Put(0, Two("Commit"), ZoneType.Graveyard);
            for (var p = 0; p < 3; p++)
            {
                FillHand(game, p, p);
                game.Put(p, Named("Dead", 1, 1), ZoneType.Graveyard);
            }
            PlayFace(game, 0, commit, 1, "UUCCCC");
            Finish(game);
            Assert.That((string.Join(",", game.State.Players.Select(p => p.Hand.Count + "/" + p.Graveyard.Count)), commit.Zone), Is.EqualTo(("7/0,7/0,7/0", ZoneType.Exile)));
        }

        [Test]
        public void CommitGoesSecondFromTheTop()
        {
            var game = new TestGame(2).Main();
            var spell = Play(game, 0, Spell("sorcery"), "G");
            PlayFace(game, 1, game.Put(1, Two("Commit"), ZoneType.Hand), 0, "UCCC", null, null, On(spell));
            Finish(game);
            Assert.That((game.Player(0).Library[1] == spell, game.Player(0).Life), Is.EqualTo((true, 40)));
        }

        [Test]
        public void ATreasonousOgreIsAMenaceForTheLeader([Values(0, 1)] int lead)
        {
            var game = new TestGame(3).Main();
            var ogre = game.Put(0, Real("Treasonous Ogre"));
            Effects(game).ChangeLife(1, lead);
            Effects(game).ChangeLife(2, 1 - lead);
            game.Attack((ogre, At(1)));
            Finish(game);
            Assert.That(Counters(ogre), Is.EqualTo(lead), "Dethrone: only for whoever has the most life.");
        }

        [Test]
        public void DawnsireShootsWithTenCounters()
        {
            var game = new TestGame(2).Main();
            var ship = game.Put(0, Real("Dawnsire, Sunstar Dreadnought"));
            var (bear, victim) = (game.Put(0, Bear), game.Put(1, Named("Victim", 9, 9)));
            Effects(game).AddCounters(ship.InstanceId, "charge", 10);
            Assert.That(ship.IsCreature, Is.False);
            game.Attack((bear, At(1)));
            Finish(game, "Victim");
            Assert.That(victim.Zone, Is.EqualTo(ZoneType.Graveyard));
            Effects(game).AddCounters(ship.InstanceId, "charge", 10);
            game.Notice();
            Assert.That((ship.IsCreature, ship.Power, ship.HasKeyword(Keyword.Flying)), Is.EqualTo((true, 20, true)));
        }

        [Test]
        public void RacewaysNeedMaxSpeed()
        {
            var game = new TestGame(2).Main();
            var amonkhet = game.Put(0, Real("Amonkhet Raceway"));
            var avishkar = game.Put(0, Real("Avishkar Raceway"));
            var bear = game.Put(0, Bear);
            bear.SummoningSickness = true;
            game.Player(0).Speed = 3;
            game.GiveMana(0, "CCC");
            Assert.That((CanUse(game, amonkhet), CanUse(game, avishkar)), Is.EqualTo((false, false)));
            game.Player(0).Speed = 4;
            Spend(game, amonkhet, "gains haste", "", On(bear));
            Assert.That(bear.HasKeyword(Keyword.Haste), Is.True);
            var hand = game.Player(0).Hand.Count;
            Spend(game, avishkar, "Discard a card", "");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((hand, 1)));
        }

        [Test]
        public void BrainstealerDragonHurtsOwners()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Brainstealer Dragon"));
            var three = game.PutOnTop(1, Artifact("Three", 3));
            var land = game.PutOnTop(2, Forest);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((three.Zone, land.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            for (var i = 0; i < 400 && !(game.State.ActivePlayerId == 0 && game.State.Step == TurnStep.PrecombatMain && game.State.Decision == DecisionType.Priority); i++) game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Play(game, 0, three, "GGG");
            Finish(game);
            game.Submit(new PlayLand(0, land.InstanceId));
            Finish(game);
            Assert.That((three.Zone, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((ZoneType.Battlefield, 37, 40)), "A land does not count.");
        }

        [Test]
        public void IchormoonGauntletGivesPlaneswalkersTwoAbilities()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Ichormoon Gauntlet"));
            var walker = game.Put(0, Planeswalker(3, "+1: You gain 2 life."));
            Effects(game).AddCounters(walker.InstanceId, "loyalty", 3);
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Use(0, walker, "Proliferate");
            Finish(game, "Bear", "All");
            Assert.That(Counters(bear), Is.EqualTo(2));
            Effects(game).AddCounters(walker.InstanceId, "loyalty", 12);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, walker, "extra turn");
            Finish(game);
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
        }

        [Test]
        public void SwordOfTheRealmsAndThePrismaticBridge()
        {
            var game = new TestGame(2).Main();
            var sword = Turned(game, 0, Two("Halvar, God of Battle"));
            var bear = game.Put(0, Bear);
            Spend(game, sword, "Equip", "WC", On(bear));
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((4, true)));
            Kill(game, bear);
            Assert.That((bear.Zone, sword.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));

            Turned(game, 0, Two("Esika, God of the Tree"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var found = game.PutOnTop(0, Named("Found", 7, 7));
            for (var i = 0; i < 3; i++) game.PutOnTop(0, Artifact("Ring" + i));
            var hammer = Turned(game, 0, Two("Toralf, God of Fury"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((found.Zone, found.IsTapped), Is.EqualTo((ZoneType.Battlefield, false)));
            Spend(game, hammer, "Equip", "RC", On(found));
            Assert.That(hammer.AttachedToId, Is.EqualTo(found.InstanceId));
        }

        [Test]
        public void MirrodinBesiegedForPhyrexia([Values(13, 14)] int artifacts)
        {
            var game = new TestGame(3).Main();
            for (var i = 0; i < artifacts; i++) game.Put(0, Artifact("Ring"), ZoneType.Graveyard);
            EmptyHand(game, 0);
            Play(game, 0, Real("Mirrodin Besieged"), "UCC");
            Finish(game, "Phyrexian");
            game.Put(0, Artifact("Last"), ZoneType.Hand);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "Last", "P2");
            Assert.That((game.Player(1).HasLost, game.Player(2).HasLost), Is.EqualTo((false, artifacts == 14)), "The card that is discarded is the fifteenth.");
        }

        [Test]
        public void BloodlineKeeperBecomesTheLord()
        {
            var game = new TestGame(2).Main();
            var keeper = game.Put(0, Two("Bloodline Keeper"));
            for (var i = 0; i < 3; i++) game.Put(0, Named("Vampire", 1, 1, "Vampire"));
            game.GiveMana(0, "B");
            var index = keeper.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Transform"));
            game.AssertRejected(new ActivateAbility(0, keeper.InstanceId, index), "");
            Spend(game, keeper, "Vampire creature token", "");
            Assert.That(Tokens(game, 0), Is.EqualTo(1));
            Spend(game, keeper, "Transform", "");
            Assert.That((keeper.Name, keeper.Power, game.Named(0, "Vampire")[0].Power, game.Player(0).Battlefield.Single(c => c.IsToken).Power), Is.EqualTo(("Lord of Lineage", 5, 3, 4)));
            keeper.IsTapped = false;
            Spend(game, keeper, "Vampire creature token", "");
            Assert.That(Tokens(game, 0), Is.EqualTo(2));
        }

        [Test]
        public void DeadpoolDrawsForEverybodyElse()
        {
            var game = new TestGame(3).Main();
            var deadpool = game.Put(0, Real("Deadpool, Trading Card"));
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            Spend(game, deadpool, "Each other player draws", "CCC");
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Hand.Count - hands[p.PlayerId])), Is.EqualTo("0,1,1"));
        }

        [Test]
        public void TutorsThatNeedMoreThanMana()
        {
            var game = new TestGame(2).Main();
            var journal = game.Put(0, Real("Tamiyo's Journal"));
            game.Cast(0, Instant("Investigate three times."), "G");
            Finish(game);
            var wanted = game.PutOnTop(0, Artifact("Wanted"));
            game.Use(0, journal, "Search your library");
            Finish(game, "Wanted");
            Assert.That((wanted.Zone, Tokens(game, 0)), Is.EqualTo((ZoneType.Hand, 0)));

            var lagomos = game.Put(0, Real("Lagomos, Hand of Hatred"));
            var next = game.PutOnTop(0, Artifact("Next"));
            Kill(game, Enumerable.Range(0, 4).Select(i => game.Put(1, Bear)).ToArray());
            Assert.That(CanUse(game, lagomos), Is.False, "Four have died.");
            Kill(game, game.Put(0, Bear));
            game.Use(0, lagomos, "Search your library");
            Finish(game, "Next");
            Assert.That(next.Zone, Is.EqualTo(ZoneType.Hand));

            var map = game.Put(0, Real("World Map"));
            var land = game.PutOnTop(0, Real("Fabled Passage"));
            Spend(game, map, "for a land card", "CCC", null, "Fabled Passage");
            Assert.That((land.Zone, map.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
        }

        [Test]
        public void AbilitiesThatAreGivenToOthers()
        {
            // Thornbite Staff
            var game = new TestGame(2).Main();
            var archer = game.Put(0, Named("Archer", 1, 1));
            Equip(game, 0, Real("Thornbite Staff"), archer);
            var victims = new[] { game.Put(1, Named("One", 1, 1)), game.Put(1, Named("Two", 1, 1)) };
            foreach (var victim in victims)
            {
                Spend(game, archer, "1 damage", "CC", On(victim));
                Assert.That((victim.Zone, archer.IsTapped), Is.EqualTo((ZoneType.Graveyard, false)));
            }

            // Zombie Master
            var master = game.Put(0, Real("Zombie Master"));
            var zombie = game.Put(1, Named("Zombie", 2, 2, "Zombie"));
            Spend(game, zombie, "Regenerate", "B");
            Kill(game, zombie, master);
            Assert.That((zombie.Zone, zombie.IsTapped, master.Zone), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Graveyard)));

            // Viridian Longbow
            game = new TestGame(2).Main();
            archer = game.Put(0, Named("Archer", 1, 1));
            Equip(game, 0, Real("Viridian Longbow"), archer);
            Spend(game, archer, "1 damage", "", At(1));
            Assert.That((game.Player(1).Life, archer.IsTapped), Is.EqualTo((39, true)));

            // Ygra makes Food of every creature.
            game.Put(0, Real("Ygra, Eater of All"));
            var food = game.Put(1, Bear);
            Assert.That((food.Effective.HasType("Food"), food.Effective.HasType("Artifact")), Is.EqualTo((true, true)));
            Spend(game, food, "gain 3 life", "CC");
            Assert.That((food.Zone, game.Player(1).Life, game.Named(0, "Ygra, Eater of All").Single().Power), Is.EqualTo((ZoneType.Graveyard, 42, 8)));

            // Squirrel Nest
            var land = game.Put(0, Forest);
            Equip(game, 0, Real("Squirrel Nest"), land);
            Spend(game, land, "Squirrel", "");
            Assert.That((Tokens(game, 0, "Squirrel"), land.IsTapped), Is.EqualTo((1, true)));

            // Retraction Helix
            var ring = game.Put(1, Artifact("Ring"));
            archer.IsTapped = false;
            Play(game, 0, Real("Retraction Helix"), "U", On(archer));
            Finish(game);
            Spend(game, archer, "Return target nonland", "", On(ring));
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void RoilingVortexStopsLifeForOneTurn()
        {
            var game = new TestGame(3).Main();
            var vortex = game.Put(0, Real("Roiling Vortex"));
            Spend(game, vortex, "can't gain life", "R");
            foreach (var p in new[] { 0, 1 })
            {
                HandOver(game, p);
                game.Cast(p, Spell("instant"), "G");
                Finish(game);
            }
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((45, 40)));
        }

        [Test]
        public void MiraclesAreOnlyForTheFirstCardOfATurn()
        {
            foreach (var (card, mana) in new[] { (Real("Temporal Mastery"), "UC"), (Real("Metamorphosis Fanatic"), "BC"), (Real("Redress Fate"), "WCCC"), (Real("Devastation Tide"), "UC"), (Real("Terminus"), "W") })
            {
                foreach (var isFirst in new[] { true, false })
                {
                    var game = new TestGame(2).Main();
                    game.AdvanceTo(TurnStep.PrecombatMain, 1);
                    var spell = game.PutOnTop(0, card);
                    if (!isFirst) game.PutOnTop(0, Forest);
                    game.GiveMana(0, mana);
                    Effects(game).DrawCards(0, isFirst ? 1 : 2);
                    game.Notice();
                    for (var i = 0; i < 20 && spell.Zone != ZoneType.Stack && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
                    {
                        if (game.State.PendingChoice != null) game.Choose(0);
                        else game.PassAround();
                    }
                    Assert.That((spell.Zone, game.Player(0).ManaPool.Total), Is.EqualTo(isFirst ? (ZoneType.Stack, 0) : (ZoneType.Hand, mana.Length)), card.Name);
                }
            }
        }

        [Test]
        public void AfflictForOtherCreatures()
        {
            foreach (var (card, blocked, life) in new[] { (Real("Cyberman Patrol"), Creature(2, 2), 37), (Real("Lost Monarch of Ifnir"), Named("Zombie", 2, 2, "Zombie"), 37), (Real("Lazotep Sliver"), Named("Sliver", 2, 2, "Sliver"), 38) })
            {
                var game = new TestGame(2).Main();
                game.Put(0, card);
                var definition = card.Name == "Cyberman Patrol" ? TestCards.WithStats(MockDecks.Card("Golem", "{1}", "Artifact Creature \u2014 Golem", ""), "2", "2") : blocked;
                var attacker = game.Put(0, definition);
                game.Fight(attacker, At(1), game.Put(1, Named("Guard", 1, 1)));
                Finish(game);
                Assert.That(game.Player(1).Life, Is.EqualTo(life), card.Name);
            }
        }

        [Test]
        public void AppaMakesAlliesForSpellsFromExile()
        {
            var game = new TestGame(2).Main();
            var ring = game.Put(0, Artifact("Ring"));
            Play(game, 0, Real("Appa, Steadfast Guardian"), "WWCC");
            Finish(game, "Ring");
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Exile), "Airbend: it can be cast from exile for {2}.");
            game.GiveMana(0, "CC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(c => c.CardId == ring.InstanceId));
            Finish(game);
            Assert.That((ring.Zone, Tokens(game, 0, "Ally")), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void ThresholdsOfPermanents()
        {
            var game = new TestGame(2).Main();
            var voice = game.Put(0, Real("Voice of the Blessed"));
            Effects(game).AddCounters(voice.InstanceId, CounterType.PlusOnePlusOne, 9);
            Assert.That((voice.HasKeyword(Keyword.Flying), voice.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, false)));
            game.Cast(0, Spell("instant"), "G");
            Finish(game);
            Assert.That(voice.HasKeyword(Keyword.Indestructible), Is.True);

            var bear = game.Put(0, Bear);
            game.Put(0, Real("Hallowed Haunting"));
            for (var i = 0; i < 5; i++) game.Put(0, Spell("enchantment"));
            Assert.That(bear.HasKeyword(Keyword.Flying), Is.False);
            game.Put(0, Spell("enchantment"));
            Assert.That((bear.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, true)));

            game.Put(0, Real("Toby, Beastie Befriender"));
            game.Cast(0, Instant("Create three 1/1 green Saproling creature tokens."), "G");
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Where(c => c.IsToken).Any(t => t.HasKeyword(Keyword.Flying) && !t.HasKeyword(Keyword.Vigilance)), Is.False);
            game = new TestGame(2).Main();
            game.Put(0, Real("Toby, Beastie Befriender"));
            game.Cast(0, Instant("Create three 1/1 green Saproling creature tokens."), "G");
            Finish(game);
            Assert.That(game.Named(0, "Saproling").Any(t => t.HasKeyword(Keyword.Flying)), Is.False);
            game.Cast(0, Instant("Create a 1/1 green Saproling creature token."), "G");
            Finish(game);
            Assert.That(game.Named(0, "Saproling").All(t => t.HasKeyword(Keyword.Flying)), Is.True);
        }

        private static bool CanUse(TestGame game, CardInstance card, string text) => LegalActionGenerator.GetLegalActions(game.State, card.ControllerId).OfType<ActivateAbility>()
            .Any(a => a.CardId == card.InstanceId && card.Effective.Activated[a.AbilityIndex].Text.Contains(text));

        private static bool CanBlock(TestGame game, CardInstance blocker, CardInstance attacker) =>
            ActionRules.GetBlockerError(game.State, blocker.ControllerId, new BlockDeclaration(blocker.InstanceId, attacker.InstanceId)) == null;

        /// <summary>A bear of these colors.</summary>
        private static CardDefinition Colored(string color) => MockDecks.Creature("Bear", string.Concat(color.Select(c => "{" + c + "}")), "Bear", 2, 2);

        /// <summary>One chapter after the other, because the abilities of several at once would go on the stack in any order.</summary>
        private static void GoToChapter(TestGame game, CardInstance saga, int chapter)
        {
            while (saga.GetCounters("lore") < chapter)
            {
                Effects(game).AddCounters(saga.InstanceId, "lore", 1);
                Finish(game);
            }
        }

        private static CardDefinition Legend(string name) => TestCards.WithStats(MockDecks.Card(name, "{G}", "Legendary Creature — Human", ""), "2", "2");
        private static CardDefinition WithFlash(string name) => MockDecks.Card(name, "{G}", "Artifact", "Flash");

        /// <summary>The copy of the other half, which lies in exile as long as its creature is prepared.</summary>
        private static CardInstance FindPrepared(TestGame game, CardInstance creature) => creature.PreparedCopyId is int id ? game.State.GetCard(id) : null;

        [Test]
        public void DalekDroneHurtsWhoeverHadTheCreature()
        {
            var game = new TestGame(3).Main();
            game.Put(1, Named("One", 1, 1));
            game.Put(2, Named("Two", 1, 1));
            Play(game, 0, Real("Dalek Drone"), "BBCCC");
            Finish(game, "Two");
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("40,40,37"));
        }

        [Test]
        public void SpiderPunkLetsNothingBeCounteredOrPrevented()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Spider-Punk"));
            Assert.That(CanCounter(game, "sorcery"), Is.False);
            HandOver(game, 0);
            game.Cast(0, Instant("Prevent all combat damage that would be dealt this turn."), "G");
            Finish(game);
            game.Fight(game.Put(0, Bear), At(1));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
            game.AdvanceTo(TurnStep.PostcombatMain);
            var spider = Play(game, 0, Named("Spider", 1, 1, "Spider"), "G");
            Finish(game, "haste");
            Assert.That(spider.HasKeyword(Keyword.Haste), Is.True);
        }

        [Test]
        public void GoroGoroAndBlitzballLookAtTheTurn()
        {
            var game = new TestGame(2).Main();
            var goro = game.Put(0, Real("Goro-Goro, Disciple of Ryusei"));
            var ball = game.Put(0, Real("Blitzball"));
            var bear = game.Put(0, Bear);
            game.GiveMana(0, "RRRCCC");
            Assert.That((CanUse(game, goro, "5/5"), CanUse(game, ball, "Draw two")), Is.EqualTo((false, false)));
            game.Attack((goro, At(1)));
            Finish(game);
            Assert.That(CanUse(game, goro, "5/5"), Is.False, "It is not modified.");
            Effects(game).AddCounters(goro.InstanceId, CounterType.PlusOnePlusOne, 1);
            Spend(game, goro, "5/5", "RRRCC");
            Assert.That(Tokens(game, 0), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            var hand = game.Player(0).Hand.Count;
            Spend(game, ball, "Draw two", "");
            Assert.That((game.Player(0).Hand.Count - hand, ball.Zone, bear.IsTapped), Is.EqualTo((2, ZoneType.Graveyard, false)));
        }

        [Test]
        public void BilbosGambitReturnsASpell([Values] bool isPromised)
        {
            var game = new TestGame(2).Main();
            var spell = Play(game, 1, WithFlash("Quick"), "G");
            HandOver(game, 0);
            var gambit = game.Put(0, Real("Bilbo's Gambit"), ZoneType.Hand);
            Play(game, 0, gambit, "WC", isPromised ? "Gift a Treasure" : CastSpell.Normally, null, On(spell));
            Finish(game);
            Assert.That((spell.Zone, Tokens(game, 1, "Treasure")), Is.EqualTo((ZoneType.Hand, isPromised ? 1 : 0)));
            HandOver(game, 1);
            game.GiveMana(1, "GGG");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(c => c.CardId == spell.InstanceId), Is.EqualTo(!isPromised));
        }

        [Test]
        public void GoadedCreaturesCannotBlockForAQuasit()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Bothersome Quasit"));
            var (one, two) = (game.Put(1, Named("One", 2, 2)), game.Put(1, Named("Two", 2, 2)));
            var bear = game.Put(0, Bear);
            game.Cast(0, Spell("sorcery"), "G");
            Finish(game, "One");
            game.Attack((bear, At(1)));
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(one.InstanceId, bear.InstanceId)), "");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(two.InstanceId, bear.InstanceId)));
        }

        [Test]
        public void SmallArtifactsThatNeedACreature()
        {
            var game = new TestGame(2).Main();
            var stone = game.Put(0, Real("Magewright's Stone"));
            var (elf, bear) = (game.Put(0, Creature(1, 1, "{T}: Add {G}.", "Elf")), game.Put(0, Bear));
            elf.IsTapped = bear.IsTapped = true;
            game.GiveMana(0, "C");
            var index = stone.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Untap"));
            game.AssertRejected(new ActivateAbility(0, stone.InstanceId, index, new[] { On(bear) }), "");
            Spend(game, stone, "Untap", "", On(elf));
            Assert.That(elf.IsTapped, Is.False);

            var map = game.Put(0, Two("Treasure Map"));
            for (var i = 0; i < 3; i++)
            {
                map.IsTapped = false;
                Spend(game, map, "Scry 1", "C");
            }
            Assert.That((map.Name, Tokens(game, 0, "Treasure"), map.Counters.Values.Sum()), Is.EqualTo(("Treasure Cove", 3, 0)));
            map.IsTapped = false;
            var hand = game.Player(0).Hand.Count;
            Spend(game, map, "Draw a card", "");
            Assert.That((game.Player(0).Hand.Count - hand, Tokens(game, 0, "Treasure")), Is.EqualTo((1, 2)));

            var zirda = game.Put(0, Real("Zirda, the Dawnwaker"));
            var guard = game.Put(1, Named("Guard", 2, 2));
            Spend(game, zirda, "can't block", "C", On(guard));
            bear.IsTapped = false;
            game.Attack((bear, At(1)));
            game.PassAround();
            Assert.That(CanBlock(game, guard, bear), Is.False);
        }

        [Test]
        public void SuspendedSorceriesDoTheirWork()
        {
            // Inevitable Betrayal and Wheel of Fate
            var game = new TestGame(3).Main();
            var giant = game.PutOnTop(1, Named("Giant", 7, 7));
            for (var i = 0; i < 6; i++) game.PutOnTop(1, Forest);
            var betrayal = game.Put(0, Real("Inevitable Betrayal"), ZoneType.Hand);
            var wheel = game.Put(0, Real("Wheel of Fate"), ZoneType.Hand);
            game.GiveMana(0, "UUCRC");
            game.Use(0, betrayal, "Suspend");
            game.Use(0, wheel, "Suspend");
            Assert.That((betrayal.GetCounters("time"), wheel.GetCounters("time"), betrayal.Zone), Is.EqualTo((3, 4, ZoneType.Exile)));
            for (var i = 0; i < 3; i++)
            {
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game, "P1", "Giant");
            }
            Assert.That((giant.Zone, giant.ControllerId, giant.OwnerId, betrayal.Zone), Is.EqualTo((ZoneType.Battlefield, 0, 1, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            FillHand(game, 2, 3);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Hand.Count)), Is.EqualTo("7,7,7"));
        }

        [Test]
        public void DisturbedCreaturesAreExiled()
        {
            var game = new TestGame(2).Main();
            var veteran = game.Put(0, Two("Lunarch Veteran"), ZoneType.Graveyard);
            PlayFace(game, 0, veteran, 1, "WC", "Disturb");
            Finish(game);
            Assert.That((veteran.Name, veteran.HasKeyword(Keyword.Flying)), Is.EqualTo(("Luminous Phantom", true)));
            Kill(game, game.Put(0, Bear));
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            Kill(game, veteran);
            Assert.That((veteran.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 41)));

            var hermit = game.Put(0, Two("Malevolent Hermit"));
            var spell = Play(game, 1, WithFlash("Ring"), "G");
            HandOver(game, 0);
            Spend(game, hermit, "Counter", "U", On(spell), "No");
            Assert.That((spell.Zone, hermit.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));

            var mimic = game.Put(0, Two("Mirrorhall Mimic"), ZoneType.Graveyard);
            var bear = game.Put(0, Named("Model", 3, 3));
            Finish(game);
            PlayFace(game, 0, mimic, 1, "UUCCC", "Disturb", null, On(bear));
            Finish(game);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            var token = game.Named(0, "Model").Single(c => c.IsToken);
            Assert.That((token.Power, token.Effective.HasType("Spirit")), Is.EqualTo((3, true)));
        }

        [Test]
        public void SagasOfThePraetors()
        {
            // III of The Great Synthesis
            var game = new TestGame(2).Main();
            var saga = Turned(game, 0, Two("Jin-Gitaxias"));
            GoToChapter(game, saga, 2);
            EmptyHand(game, 0);
            var (first, second, land) = (game.Put(0, Named("First", 5, 5), ZoneType.Hand), game.Put(0, Named("Second", 5, 5), ZoneType.Hand), game.Put(0, Forest, ZoneType.Hand));
            Effects(game).AddCounters(saga.InstanceId, "lore", 1);
            Finish(game, "First", "Second");
            Assert.That((first.Zone, second.Zone, land.Zone, saga.Zone, saga.Name), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Hand, ZoneType.Battlefield, "Jin-Gitaxias")));

            // III of The Grand Evolution
            game = new TestGame(2).Main();
            saga = Turned(game, 0, Two("Vorinclex"));
            var giant = game.Put(0, Named("Giant", 5, 5));
            GoToChapter(game, saga, 3);
            var victims = new[] { game.Put(1, Named("One", 2, 2)), game.Put(1, Named("Two", 2, 2)) };
            foreach (var victim in victims) Spend(game, giant, "fights", "C", On(victim));
            Assert.That((victims.All(v => v.Zone == ZoneType.Graveyard), giant.DamageMarked, saga.Name), Is.EqualTo((true, 4, "Vorinclex")));
        }

        [Test]
        public void ABlossomingTortoiseForLandCreatures()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Blossoming Tortoise"));
            var land = game.Put(0, Real("Celestial Colonnade"));
            Spend(game, land, "becomes", "WUCC");
            Assert.That((land.IsCreature, land.Power, land.Toughness), Is.EqualTo((true, 5, 5)), "It costs {3}{W}{U} without the Tortoise.");
        }

        // ---------------------------------------------------------------- Places 3,500 to 5,500

        [Test]
        public void MoreHalves()
        {
            // Expensive Taste
            var game = new TestGame(2).Main();
            var (top, under) = (game.PutOnTop(1, Artifact("Under", 1)), game.PutOnTop(1, Forest));
            var dragon = Second(game, 0, Two("Decadent Dragon"), "BCC", At(1));
            Finish(game);
            Assert.That((top.IsHidden, under.IsHidden, dragon.Zone), Is.EqualTo((true, true, ZoneType.Exile)));
            game.Submit(new PlayLand(0, under.InstanceId));
            Play(game, 0, top, "C");
            Finish(game);
            Assert.That((top.ControllerId, under.ControllerId, top.IsHidden), Is.EqualTo((0, 0, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Play(game, 0, dragon, "RRCC");
            Finish(game);
            Assert.That(dragon.Zone, Is.EqualTo(ZoneType.Battlefield));

            // Lasting Fayth, Allure of Power, Seek the Heart
            game = new TestGame(2).Main();
            for (var i = 0; i < 4; i++) game.Put(0, Forest);
            Second(game, 0, Two("Zanarkand, Ancient Metropolis"), "GGCCCC");
            Finish(game);
            Assert.That(game.Named(0, "Hero").Single().Power, Is.EqualTo(5));
            var (bear, hand) = (game.Put(0, Bear), game.Player(0).Hand.Count);
            game.Put(0, Named("Giant", 9, 9));
            Second(game, 0, Two("My Precious"), "BC");
            Finish(game, "Bear");
            Assert.That((bear.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 2)));
            var hero = game.PutOnTop(0, Legend("Somebody"));
            Second(game, 0, Two("The Arkenstone"), "WCC");
            Finish(game, "Somebody");
            Assert.That(hero.Zone, Is.EqualTo(ZoneType.Hand));

            // Can't Wake Up, Ysgard's Call, Tail the Suspect
            var library = game.Player(1).Library.Count;
            Second(game, 0, Two("Cruel Somnophage"), "UC", At(1));
            Finish(game);
            Assert.That(library - game.Player(1).Library.Count, Is.EqualTo(4));
            var horn = game.Put(0, Two("Horn of Valhalla"), ZoneType.Hand);
            PlayFace(game, 0, horn, 1, "WWCCC", null, 3);
            Finish(game);
            Assert.That(Tokens(game, 0, "Soldier"), Is.EqualTo(3));
            Second(game, 0, Two("Kellan, Inquisitive Prodigy"), "GU");
            Finish(game);
            Assert.That(Tokens(game, 0, "Clue"), Is.EqualTo(1));
            foreach (var name in new[] { "Forest", "Island" })
            {
                var land = game.Put(0, MockDecks.BasicLand(name[0] == 'F' ? 'G' : 'U'), ZoneType.Hand);
                game.Submit(new PlayLand(0, land.InstanceId));
            }
        }

        [Test]
        public void AncestralRecallOfTheEmeritus()
        {
            var game = new TestGame(2).Main();
            var wizard = Play(game, 0, Two("Emeritus of Ideation"), "UUCCC");
            Finish(game);
            var hand = game.Player(0).Hand.Count;
            for (var i = 0; i < 8; i++) game.Put(0, Forest, ZoneType.Graveyard);
            PlayFace(game, 0, FindPrepared(game, wizard), 1, "U", null, null, At(0));
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, FindPrepared(game, wizard) == null), Is.EqualTo((3, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Attack((wizard, At(1)));
            Finish(game, "Yes");
            Assert.That((game.Player(0).Exile.Count(c => c.Name == "Forest"), FindPrepared(game, wizard)?.Name), Is.EqualTo((8, "Ancestral Recall")));
        }

        [Test]
        public void AurasThatLookAtColors()
        {
            foreach (var color in new[] { "W", "U", "WU" })
            {
                var game = new TestGame(2).Main();
                var (bear, guard) = (game.Put(0, Colored(color)), game.Put(1, Bear));
                Equip(game, 0, Real("Steel of the Godhead"), bear);
                game.Attack((bear, At(1)));
                game.PassAround();
                Assert.That((bear.Power, bear.HasKeyword(Keyword.Lifelink), CanBlock(game, guard, bear)), Is.EqualTo((color == "WU" ? 4 : 3, color != "U", color == "W")), color);
            }
            foreach (var color in new[] { "U", "B" })
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Colored(color));
                Equip(game, 0, Real("Helm of the Ghastlord"), bear);
                var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
                game.Fight(bear, At(1));
                game.PassAround();
                Finish(game);
                Assert.That(string.Join(",", game.State.Players.Select(p => p.Hand.Count - hands[p.PlayerId])), Is.EqualTo(color == "U" ? "1,0" : "0,-1"), color);
            }
        }

        [Test]
        public void ANyxbornHydraOnACreature()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var hydra = game.Put(0, Real("Nyxborn Hydra"), ZoneType.Hand);
            PlayFace(game, 0, hydra, hydra.PlayableFaces.Last(), "GGCCC", null, 3, On(bear));
            Finish(game);
            Assert.That((hydra.IsCreature, Counters(hydra), bear.Power, bear.HasKeyword(Keyword.Trample), bear.HasKeyword(Keyword.Reach)), Is.EqualTo((false, 3, 5, true, true)));
            Kill(game, bear);
            Assert.That((hydra.IsCreature, hydra.Power, hydra.Toughness), Is.EqualTo((true, 3, 4)));
        }

        [Test]
        public void SlicerGoesAroundTheTable()
        {
            var game = new TestGame(3).Main();
            var slicer = game.Put(0, Two("Slicer, Hired Muscle"));
            slicer.IsTapped = true;
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Finish(game, "Yes");
            Assert.That((slicer.ControllerId, slicer.IsTapped, slicer.HasKeyword(Keyword.GoadedBy + "0")), Is.EqualTo((1, false, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            HandOver(game, 1);
            game.Cast(1, Instant("Each player sacrifices a creature of their choice."), "G");
            Finish(game);
            Assert.That(slicer.Zone, Is.EqualTo(ZoneType.Battlefield), "It can't be sacrificed.");
            game.Attack((slicer, At(2)));
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That(slicer.ControllerId, Is.EqualTo(0));
            Finish(game, "No");
            Assert.That((slicer.Name, slicer.ControllerId, slicer.IsCreature), Is.EqualTo(("Slicer, High-Speed Antagonist", 0, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(slicer.IsCreature, Is.True, "Living metal.");
            game.Fight(slicer, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(slicer.Name, Is.EqualTo("Slicer, Hired Muscle"));
        }
    }
}

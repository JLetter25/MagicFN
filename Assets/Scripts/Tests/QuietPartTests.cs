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
    public sealed partial class QuietPartTests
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
        private static void GoToChapter(TestGame game, CardInstance saga, int chapter, params string[] answers)
        {
            for (var i = saga.GetCounters("lore"); i < chapter; i++)
            {
                Effects(game).AddCounters(saga.InstanceId, "lore", 1);
                Finish(game, answers);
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

        [Test]
        public void RalNeonateSorinAndTheirAbilities()
        {
            // Ral, Leyline Prodigy: the draw needs a blue permanent, and -8 lets you cast what it exiles.
            foreach (var isBlue in new[] { false, true })
            {
                var game = new TestGame(2).Main();
                var ral = Turned(game, 0, Two("Ral, Monsoon Mage"));
                Effects(game).AddCounters(ral.InstanceId, "loyalty", 12);
                if (isBlue) game.Put(0, Colored("U"));
                var hand = game.Player(0).Hand.Count;
                game.Submit(new ActivateAbility(0, ral.InstanceId, 1, new[] { At(1) }));
                Finish(game);
                Assert.That((game.Player(1).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((38, isBlue ? 1 : 0)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                var (spell, bear) = (game.PutOnTop(0, Sorcery("You gain 5 life.", "{G}{G}{G}")), game.PutOnTop(0, Bear));
                game.Use(0, ral, "Exile the top eight");
                Finish(game);
                Assert.That((spell.Zone, bear.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
                Play(game, 0, spell, "");
                Finish(game);
                Assert.That((game.Player(0).Life, LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == bear.InstanceId)), Is.EqualTo((45, false)));
            }

            // Sorin, Ravenous Neonate
            foreach (var isWhite in new[] { false, true })
            {
                var game = new TestGame(2).Main();
                var sorin = Turned(game, 0, Two("Sorin of House Markov"));
                Effects(game).AddCounters(sorin.InstanceId, "loyalty", 12);
                if (isWhite) game.Put(0, Colored("W"));
                game.Cast(0, Spell("instant"), "G");
                Finish(game);
                Spend(game, sorin, "damage equal", "", At(1));
                Assert.That(game.Player(1).Life, Is.EqualTo(35));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                var bear = game.Put(1, Bear);
                Spend(game, sorin, "Gain control", "", On(bear));
                Assert.That((bear.ControllerId, bear.Effective.HasType("Vampire"), bear.HasKeyword(Keyword.Lifelink)), Is.EqualTo((0, true, isWhite)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                Spend(game, sorin, "Create a Food", "");
                Assert.That(Tokens(game, 0, "Food"), Is.EqualTo(1));
            }
        }

        [Test]
        public void MorePlaneswalkersOnTheirOtherSide()
        {
            // Ajani: 0 with a red permanent, and -4.
            foreach (var isRed in new[] { false, true })
            {
                var game = new TestGame(3).Main();
                var ajani = Turned(game, 0, Two("Ajani, Nacatl Pariah"));
                Effects(game).AddCounters(ajani.InstanceId, "loyalty", 8);
                if (isRed) game.Put(0, Colored("R"));
                game.Use(0, ajani, "Create a 2/1");
                game.ResolveStack();
                Assert.That(game.State.PendingChoice != null, Is.EqualTo(isRed), "Without a red permanent nobody is asked for a target.");
                Finish(game, "P2");
                Assert.That((Tokens(game, 0), game.Player(2).Life), Is.EqualTo((1, isRed ? 38 : 40)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                var kept = new[] { game.Put(1, Bear), game.Put(1, Artifact("Ring")), game.Put(1, Spell("enchantment")), game.Put(1, Forest) };
                game.Put(1, Artifact("Other"));
                game.Put(1, Named("Other", 1, 1));
                game.Use(0, ajani, "Each opponent chooses");
                Finish(game, "Bear", "Ring", "Charm");
                Assert.That((game.Player(1).Battlefield.Count, kept.All(k => k.Zone == ZoneType.Battlefield)), Is.EqualTo((4, true)));
            }

            // Liliana: -X and the emblem.
            {
                var game = new TestGame(2).Main();
                var liliana = Turned(game, 0, Two("Liliana, Heretical Healer"));
                Effects(game).AddCounters(liliana.InstanceId, "loyalty", 12);
                var (two, legend) = (game.Put(0, MockDecks.Creature("Two", "{1}{G}", "Beast", 2, 2), ZoneType.Graveyard), game.Put(0, Legend("Hero"), ZoneType.Graveyard));
                var index = liliana.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("mana value X"));
                game.AssertRejected(new ActivateAbility(0, liliana.InstanceId, index, new[] { On(two) }, null, 1), "");
                game.AssertRejected(new ActivateAbility(0, liliana.InstanceId, index, new[] { On(legend) }, null, 1), "");
                game.Submit(new ActivateAbility(0, liliana.InstanceId, index, new[] { On(two) }, null, 2));
                Finish(game);
                Assert.That((two.Zone, liliana.Loyalty), Is.EqualTo((ZoneType.Battlefield, 10)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                game.Use(0, liliana, "emblem");
                Finish(game);
                var foe = game.Put(1, Bear);
                Kill(game, foe, two);
                Assert.That(foe.Zone, Is.EqualTo(ZoneType.Graveyard));
                game.AdvanceTo(TurnStep.EndStep, 0);
                Finish(game);
                Assert.That((foe.ControllerId, foe.Zone, two.Zone), Is.EqualTo((0, ZoneType.Battlefield, ZoneType.Battlefield)));
            }

            // Grist: +1 with a black card, -2 and -6.
            foreach (var isBlack in new[] { false, true })
            {
                var game = new TestGame(2).Main();
                var grist = Turned(game, 0, Two("Grist, Voracious Larva"));
                Effects(game).AddCounters(grist.InstanceId, "loyalty", 12);
                game.PutOnTop(0, Colored(isBlack ? "B" : "G"));
                game.PutOnTop(0, Forest);
                game.Use(0, grist, "Insect creature token");
                Finish(game);
                Assert.That((game.Player(0).Graveyard.Count, game.Player(0).Battlefield.Single(c => c.IsToken).HasKeyword(Keyword.Deathtouch)), Is.EqualTo((2, isBlack)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                game.Use(0, grist, "a copy of");
                Finish(game);
                var copy = game.Named(0, "Bear").Single();
                Assert.That((copy.IsToken, copy.Power, copy.Effective.HasType("Insect"), string.Join(",", copy.Effective.Colors.OrderBy(c => c))), Is.EqualTo((true, 1, true, "B,G")));
            }
        }

        [Test]
        public void JeskaTriplesAndBurns()
        {
            var game = new TestGame(3).Main();
            var jeska = game.Put(0, Real("Jeska, Thrice Reborn"));
            Effects(game).AddCounters(jeska.InstanceId, "loyalty", 4);
            var bear = game.Put(0, Bear);
            game.Use(0, jeska, "Choose target creature", On(bear));
            Finish(game);
            game.Fight(bear, At(1));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var index = jeska.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("up to three"));
            var victim = game.Put(1, Named("Victim", 3, 3));
            game.Submit(new ActivateAbility(0, jeska.InstanceId, index, new[] { At(1), At(2), On(victim) }, null, 3));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life, victim.Zone, jeska.Loyalty), Is.EqualTo((31, 37, ZoneType.Graveyard, 1)));
        }

        [Test]
        public void LandsOfTheThirdHalf()
        {
            var game = new TestGame(2).Main();
            // Adanto and Azcanta
            var adanto = Turned(game, 0, Two("Legion's Landing"));
            Spend(game, adanto, "Vampire", "WCC");
            Assert.That(game.Named(0, "Vampire").Single().HasKeyword(Keyword.Lifelink), Is.True);
            var azcanta = Turned(game, 0, Two("Search for Azcanta"));
            var ring = game.PutOnTop(0, Artifact("Ring"));
            game.PutOnTop(0, Bear);
            Spend(game, azcanta, "top four", "UCC", null, "Ring");
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Hand));

            // Atzal
            var atzal = Turned(game, 0, Two("Journey to Eternity"));
            var dead = game.Put(0, Bear, ZoneType.Graveyard);
            Spend(game, atzal, "Return target creature", "BGCCC", On(dead));
            Assert.That(dead.Zone, Is.EqualTo(ZoneType.Battlefield));

            // Interplanar Beacon: two different colors, and only for planeswalkers.
            game = new TestGame(2).Main();
            var beacon = game.Put(0, Real("Interplanar Beacon"));
            game.GiveMana(0, "C");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Last(t => t.CardId == beacon.InstanceId));
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That((game.Player(0).ManaPool.Total, new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G }.Count(c => game.Player(0).ManaPool[c] > 1)), Is.EqualTo((2, 0)));
            var (walker, bear) = (game.Put(0, MockDecks.Card("Walker", "{2}", "Planeswalker \u2014 Test", ""), ZoneType.Hand), game.Put(0, Artifact("Two", 2), ZoneType.Hand));
            Assert.That(Castable(game, 0), Does.Not.Contain("Two"));

            // Kor Haven
            var haven = game.Put(1, Real("Kor Haven"));
            game = new TestGame(2).Main();
            haven = game.Put(1, Real("Kor Haven"));
            var attacker = game.Put(0, Bear);
            game.Attack((attacker, At(1)));
            Spend(game, haven, "Prevent", "WC", On(attacker));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));

            // Lilypad Village
            game = new TestGame(2).Main();
            var village = game.Put(0, Real("Lilypad Village"));
            game.GiveMana(0, "U");
            Assert.That(CanUse(game, village, "Surveil"), Is.False);
            Play(game, 0, Named("Frog", 1, 1, "Frog"), "G");
            Finish(game);
            var library = game.Player(0).Library.Count;
            Spend(game, village, "Surveil", "");
            Assert.That(game.Player(0).Library.Count + game.Player(0).Graveyard.Count, Is.EqualTo(library));
        }

        [Test]
        public void ArtifactsWithHighPrices()
        {
            // Vexing Puzzlebox: 100 counters.
            var game = new TestGame(2).Main();
            var box = game.Put(0, Real("Vexing Puzzlebox"));
            Effects(game).AddCounters(box.InstanceId, "charge", 99);
            Assert.That(CanUse(game, box, "Remove 100"), Is.False);
            Effects(game).AddCounters(box.InstanceId, "charge", 2);
            var ring = game.PutOnTop(0, Artifact("Ring", 9));
            Spend(game, box, "Remove 100", "", null, "Ring");
            Assert.That((ring.Zone, box.GetCounters("charge")), Is.EqualTo((ZoneType.Battlefield, 1)));

            // Glass-Cast Heart: thirteen Blood tokens.
            var heart = game.Put(0, Real("Glass-Cast Heart"));
            game.GiveMana(0, "BBB");
            Assert.That(CanUse(game, heart, "thirteen"), Is.False);
            Spend(game, heart, "Vampire creature token", "");
            Assert.That((game.Player(0).Life, Tokens(game, 0, "Vampire")), Is.EqualTo((39, 1)));
            heart.IsTapped = false;
            game.Cast(0, Instant("Create thirteen Blood tokens."), "G");
            Finish(game);
            Spend(game, heart, "thirteen", "");
            Assert.That((game.Player(0).Life, game.Player(1).Life, Tokens(game, 0, "Blood")), Is.EqualTo((52, 27, 0)));

            // Phial of Galadriel: only with 5 or less life, and with an empty hand.
            game = new TestGame(2).Main();
            game.Put(0, Real("Phial of Galadriel"));
            Effects(game).ChangeLife(0, -34);
            game.Cast(0, Instant("You gain 1 life."), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(7));
            Effects(game).ChangeLife(0, -2);
            EmptyHand(game, 0);
            game.Cast(0, Instant("You gain 2 life. Draw two cards."), "G");
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((9, 3)), "Only the first card is drawn with an empty hand.");
        }

        [Test]
        public void AFriendOfDragonsGainsLife()
        {
            var game = new TestGame(2).Main();
            var nurturer = game.Put(0, Real("Scaled Nurturer"));
            game.Submit(new TapForMana(0, nurturer.InstanceId));
            Play(game, 0, Named("Bear", 2, 2), "");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            nurturer.IsTapped = false;
            game.Submit(new TapForMana(0, nurturer.InstanceId));
            Play(game, 0, Named("Dragon", 4, 4, "Dragon"), "");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void AvatarsAndTheirSeasons()
        {
            // Avatar Roku: mana that stays until the end of combat, for every attack of anybody.
            var game = new TestGame(3).Main();
            var roku = game.Put(1, Real("Avatar Roku, Firebender"));
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(2)));
            Finish(game);
            Assert.That(game.Player(1).ManaPool[ManaType.R], Is.EqualTo(6));
            game.PassAround();
            game.PassAround();
            Assert.That((game.State.Step.ToString().Contains("ombat"), game.Player(1).ManaPool[ManaType.R]), Is.EqualTo((true, 6)));
            HandOver(game, 1);
            Spend(game, roku, "+3/+0", "", On(roku));
            Assert.That((roku.Power, game.Player(1).ManaPool[ManaType.R]), Is.EqualTo((9, 3)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(0));

            // Avatar Yangchen: the second spell of each turn.
            game = new TestGame(2).Main();
            Turned(game, 0, Two("The Legend of Yangchen"));
            var ring = game.Put(1, Artifact("Ring", 5));
            CastFree(game, 0);
            Finish(game);
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Battlefield));
            CastFree(game, 0);
            Finish(game, "Ring");
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Exile));
            HandOver(game, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Play(game, 1, ring, "CC");
            Finish(game);
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Battlefield), "Its owner may cast it for {2}.");
        }

        [Test]
        public void SwiftReconfigurationMakesAVehicle()
        {
            var game = new TestGame(2).Main();
            var giant = game.Put(0, Named("Giant", 5, 5));
            var hero = game.Put(0, Named("Hero", 5, 5));
            Play(game, 0, Real("Swift Reconfiguration"), "W", On(giant));
            Finish(game);
            Assert.That((giant.IsCreature, giant.Effective.HasType("Vehicle"), giant.Effective.HasType("Artifact")), Is.EqualTo((false, true, true)));
            game.Use(0, giant, "Crew");
            Finish(game, "Hero");
            Assert.That((giant.IsCreature, giant.Power, hero.IsTapped), Is.EqualTo((true, 5, true)));
        }

        [Test]
        public void ATalentedBandit()
        {
            var game = new TestGame(3).Main();
            FillHand(game, 1, 3);
            game.Put(1, Bear, ZoneType.Hand);
            FillHand(game, 2, 3);
            var talent = Play(game, 0, Real("Bandit's Talent"), "BC");
            Finish(game, "Yes", "Bear");
            Assert.That(string.Join(",", game.State.Players.Skip(1).Select(p => p.Hand.Count)), Is.EqualTo("3,1"));
            Spend(game, talent, "Level 2", "B");
            Spend(game, talent, "Level 3", "BCCC");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Finish(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(38));
            FillHand(game, 1, 1);
            EmptyHand(game, 2);
            EmptyHand(game, 0);
            game.AdvanceTo(TurnStep.Draw, 0);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3), "One, and one for each of the two.");
        }

        [Test]
        public void ArchitectAndLordAndKnight()
        {
            // Architect of Restoration: attacks or blocks.
            var game = new TestGame(2).Main();
            var fox = Turned(game, 1, Two("The Restoration of Eiganjo"));
            game.Fight(game.Put(0, Bear), At(1), fox);
            Finish(game);
            Assert.That(Tokens(game, 1, "Spirit"), Is.EqualTo(1));

            // The Lord Master of Hell
            game = new TestGame(3).Main();
            var lord = Turned(game, 0, Two("The Emperor of Palamecia"));
            for (var i = 0; i < 3; i++) game.Put(0, Spell("sorcery"), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(0, Forest, ZoneType.Graveyard);
            game.Attack((lord, At(1)));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((37, 37)));

            // Merry: only together with another legend.
            game = new TestGame(2).Main();
            var merry = game.Put(0, Real("Merry, Esquire of Rohan"));
            var (bear, hero) = (game.Put(0, Bear), game.Put(0, Legend("Hero")));
            var hand = game.Player(0).Hand.Count;
            game.Attack((merry, At(1)), (bear, At(1)));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
            game = new TestGame(2).Main();
            (merry, hero) = (game.Put(0, Real("Merry, Esquire of Rohan")), game.Put(0, Legend("Hero")));
            hand = game.Player(0).Hand.Count;
            game.Attack((merry, At(1)), (hero, At(1)));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void StifleForBothKindsOfAbilities()
        {
            var game = new TestGame(2).Main();
            var seer = game.Put(0, Named("Seer", 1, 1));
            Play(game, 0, Creature(1, 1, "When this creature enters, you gain 5 life."), "GGG");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            HandOver(game, 1);
            Play(game, 1, Real("Stifle"), "U", GameTarget.Ability(game.State.Stack.Last().Id));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            var ring = game.Put(0, Creature(1, 1, "{G}: You gain 5 life."));
            game.GiveMana(0, "G");
            game.Use(0, ring, "gain 5");
            HandOver(game, 1);
            Play(game, 1, Real("Stifle"), "U", GameTarget.Ability(game.State.Stack.Last().Id));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void PrestonVanishesWithFiveIllusions()
        {
            var game = new TestGame(2).Main();
            var preston = game.Put(0, Real("Preston, the Vanisher"));
            var ring = game.Put(1, Artifact("Ring"));
            game.Cast(0, Instant("Create four 1/1 blue Illusion creature tokens."), "G");
            Finish(game);
            game.GiveMana(0, "WC");
            Assert.That(CanUse(game, preston, "Exile target"), Is.False);
            var bear = game.Put(0, Bear, ZoneType.Hand);
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Battlefield);
            Finish(game);
            var copy = game.Named(0, "Bear").Single(c => c.IsToken);
            Assert.That((copy.Power, copy.Toughness, copy.Effective.HasType("Illusion")), Is.EqualTo((0, 1, true)));
            Spend(game, preston, "Exile target", "", On(ring));
            Assert.That((ring.Zone, Tokens(game, 0)), Is.EqualTo((ZoneType.Exile, 0)));
        }

        [Test]
        public void ANagaMakesEverybodyTheSame()
        {
            var game = new TestGame(2).Main();
            var naga = game.Put(0, Real("Naga Fleshcrafter"), ZoneType.Graveyard);
            var (giant, bear, hero) = (game.Put(0, Named("Giant", 5, 5)), game.Put(0, Bear), game.Put(0, Legend("Hero")));
            game.GiveMana(0, "UCC");
            var index = naga.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("+1/+1 counter"));
            game.AssertRejected(new ActivateAbility(0, naga.InstanceId, index, new[] { On(hero) }), "");
            Spend(game, naga, "+1/+1 counter", "", On(giant));
            Assert.That((naga.Zone, giant.Power, bear.Name, bear.Power, hero.Name), Is.EqualTo((ZoneType.Exile, 6, "Giant", 5, "Giant")));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((bear.Name, hero.Name, giant.Power), Is.EqualTo(("Bear", "Hero", 6)));
        }

        [Test]
        public void ReturningFromTheGraveyardAfterAnAttack()
        {
            var game = new TestGame(2).Main();
            var champion = game.Put(0, Real("Bloodsoaked Champion"), ZoneType.Graveyard);
            game.GiveMana(0, "BC");
            Assert.That(CanUse(game, champion), Is.False);
            game.Attack((game.Put(0, Bear), At(1)));
            Spend(game, champion, "to the battlefield", "BC");
            Assert.That(champion.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void CondemnedCreaturesGiveLife()
        {
            var game = new TestGame(2).Main();
            var (giant, bear) = (game.Put(0, Named("Giant", 5, 6)), game.Put(0, Bear));
            game.Attack((giant, At(1)));
            HandOver(game, 1);
            var condemn = game.Put(1, Real("Condemn"), ZoneType.Hand);
            game.GiveMana(1, "W");
            game.AssertRejected(new CastSpell(1, condemn.InstanceId, 0, new[] { On(bear) }), "");
            Play(game, 1, condemn, "", null, null, On(giant));
            Finish(game);
            Assert.That((game.Player(0).Library.Last() == giant, game.Player(0).Life), Is.EqualTo((true, 46)));
        }

        [Test]
        public void ASiegeInTheWoods()
        {
            foreach (var choice in new[] { "Temur", "Sultai" })
            {
                var game = new TestGame(2).Main();
                Play(game, 0, Real("Glacierwood Siege"), "GUC");
                Finish(game, choice);
                var land = game.Put(0, Forest, ZoneType.Graveyard);
                var library = game.Player(1).Library.Count;
                CastFree(game, 0);
                Finish(game, "P1");
                Assert.That(library - game.Player(1).Library.Count, Is.EqualTo(choice == "Temur" ? 4 : 0));
                Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(p => p.CardId == land.InstanceId), Is.EqualTo(choice == "Sultai"));
            }
        }

        [Test]
        public void JoleneSpendsTreasures()
        {
            var game = new TestGame(3).Main();
            var jolene = game.Put(0, Real("Jolene, the Plunder Queen"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Attack((game.Put(1, Bear), At(2)));
            Finish(game);
            Assert.That((Tokens(game, 1, "Treasure"), Tokens(game, 0, "Treasure")), Is.EqualTo((1, 0)));
            HandOver(game, 0);
            game.Cast(0, Instant("Create three Treasure tokens."), "G");
            Finish(game);
            Assert.That((Tokens(game, 0, "Treasure"), CanUse(game, jolene)), Is.EqualTo((4, false)));
            HandOver(game, 0);
            game.Cast(0, Instant("Create a Treasure token."), "G");
            Finish(game);
            Spend(game, jolene, "Sacrifice five", "");
            Assert.That((Tokens(game, 0, "Treasure"), Counters(jolene)), Is.EqualTo((1, 5)));
        }

        [Test]
        public void SagasThatBecomeCreatures()
        {
            // Likeness of the Seeker
            var game = new TestGame(2).Main();
            var saga = Play(game, 0, Two("Azusa's Many Journeys"), "GC");
            Finish(game);
            GoToChapter(game, saga, 2);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            Effects(game).AddCounters(saga.InstanceId, "lore", 1);
            Finish(game);
            Assert.That((saga.Name, saga.Zone), Is.EqualTo(("Likeness of the Seeker", ZoneType.Battlefield)));
            for (var i = 0; i < 4; i++) game.Put(0, Forest).IsTapped = true;
            saga.SummoningSickness = false;
            game.Fight(saga, At(1), game.Put(1, Bear));
            Finish(game, "Forest");
            Assert.That(game.Named(0, "Forest").Count(l => l.IsTapped), Is.EqualTo(1));

            // Summon: Esper Maduin
            game = new TestGame(2).Main();
            game.PutOnTop(0, Bear);
            var origins = game.Put(0, Two("Esper Origins"), ZoneType.Graveyard);
            Play(game, 0, origins, "GCCC", "Flashback");
            var bear = game.Put(0, Bear);
            var hand = game.Player(0).Hand.Count;
            Finish(game);
            Assert.That((origins.Name, origins.GetCounters("finality"), origins.IsCreature, game.Player(0).Life), Is.EqualTo(("Summon: Esper Maduin", 1, true, 42)));
            Effects(game).AddCounters(origins.InstanceId, "lore", 1);
            Finish(game);
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(2));
            Effects(game).AddCounters(origins.InstanceId, "lore", 1);
            Finish(game);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Trample), origins.Zone), Is.EqualTo((4, true, ZoneType.Exile)), "The finality counter exiles it.");
        }

        [Test]
        public void OtherCreaturesHaveDethroneAndPersist()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Marchesa, the Black Rose"));
            var bear = game.Put(0, Bear);
            Effects(game).ChangeLife(1, 1);
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That(Counters(bear), Is.EqualTo(1));
            Kill(game, bear);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((bear.Zone, bear.ControllerId, Counters(bear)), Is.EqualTo((ZoneType.Battlefield, 0, 0)));

            game = new TestGame(2).Main();
            var isilu = Turned(game, 0, Two("Eirdu, Carrier of Dawn"));
            Assert.That(isilu.Name, Is.EqualTo("Isilu, Carrier of Twilight"));
            bear = game.Put(0, Named("Beast", 3, 3));
            Kill(game, bear);
            Assert.That((bear.Zone, bear.Power), Is.EqualTo((ZoneType.Battlefield, 2)));
            Kill(game, bear);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));

            // Sidar Kondo has flanking itself: a creature without it that blocks gets -1/-1.
            game = new TestGame(2).Main();
            var knight = game.Put(0, Real("Sidar Kondo of Jamuraa"));
            var guard = game.Put(1, Creature(3, 3, "Reach"));
            game.Fight(knight, At(1), guard);
            Finish(game);
            Assert.That((guard.Power, guard.Toughness), Is.EqualTo((2, 2)));
        }

        [Test]
        public void AFragmentOfEmrakul()
        {
            var game = new TestGame(3).Main();
            var fragment = game.Put(0, Two("Cryptolith Fragment"));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == fragment.InstanceId));
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("39,39,39"));
            foreach (var p in new[] { 0, 1 }) Effects(game).ChangeLife(p, -29);
            for (var i = 0; i < 2; i++)
            {
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game);
                Assert.That(fragment.Name, Is.EqualTo(i == 0 ? "Cryptolith Fragment" : "Aurora of Emrakul"));
                Effects(game).ChangeLife(2, -29);
            }
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Effects(game).ChangeLife(2, 40);
            game.Attack((fragment, At(1)));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((7, 10)));
        }

        [Test]
        public void SacrificesOfTheGraveyardDecks()
        {
            // Dina, Essence Brewer
            var game = new TestGame(2).Main();
            var dina = game.Put(0, Real("Dina, Essence Brewer"));
            var (giant, bear, hand) = (game.Put(0, Named("Giant", 5, 5)), game.Put(0, Bear), game.Player(0).Hand.Count);
            Spend(game, dina, "gain X life", "CC", On(bear), "Giant");
            Assert.That((game.Player(0).Life, Counters(bear), giant.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((45, 5, ZoneType.Graveyard, 1)));

            // Nemata, Primeval Warden
            var nemata = game.Put(0, Real("Nemata, Primeval Warden"));
            var foe = game.Put(1, Bear);
            Kill(game, foe);
            Assert.That((foe.Zone, Tokens(game, 0, "Saproling")), Is.EqualTo((ZoneType.Exile, 1)));
            Spend(game, nemata, "+2/+2", "G");
            Assert.That((nemata.Power, Tokens(game, 0, "Saproling")), Is.EqualTo((5, 0)));
            game.Cast(0, Instant("Create two 1/1 green Saproling creature tokens."), "G");
            Finish(game);
            hand = game.Player(0).Hand.Count;
            Spend(game, nemata, "Draw a card", "BC");
            Assert.That((game.Player(0).Hand.Count - hand, Tokens(game, 0, "Saproling")), Is.EqualTo((1, 0)), "Dina draws only once each turn.");

            // Soul of Windgrace
            var soul = game.Put(0, Real("Soul of Windgrace"));
            for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Hand);
            var life = game.Player(0).Life;
            Spend(game, soul, "gain 3", "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(life + 3));
            hand = game.Player(0).Hand.Count;
            Spend(game, soul, "Draw a card", "RC");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
            Spend(game, soul, "indestructible", "BCC");
            Kill(game, soul);
            Assert.That((soul.Zone, soul.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));

            // Vodalian Hexcatcher
            var merfolk = game.Put(0, Real("Vodalian Hexcatcher"));
            var spell = Play(game, 1, WithFlash("Quick"), "G");
            HandOver(game, 0);
            Spend(game, merfolk, "Counter target noncreature", "", On(spell), "Vodalian", "No");
            Assert.That((spell.Zone, merfolk.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void ABroadsideAsABoast()
        {
            var game = new TestGame(2).Main();
            var goblin = game.Put(0, Real("Broadside Bombardiers"));
            game.Put(0, Artifact("Five", 5));
            game.Put(0, Artifact("Four", 4));
            Assert.That(CanUse(game, goblin), Is.False, "It has not attacked.");
            game.Attack((goblin, At(1)));
            Spend(game, goblin, "damage equal to 2", "", At(1), "Five");
            Assert.That((game.Player(1).Life, CanUse(game, goblin)), Is.EqualTo((33, false)), "Only once each turn.");
        }

        [Test]
        public void EnergyAndExperience()
        {
            // Izzet Generatorium
            var game = new TestGame(2).Main();
            var generator = game.Put(0, Real("Izzet Generatorium"));
            game.Cast(0, Instant("You get {E}{E}{E}."), "G");
            Finish(game);
            Assert.That((game.Player(0).GetCounters(CounterType.Energy), CanUse(game, generator)), Is.EqualTo((4, false)));
            var burner = game.Put(0, Creature(1, 1, "Pay {E}{E}: You gain 1 life."));
            game.Use(0, burner, "gain 1");
            Finish(game);
            Assert.That(CanUse(game, generator), Is.False);
            game.Use(0, burner, "gain 1");
            Finish(game);
            var hand = game.Player(0).Hand.Count;
            Spend(game, generator, "Draw a card", "");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));

            // Minthara, Merciless Soul
            game = new TestGame(2).Main();
            var elf = game.Put(0, Real("Minthara, Merciless Soul"));
            var bear = game.Put(0, Bear);
            Kill(game, game.Put(0, Artifact("Ring")));
            for (var i = 0; i < 2; i++)
            {
                game.AdvanceTo(TurnStep.EndStep, 0);
                Finish(game);
                Assert.That((game.Player(0).GetCounters(CounterType.Experience), bear.Power), Is.EqualTo((1, 3)), "Nothing has left in the second turn.");
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
            }
            HandOver(game, 1);
            Play(game, 1, Instant("Destroy target creature."), "GC", On(elf));
            Finish(game, "Yes");
            Assert.That((elf.Zone, game.Player(1).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, 0)), "Ward {1} was paid.");
        }

        [Test]
        public void KumenaTapsMerfolk()
        {
            var game = new TestGame(2).Main();
            var kumena = game.Put(0, Real("Kumena, Tyrant of Orazca"));
            Assert.That(CanUse(game, kumena, "can't be blocked"), Is.False, "Another Merfolk.");
            var others = Enumerable.Range(0, 4).Select(i => game.Put(0, Named("Merfolk" + i, 1, 1, "Merfolk"))).ToArray();
            others[0].SummoningSickness = true;
            game.Use(0, kumena, "can't be blocked");
            Finish(game);
            Assert.That((kumena.HasKeyword(Keyword.CannotBeBlocked), kumena.IsTapped, others.Count(o => o.IsTapped)), Is.EqualTo((true, false, 1)));
            foreach (var one in others) one.IsTapped = false;
            var hand = game.Player(0).Hand.Count;
            game.Use(0, kumena, "Draw a card");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Battlefield.Count(c => c.IsTapped)), Is.EqualTo((1, 3)));
            foreach (var one in game.Player(0).Battlefield) one.IsTapped = false;
            game.Use(0, kumena, "+1/+1 counter");
            Finish(game);
            Assert.That(game.Player(0).Battlefield.All(c => c.IsTapped && Counters(c) == 1), Is.True);
        }

        [Test]
        public void AbilitiesUntilTheEndOfTheTurn()
        {
            // Dragon-Cursed Halls
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            Spend(game, game.Put(0, Real("Dragon-Cursed Halls")), "gains", "C", On(bear));
            game.Fight(bear, At(1));
            game.PassAround();
            Finish(game);
            Assert.That(Tokens(game, 0, "Treasure"), Is.EqualTo(1));

            // Underworld Connections
            var land = game.Put(0, Forest);
            Equip(game, 0, Real("Underworld Connections"), land);
            var hand = game.Player(0).Hand.Count;
            Spend(game, land, "Draw a card", "");
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count - hand, land.IsTapped), Is.EqualTo((39, 1, true)));

            // Case of the Uneaten Feast
            var feast = game.Put(0, Real("Case of the Uneaten Feast"));
            Assert.That(CanUse(game, feast), Is.False);
            Effects(game).ChangeLife(0, 5);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            var (dead, sorcery) = (game.Put(0, Named("Dead", 1, 1), ZoneType.Graveyard), game.Put(0, Spell("sorcery"), ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(Castable(game, 0), Does.Not.Contain("Dead"));
            Spend(game, feast, "Creature cards in your graveyard", "");
            var later = game.Put(0, Named("Later", 1, 1), ZoneType.Graveyard);
            game.GiveMana(0, "GG");
            var offers = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Select(c => c.CardId).ToList();
            Assert.That((offers.Contains(dead.InstanceId), offers.Contains(sorcery.InstanceId), offers.Contains(later.InstanceId), feast.Zone), Is.EqualTo((true, false, false, ZoneType.Graveyard)), "Only those that were there.");
        }

        [Test]
        public void StellaLeeCopiesAfterThreeSpells()
        {
            var game = new TestGame(2).Main();
            var stella = game.Put(0, Real("Stella Lee, Wild Card"));
            CastFree(game, 0);
            Finish(game);
            var exiled = game.PutOnTop(0, Forest);
            CastFree(game, 0);
            Finish(game);
            Assert.That(exiled.Zone, Is.EqualTo(ZoneType.Exile));
            game.Submit(new PlayLand(0, exiled.InstanceId));
            Assert.That(CanUse(game, stella), Is.False);
            var life = game.Player(0).Life;
            var third = Play(game, 0, Instant("You gain 5 life."), "G");
            Spend(game, stella, "Copy", "", On(third));
            Assert.That(game.Player(0).Life, Is.EqualTo(life + 10));
        }

        [Test]
        public void EquipForLess()
        {
            // Astor: any Equipment for {1}, and crew 1.
            var game = new TestGame(2).Main();
            game.Put(0, Real("Astor, Bearer of Blades"));
            var (sword, ship) = (game.Put(0, Real("Batterskull")), game.Put(0, TestCards.WithStats(MockDecks.Card("Ship", "{4}", "Artifact \u2014 Vehicle", "Flying\nCrew 5"), "5", "5")));
            var small = game.Put(0, Named("Small", 1, 1));
            game.GiveMana(0, "C");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == sword.InstanceId).Select(a => new ActivateAbility(0, sword.InstanceId, a.AbilityIndex, new[] { On(small) })).First());
            Finish(game);
            Assert.That((small.Power, small.HasKeyword(Keyword.Lifelink), small.HasKeyword(Keyword.Vigilance)), Is.EqualTo((5, true, true)));
            var index = ship.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("rew 1"));
            Assert.That(index, Is.Not.EqualTo(-1), string.Join(" | ", ship.Effective.Activated.Select(a => a.Text)));

            // Batterskull by itself: equip {5} and {3} to return it.
            game = new TestGame(2).Main();
            sword = game.Put(0, Real("Batterskull"));
            small = game.Put(0, Named("Small", 1, 1));
            Spend(game, sword, "Equip", "CCCCC", On(small));
            Assert.That(small.Power, Is.EqualTo(5));
            Spend(game, sword, "Return", "CCC");
            Assert.That((sword.Zone, small.Power), Is.EqualTo((ZoneType.Hand, 1)));
        }

        [Test]
        public void AGuildArtisanForTheCommander()
        {
            var game = new TestGame(3).Main();
            var commander = game.Put(0, Legend("Boss"), ZoneType.Battlefield, isCommander: true);
            var bear = game.Put(0, Bear);
            game.Put(0, Real("Guild Artisan"));
            Effects(game).ChangeLife(1, -1);
            game.Attack((commander, At(1)), (bear, At(2)));
            Finish(game);
            Assert.That(Tokens(game, 0, "Treasure"), Is.EqualTo(0), "Another opponent has more life.");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Effects(game).ChangeLife(0, 20);
            game.Attack((commander, At(2)));
            Finish(game);
            Assert.That(Tokens(game, 0, "Treasure"), Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Parts of abilities that never did anything: places 1 to 2,600

        /// <summary>A spell with these modes, counted from 0.</summary>
        private static CardInstance PlayModes(TestGame game, int player, CardDefinition definition, string mana, int[] modes, params GameTarget[] targets)
        {
            var card = game.Put(player, definition, ZoneType.Hand);
            game.GiveMana(player, mana);
            HandOver(game, player);
            game.Submit(new CastSpell(player, card.InstanceId, 0, targets, modes));
            return card;
        }

        /// <summary>What happens to a spell of an opponent who has this mana left to pay with: "illegal" if it cannot even be the target.</summary>
        private static string Answered(CardDefinition counter, string mana, CardDefinition spell, string left = "", int[] modes = null, System.Action<TestGame> prepare = null)
        {
            var game = new TestGame(2).Main();
            prepare?.Invoke(game);
            var cast = Play(game, 0, spell, "WUBRGWUBRG");
            game.Player(0).ManaPool.Clear();
            game.GiveMana(0, left);
            var card = game.Put(1, counter, ZoneType.Hand);
            game.GiveMana(1, mana);
            HandOver(game, 1);
            var action = new CastSpell(1, card.InstanceId, 0, new[] { On(cast) }, modes);
            if (LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().All(c => c.CardId != card.InstanceId) || !game.Engine.SubmitAction(action).IsAccepted) return "illegal";
            Finish(game, "Pay", "Yes");
            return cast.Zone == ZoneType.Graveyard && game.Player(0).Life <= 40 ? "countered" : "resolved";
        }

        private static CardDefinition Sized(string cost, string type = "Artifact") => TestCards.WithStats(MockDecks.Card("Thing", cost, type, ""), type.Contains("Creature") ? "2" : null, type.Contains("Creature") ? "2" : null);

        [Test]
        public void CounterspellsWithConditions()
        {
            var bird = Sized("{U}", "Creature \u2014 Bird");
            var results = new[]
            {
                "red blast, blue: " + Answered(Real("Red Elemental Blast"), "R", bird, "", new[] { 0 }),
                "red blast, green: " + Answered(Real("Red Elemental Blast"), "R", Bear, "", new[] { 0 }),
                "pyroblast, blue: " + Answered(Real("Pyroblast"), "R", bird, "", new[] { 0 }),
                "pyroblast, green: " + Answered(Real("Pyroblast"), "R", Bear, "", new[] { 0 }),
                "null blast, two colors: " + Answered(Real("Null Elemental Blast"), "C", Sized("{U}{R}"), "", new[] { 0 }),
                "null blast, one color: " + Answered(Real("Null Elemental Blast"), "C", bird, "", new[] { 0 }),
                "pierce, 1 left: " + Answered(Real("Spell Pierce"), "U", Sized("{2}"), "C"),
                "pierce, 2 left: " + Answered(Real("Spell Pierce"), "U", Sized("{2}"), "CC"),
                "pierce, creature: " + Answered(Real("Spell Pierce"), "U", bird),
                "leak, 2 left: " + Answered(Real("Mana Leak"), "UC", bird, "CC"),
                "leak, 3 left: " + Answered(Real("Mana Leak"), "UC", bird, "CCC"),
                "tithe, 0 left: " + Answered(Real("Mana Tithe"), "W", bird),
                "tithe, 1 left: " + Answered(Real("Mana Tithe"), "W", bird, "C"),
                "denial, 1 left: " + Answered(Real("Stubborn Denial"), "U", Sized("{2}"), "C"),
                "denial, 1 left, power 4: " + Answered(Real("Stubborn Denial"), "U", Sized("{2}"), "C", null, g => g.Put(1, Named("Giant", 4, 4))),
                "denial, 0 left: " + Answered(Real("Stubborn Denial"), "U", Sized("{2}")),
                "steps: " + Answered(Real("Three Steps Ahead"), "UUC", bird, "CCCC", new[] { 0 }),
                "charm: " + Answered(Real("Archmage's Charm"), "UUU", bird, "CCCC", new[] { 0 }),
                "command: " + Answered(Real("Cryptic Command"), "UUUC", bird, "CCCC", new[] { 0, 3 }),
                "epiphany: " + Answered(Real("Sublime Epiphany"), "UUCCCC", bird, "CCCC", new[] { 0 }),
                "loch, 1 dead for 2: " + Answered(Real("Drown in the Loch"), "UB", Sized("{2}"), "", new[] { 0 }, g => g.Put(0, Forest, ZoneType.Graveyard)),
                "loch, 1 dead for 1: " + Answered(Real("Drown in the Loch"), "UB", bird, "", new[] { 0 }, g => g.Put(0, Forest, ZoneType.Graveyard)),
            };
            Assert.That(string.Join("\n", results), Is.EqualTo(string.Join("\n",
                "red blast, blue: countered", "red blast, green: illegal", "pyroblast, blue: countered", "pyroblast, green: resolved", "null blast, two colors: countered", "null blast, one color: illegal",
                "pierce, 1 left: countered", "pierce, 2 left: resolved", "pierce, creature: illegal", "leak, 2 left: countered", "leak, 3 left: resolved", "tithe, 0 left: countered", "tithe, 1 left: resolved",
                "denial, 1 left: resolved", "denial, 1 left, power 4: countered", "denial, 0 left: countered", "steps: countered", "charm: countered", "command: countered", "epiphany: countered",
                "loch, 1 dead for 2: illegal", "loch, 1 dead for 1: countered")));
        }

        [Test]
        public void AConfluenceAsksForEachOfItsModes([Values(5, 6)] int left)
        {
            var game = new TestGame(2).Main();
            var spell = Play(game, 0, Bear, "GC");
            game.GiveMana(0, new string('C', left));
            var hand = game.Player(1).Hand.Count;
            PlayModes(game, 1, Real("Mystic Confluence"), "UUCCC", new[] { 0, 0, 2 }, On(spell), On(spell));
            Finish(game, "Pay", "Yes");
            Assert.That((spell.Zone, game.Player(1).Hand.Count - hand), Is.EqualTo((left == 5 ? ZoneType.Graveyard : ZoneType.Battlefield, 1)));
        }

        [Test]
        public void SublimeEpiphanyDoesFiveThings()
        {
            var game = new TestGame(2).Main();
            var ring = game.Put(0, Artifact("Ring"));
            var seer = game.Put(0, Creature(1, 1, "{G}: You gain 5 life."));
            var bear = game.Put(1, Bear);
            game.GiveMana(0, "G");
            game.Use(0, seer, "gain 5");
            var ability = game.State.Stack.Last().Id;
            var spell = Play(game, 0, Spell("instant"), "G");
            var hand = game.Player(1).Hand.Count;
            PlayModes(game, 1, Real("Sublime Epiphany"), "UUCCCC", new[] { 0, 1, 2, 3, 4 }, On(spell), GameTarget.Ability(ability), On(ring), On(bear), At(1));
            Finish(game);
            Assert.That((game.Player(0).Life, spell.Zone, ring.Zone, game.Named(1, "Bear").Count, game.Player(1).Hand.Count - hand), Is.EqualTo((40, ZoneType.Graveyard, ZoneType.Hand, 2, 1)));
        }

        [Test]
        public void SpellsGetAnotherTarget()
        {
            // Untimely Malfunction
            var game = new TestGame(2).Main();
            var (own, foe) = (game.Put(1, Bear), game.Put(0, Named("Giant", 5, 5)));
            var spell = Play(game, 0, Instant("Destroy target creature."), "G", On(own));
            PlayModes(game, 1, Real("Untimely Malfunction"), "RC", new[] { 1 }, On(spell));
            Finish(game, "Giant");
            Assert.That((own.Zone, foe.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));

            // Hydroelectric Specimen
            game = new TestGame(2).Main();
            own = game.Put(1, Bear);
            spell = Play(game, 0, Instant("Return target creature to its owner's hand."), "G", On(own));
            var weird = Play(game, 1, Two("Hydroelectric Specimen"), "UCC");
            Finish(game, "Yes");
            Assert.That((own.Zone, weird.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand)));
        }

        [Test]
        public void InvertPolarityHasTwoOutcomes()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            for (var i = 0; i < 6; i++)
            {
                var game = new TestGame(2).Main();
                for (var j = 0; j < i; j++)
                {
                    game.Cast(0, Instant("Flip a coin. If you win the flip, you gain 1 life."), "G");
                    Finish(game);
                }
                var (own, foe) = (game.Put(1, Bear), game.Put(0, Named("Giant", 5, 5)));
                var spell = Play(game, 0, Instant("Destroy target creature."), "G", On(own));
                Play(game, 1, Real("Invert Polarity"), "UUR", On(spell));
                Finish(game, "Giant");
                seen.Add(own.Zone + " " + foe.Zone + " " + spell.Zone);
            }
            Assert.That(string.Join(", ", seen.OrderBy(s => s)), Is.EqualTo("Battlefield Battlefield Graveyard, Battlefield Graveyard Graveyard"));
        }

        [Test]
        public void EntsPlantMoreWithPower([Values] bool isStrong)
        {
            var game = new TestGame(2).Main();
            var land = game.Put(0, Real("Command Tower"));
            if (isStrong) game.Put(0, Named("Giant", 4, 4));
            Play(game, 0, Real("Entish Restoration"), "GCC");
            Finish(game, "Forest", "Island");
            Assert.That((land.Zone, game.Player(0).Battlefield.Count(c => c.Effective.HasType("Basic") && c.IsTapped)), Is.EqualTo((ZoneType.Graveyard, isStrong ? 3 : 2)));
        }

        [Test]
        public void LandsForOthersAndForTheSwarm()
        {
            // Burgeoning
            var game = new TestGame(2).Main();
            game.Put(0, Real("Burgeoning"));
            var own = game.Put(0, Real("Command Tower"), ZoneType.Hand);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Submit(new PlayLand(1, game.Put(1, Forest, ZoneType.Hand).InstanceId));
            Finish(game, "Yes", "Command Tower");
            Assert.That(own.Zone, Is.EqualTo(ZoneType.Battlefield));

            // Scute Swarm
            game = new TestGame(2).Main();
            game.Put(0, Real("Scute Swarm"));
            for (var i = 0; i < 6; i++)
            {
                Effects(game).MoveCards(new[] { game.Put(0, Forest, ZoneType.Hand).InstanceId }, ZoneType.Battlefield);
                Finish(game);
            }
            Assert.That((Tokens(game, 0, "Insect"), Tokens(game, 0, "Scute Swarm")), Is.EqualTo((5, 1)));

            // Retreat to Coralhelm
            game = new TestGame(2).Main();
            game.Put(0, Real("Retreat to Coralhelm"));
            var bear = game.Put(0, Bear);
            bear.IsTapped = true;
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            Finish(game, "ap target creature", "Bear", "Untap");
            Assert.That(bear.IsTapped, Is.False);
        }

        [Test]
        public void DrawingForDamageAndForX()
        {
            // Hunter's Insight
            var game = new TestGame(2).Main();
            var giant = game.Put(0, Named("Giant", 5, 5));
            Play(game, 0, Real("Hunter's Insight"), "GCC", On(giant));
            Finish(game);
            var hand = game.Player(0).Hand.Count;
            game.Fight(giant, At(1));
            game.PassAround();
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(5));

            // Finale of Revelation
            game = new TestGame(2).Main();
            for (var i = 0; i < 6; i++) game.Put(0, Forest).IsTapped = true;
            var dead = game.Put(0, Named("Dead", 1, 1), ZoneType.Graveyard);
            EmptyHand(game, 0);
            var finale = Play(game, 0, game.Put(0, Real("Finale of Revelation"), ZoneType.Hand), "UUCC", null, 2);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, dead.Zone, finale.Zone, game.Named(0, "Forest").Count(l => l.IsTapped)), Is.EqualTo((2, ZoneType.Graveyard, ZoneType.Exile, 6)));
            EmptyHand(game, 0);
            finale = Play(game, 0, game.Put(0, Real("Finale of Revelation"), ZoneType.Hand), "UUCCCCCCCCCC", null, 10);
            Finish(game, "Forest");
            Assert.That((game.Player(0).Hand.Count, dead.Zone, finale.Zone, game.Named(0, "Forest").Count(l => l.IsTapped)), Is.EqualTo((10, dead.Zone == ZoneType.Hand ? ZoneType.Hand : ZoneType.Library, ZoneType.Exile, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(10));
        }

        [Test]
        public void TheTopCardGoesToTheRightPlace()
        {
            foreach (var isLand in new[] { true, false })
            {
                // Coiling Oracle
                var game = new TestGame(2).Main();
                var top = game.PutOnTop(0, isLand ? Forest : Artifact("Ring"));
                Play(game, 0, Real("Coiling Oracle"), "GU");
                Finish(game);
                Assert.That((top.Zone, top.IsTapped), Is.EqualTo((isLand ? ZoneType.Battlefield : ZoneType.Hand, false)));

                // Risen Reef
                foreach (var answer in new[] { "onto the battlefield", "into your hand" })
                {
                    game = new TestGame(2).Main();
                    game.Put(0, Real("Risen Reef"));
                    top = game.PutOnTop(0, isLand ? Forest : Artifact("Ring"));
                    Play(game, 0, Named("Elemental", 1, 1, "Elemental"), "G");
                    Finish(game, answer);
                    Assert.That((top.Zone, top.IsTapped), Is.EqualTo(isLand && answer == "onto the battlefield" ? (ZoneType.Battlefield, true) : (ZoneType.Hand, false)), answer);
                }

                // Explorer's Scope
                game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                Equip(game, 0, Real("Explorer's Scope"), bear);
                top = game.PutOnTop(0, isLand ? Forest : Artifact("Ring"));
                game.Attack((bear, At(1)));
                Finish(game, "onto the battlefield");
                Assert.That((top.Zone, top.IsTapped), Is.EqualTo(isLand ? (ZoneType.Battlefield, true) : (ZoneType.Library, false)));
            }
        }

        [Test]
        public void EarthbentLandsComeBack()
        {
            var game = new TestGame(2).Main();
            var city = game.Put(0, Real("Ba Sing Se"));
            var land = game.Put(0, Forest);
            Spend(game, city, "Earthbend", "GCC", On(land));
            Assert.That((land.IsCreature, land.Power, land.HasKeyword(Keyword.Haste)), Is.EqualTo((true, 2, true)));
            Kill(game, land);
            Assert.That((land.Zone, land.IsTapped, land.IsCreature, Counters(land)), Is.EqualTo((ZoneType.Battlefield, true, false, 0)));

            // Earthbender Ascension
            game = new TestGame(2).Main();
            var (bear, first) = (game.Put(0, Bear), game.Put(0, Forest));
            var ascension = Play(game, 0, Real("Earthbender Ascension"), "GCC");
            Finish(game, "Forest", "Bear");
            Assert.That((Counters(first), ascension.GetCounters("quest"), Counters(bear)), Is.EqualTo((2, 1, 0)), "The land that was found counts.");
            for (var i = 2; i <= 4; i++)
            {
                Effects(game).MoveCards(new[] { game.Put(0, Forest, ZoneType.Hand).InstanceId }, ZoneType.Battlefield);
                Finish(game, "Bear");
                Assert.That((ascension.GetCounters("quest"), Counters(bear), bear.HasKeyword(Keyword.Trample)), Is.EqualTo((i, i == 4 ? 1 : 0, i == 4)));
            }
        }

        [Test]
        public void ADollBecomesSpiders()
        {
            var game = new TestGame(2).Main();
            var doll = game.Put(0, Real("Twitching Doll"));
            for (var i = 0; i < 2; i++)
            {
                doll.IsTapped = false;
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == doll.InstanceId));
            }
            Assert.That((doll.GetCounters("nest"), game.Player(0).ManaPool.Total), Is.EqualTo((2, 2)));
            Effects(game).AddCounters(doll.InstanceId, CounterType.PlusOnePlusOne, 1);
            doll.IsTapped = false;
            Spend(game, doll, "Spider", "");
            Assert.That(Tokens(game, 0, "Spider"), Is.EqualTo(3), "Each counter, not only the nest counters.");
        }

        [Test]
        public void GodsAndEnginesLeaveSomething()
        {
            var game = new TestGame(2).Main();
            var god = game.Put(0, Real("The Locust God"));
            Kill(game, god);
            Assert.That(god.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(god.Zone, Is.EqualTo(ZoneType.Hand));
            Kill(game, game.Put(0, Real("Wurmcoil Engine")));
            var wurms = game.Player(0).Battlefield.Where(c => c.IsToken && c.Name.Contains("Wurm")).ToList();
            Assert.That((wurms.Count, wurms.Count(w => w.HasKeyword(Keyword.Lifelink)), wurms.Count(w => w.HasKeyword(Keyword.Deathtouch)), wurms.All(w => w.Power == 3)), Is.EqualTo((2, 1, 1, true)));
        }

        [Test]
        public void DiscardsAndSacrificesWithTwoOutcomes()
        {
            // Thirst for Knowledge
            foreach (var hasArtifact in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var ring = game.Put(0, hasArtifact ? Artifact("Ring") : Bear, ZoneType.Hand);
                Play(game, 0, Real("Thirst for Knowledge"), "UCC");
                Finish(game, "Discard an artifact", "Yes", "Ring");
                Assert.That((game.Player(0).Hand.Count, hasArtifact && ring.Zone != ZoneType.Graveyard), Is.EqualTo((hasArtifact ? 3 : 2, false)));
            }

            // Nasty End
            foreach (var isLegend in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                game.Put(0, isLegend ? Legend("Hero") : Bear);
                var hand = game.Player(0).Hand.Count;
                Play(game, 0, Real("Nasty End"), "BC");
                Finish(game);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(isLegend ? 3 : 2));
            }

            // Demonic Counsel
            foreach (var types in new[] { 3, 4 })
            {
                var game = new TestGame(2).Main();
                var dead = new[] { Forest, Bear, Artifact("Ring"), Spell("enchantment") };
                foreach (var card in dead.Take(types)) game.Put(0, card, ZoneType.Graveyard);
                var (demon, wanted) = (game.PutOnTop(0, Named("Fiend", 6, 6, "Demon")), game.PutOnTop(0, Artifact("Wanted")));
                Play(game, 0, Real("Demonic Counsel"), "BC");
                Finish(game, "Wanted", "Fiend");
                Assert.That((wanted.Zone, demon.Zone), Is.EqualTo(types == 4 ? (ZoneType.Hand, ZoneType.Library) : (ZoneType.Library, ZoneType.Hand)));
            }
        }

        [Test]
        public void ASabertoothReturnsAFriend()
        {
            var game = new TestGame(2).Main();
            var (cat, bear) = (game.Put(0, Real("Temur Sabertooth")), game.Put(0, Bear));
            Spend(game, cat, "You may return", "GC", null, "Yes", "Bear");
            Assert.That((bear.Zone, cat.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Hand, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Spend(game, cat, "You may return", "GC");
            Assert.That(cat.HasKeyword(Keyword.Indestructible), Is.False, "There is nobody to return.");
        }

        [Test]
        public void ACurrencyConverterChangesBothKinds()
        {
            var game = new TestGame(2).Main();
            var converter = game.Put(0, Real("Currency Converter"));
            EmptyHand(game, 0);
            var (land, bear) = (game.Put(0, Forest, ZoneType.Hand), game.Put(0, Bear, ZoneType.Hand));
            foreach (var card in new[] { land, bear })
            {
                game.Cast(0, Sorcery("Discard a card."), "G");
                Finish(game, card.Name, "Yes");
                Assert.That(card.Zone, Is.EqualTo(ZoneType.Exile), card.Name);
                converter.IsTapped = false;
                Spend(game, converter, "Put a card exiled", "");
                Assert.That((card.Zone, Tokens(game, 0, "Treasure"), Tokens(game, 0, "Rogue")), Is.EqualTo((ZoneType.Graveyard, 1, card == bear ? 1 : 0)));
            }
        }

        [Test]
        public void ASmithyBecomesBarracks()
        {
            var game = new TestGame(2).Main();
            var smithy = Play(game, 0, Two("Thousand Moons Smithy"), "WWCC");
            Finish(game);
            var gnome = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That(gnome.Power, Is.EqualTo(2));
            for (var i = 0; i < 3; i++) game.Put(0, Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game, "Yes");
            Assert.That((smithy.Name, game.Player(0).Battlefield.Count(c => c.IsTapped)), Is.EqualTo(("Barracks of the Thousand", 5)));
            smithy.IsTapped = false;
            Play(game, 0, Named("Other", 1, 1), "G");
            Finish(game);
            Assert.That(Tokens(game, 0), Is.EqualTo(1), "Other mana.");
            game.Submit(new TapForMana(0, smithy.InstanceId));
            Play(game, 0, Artifact("Ring"), "");
            Finish(game);
            Assert.That((Tokens(game, 0), gnome.Power), Is.EqualTo((2, 8)), "Two Gnomes, three Bears, the other creature, the Ring and the Barracks, which are an artifact.");
        }

        [Test]
        public void ProsperGetsTreasuresForCardsFromExile()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Prosper, Tome-Bound"));
            var land = game.PutOnTop(0, Forest);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Submit(new PlayLand(0, land.InstanceId));
            Finish(game);
            Assert.That((land.Zone, Tokens(game, 0, "Treasure")), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void ATandemOfScouts()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var scout = Play(game, 0, Real("Tandem Lookout"), "UCC");
            Finish(game, "Bear", "Yes");
            var hand = game.Player(0).Hand.Count;
            scout.SummoningSickness = false;
            game.Attack((bear, At(1)), (scout, At(1)));
            game.PassAround();
            game.PassAround();
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void AnImpostorNeedsACrew()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Creature(5, 5, "Flying", "Dragon"));
            var mech = Play(game, 0, Real("Imposter Mech"), "UC");
            Finish(game, "Yes");
            var three = game.Put(0, Named("Three", 3, 3));
            Assert.That((mech.IsCreature, mech.Effective.HasType("Vehicle"), mech.Effective.HasType("Artifact"), mech.HasKeyword(Keyword.Flying)), Is.EqualTo((false, true, true, true)));
            game.Use(0, mech, "Crew 3");
            Finish(game, "Three");
            Assert.That((mech.IsCreature, mech.Power, three.IsTapped), Is.EqualTo((true, 5, true)));
        }

        [Test]
        public void ASwordCopiesTheNextSpell()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            Equip(game, 0, Real("Sword of Wealth and Power"), bear);
            game.Fight(bear, At(1));
            game.PassAround();
            Finish(game);
            Assert.That((game.Player(1).Life, Tokens(game, 0, "Treasure")), Is.EqualTo((36, 1)));
            foreach (var life in new[] { 50, 55 })
            {
                game.Cast(0, Spell("instant"), "G");
                Finish(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(life));
            }
        }

        // ---------------------------------------------------------------- Parts of abilities: places 2,600 to 5,500

        [Test]
        public void MoreCounterspellsWithConditions()
        {
            var bird = Sized("{U}", "Creature \u2014 Bird");
            void Faerie(TestGame g) => g.Put(1, Named("Faerie", 1, 1, "Faerie"));
            var results = new[]
            {
                "ruins, 0 left: " + Answered(Two("Jwari Disruption"), "UC", bird),
                "ruins, 1 left: " + Answered(Two("Jwari Disruption"), "UC", bird, "C"),
                "daze, 0 left: " + Answered(Real("Daze"), "UC", bird),
                "daze, 1 left: " + Answered(Real("Daze"), "UC", bird, "C"),
                "miscast, 2 left: " + Answered(Real("Miscast"), "U", Spell("sorcery"), "CC"),
                "miscast, 3 left: " + Answered(Real("Miscast"), "U", Spell("sorcery"), "CCC"),
                "miscast, creature: " + Answered(Real("Miscast"), "U", bird),
                "decisive, 2 left: " + Answered(Real("Decisive Denial"), "GU", Sized("{2}"), "CC", new[] { 1 }),
                "decisive, 3 left: " + Answered(Real("Decisive Denial"), "GU", Sized("{2}"), "CCC", new[] { 1 }),
                "decisive, creature: " + Answered(Real("Decisive Denial"), "GU", bird, "", new[] { 1 }),
                "quench, 1 left: " + Answered(Real("It'll Quench Ya!"), "UC", bird, "C"),
                "quench, 2 left: " + Answered(Real("It'll Quench Ya!"), "UC", bird, "CC"),
                "acrobatics: " + Answered(Real("Amazing Acrobatics"), "UUC", bird, "CCCC", new[] { 0 }),
                "stutter, 2 left: " + Answered(Real("Spell Stutter"), "UC", bird, "CC"),
                "stutter, 2 left, a Faerie: " + Answered(Real("Spell Stutter"), "UC", bird, "CC", null, Faerie),
                "stutter, 3 left, a Faerie: " + Answered(Real("Spell Stutter"), "UC", bird, "CCC", null, Faerie),
                "dazzling, 2 left: " + Answered(Real("Dazzling Denial"), "UC", Sized("{2}"), "CC"),
                "dazzling, 3 left, a Bird: " + Answered(Real("Dazzling Denial"), "UC", Sized("{2}"), "CCC", null, g => g.Put(1, bird)),
                "dazzling, 4 left, a Bird: " + Answered(Real("Dazzling Denial"), "UC", Sized("{2}"), "CCCC", null, g => g.Put(1, bird)),
                "lofty, 1 left: " + Answered(Real("Lofty Denial"), "UC", Sized("{2}"), "C"),
                "lofty, 3 left, flying: " + Answered(Real("Lofty Denial"), "UC", Sized("{2}"), "CCC", null, g => g.Put(1, Creature(1, 1, "Flying"))),
                "bant, instant: " + Answered(Real("Bant Charm"), "GWU", Spell("instant"), "", new[] { 2 }),
                "bant, sorcery: " + Answered(Real("Bant Charm"), "GWU", Spell("sorcery"), "", new[] { 2 }),
                "perplex, a hand: " + Answered(Real("Perplex"), "UBC", bird),
            };
            Assert.That(string.Join("\n", results), Is.EqualTo(string.Join("\n",
                "ruins, 0 left: countered", "ruins, 1 left: resolved", "daze, 0 left: countered", "daze, 1 left: resolved", "miscast, 2 left: countered", "miscast, 3 left: resolved", "miscast, creature: illegal",
                "decisive, 2 left: countered", "decisive, 3 left: resolved", "decisive, creature: illegal", "quench, 1 left: countered", "quench, 2 left: resolved", "acrobatics: countered",
                "stutter, 2 left: resolved", "stutter, 2 left, a Faerie: countered", "stutter, 3 left, a Faerie: resolved", "dazzling, 2 left: resolved", "dazzling, 3 left, a Bird: countered", "dazzling, 4 left, a Bird: resolved",
                "lofty, 1 left: resolved", "lofty, 3 left, flying: countered", "bant, instant: countered", "bant, sorcery: illegal", "perplex, a hand: resolved")));
        }

        [Test]
        public void PerplexTakesTheWholeHand([Values] bool pays)
        {
            var game = new TestGame(2).Main();
            var spell = Play(game, 0, Bear, "GC");
            FillHand(game, 0, 3);
            Play(game, 1, Real("Perplex"), "UBC", On(spell));
            Finish(game, pays ? "Yes" : "No", pays ? "Discard" : "Don't");
            Assert.That((spell.Zone, game.Player(0).Hand.Count), Is.EqualTo(pays ? (ZoneType.Battlefield, 0) : (ZoneType.Graveyard, 3)));
        }

        [Test]
        public void EquipmentForAttackers()
        {
            // Andúril, Narsil Reforged
            foreach (var isBlessed in new[] { false, true })
            {
                var game = new TestGame(2).Main();
                var (bear, other) = (game.Put(0, Bear), game.Put(0, Named("Other", 1, 1)));
                Equip(game, 0, Real("Andúril, Narsil Reforged"), bear);
                if (isBlessed) for (var i = 0; i < 8; i++) game.Put(0, Forest);
                game.Attack((bear, At(1)));
                Finish(game);
                Assert.That((Counters(bear), Counters(other)), Is.EqualTo(isBlessed ? (2, 2) : (1, 1)));
            }

            // Andúril, Flame of the West
            foreach (var isLegend in new[] { false, true })
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, isLegend ? Legend("Hero") : Bear);
                Equip(game, 0, Real("Andúril, Flame of the West"), bear);
                game.Attack((bear, At(1)));
                Finish(game);
                var spirits = game.Named(0, "Spirit");
                Assert.That((spirits.Count, spirits.All(s => s.IsTapped), spirits.Count(s => IsAttacking(game, s))), Is.EqualTo((2, true, isLegend ? 2 : 0)));
            }

            // Pip-Boy 3000
            foreach (var mode in new[] { "+1/+1 counter", "Untap up to two" })
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                Equip(game, 0, Real("Pip-Boy 3000"), bear);
                for (var i = 0; i < 3; i++) game.Put(0, Forest).IsTapped = true;
                game.Attack((bear, At(1)));
                Finish(game, mode, "Forest");
                Assert.That((Counters(bear), game.Named(0, "Forest").Count(l => l.IsTapped)), Is.EqualTo(mode[0] == '+' ? (1, 3) : (0, 1)));
            }
        }

        [Test]
        public void LandsWithACondition()
        {
            // Ugin's Labyrinth
            var game = new TestGame(2).Main();
            var (big, land) = (game.Put(0, Artifact("Colossus", 7), ZoneType.Hand), game.Put(0, Real("Ugin's Labyrinth"), ZoneType.Hand));
            game.Submit(new PlayLand(0, land.InstanceId));
            Finish(game, "Yes", "Colossus");
            Assert.That(big.Zone, Is.EqualTo(ZoneType.Exile));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == land.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            land.IsTapped = false;
            Spend(game, land, "Return the exiled card", "");
            land.IsTapped = false;
            game.Player(0).ManaPool.Clear();
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == land.InstanceId));
            Assert.That((big.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 1)));

            // Gateway Plaza and Command Bridge
            foreach (var (gate, pays) in new[] { (Real("Gateway Plaza"), true), (Real("Gateway Plaza"), false), (Real("Command Bridge"), true), (Real("Command Bridge"), false) })
            {
                game = new TestGame(2).Main();
                var ring = game.Put(0, Artifact("Ring"));
                land = game.Put(0, gate, ZoneType.Hand);
                if (land.Name == "Gateway Plaza" && pays) game.GiveMana(0, "C");
                game.Submit(new PlayLand(0, land.InstanceId));
                Finish(game, pays ? "Yes" : "No", pays ? "Pay" : "Don't", pays ? "Tap" : "Sacrifice", "Ring");
                Assert.That((land.Zone, ring.IsTapped), Is.EqualTo((pays ? ZoneType.Battlefield : ZoneType.Graveyard, pays && land.Name == "Command Bridge")), land.Name);
            }

            // Grove of the Burnwillows
            game = new TestGame(3).Main();
            var grove = game.Put(0, Real("Grove of the Burnwillows"));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Last(t => t.CardId == grove.InstanceId));
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("40,41,41"));

            // Eumidian Hatchery
            var hatchery = game.Put(0, Real("Eumidian Hatchery"));
            for (var i = 0; i < 2; i++)
            {
                hatchery.IsTapped = false;
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == hatchery.InstanceId));
            }
            Kill(game, hatchery);
            Assert.That((game.Player(0).Life, Tokens(game, 0, "Insect")), Is.EqualTo((38, 2)));
        }

        [Test]
        public void CountersOnTheSecondResolution()
        {
            // Scythecat Cub
            var game = new TestGame(2).Main();
            var cub = game.Put(0, Real("Scythecat Cub"));
            foreach (var count in new[] { 1, 2, 3 })
            {
                Effects(game).MoveCards(new[] { game.Put(0, Forest, ZoneType.Hand).InstanceId }, ZoneType.Battlefield);
                Finish(game);
                Assert.That(Counters(cub), Is.EqualTo(count), "One, doubled, and then one more.");
            }

            // Cosmogrand Zenith
            game = new TestGame(2).Main();
            var zenith = game.Put(0, Real("Cosmogrand Zenith"));
            var bear = game.Put(0, Bear);
            for (var i = 0; i < 3; i++)
            {
                CastFree(game, 0);
                Finish(game, "+1/+1 counter");
                Assert.That((Counters(zenith), Counters(bear)), Is.EqualTo(i == 0 ? (0, 0) : (1, 1)));
            }
        }

        [Test]
        public void EarthbendingOfManyFriends()
        {
            // Every one of these lands comes back when it dies.
            CardInstance land = null;
            var counts = new System.Collections.Generic.List<string>();
            void Check(string name, TestGame game)
            {
                counts.Add(name + " " + Counters(land));
                Kill(game, land);
                Assert.That((land.Zone, land.IsTapped, land.IsCreature), Is.EqualTo((ZoneType.Battlefield, true, false)), name);
            }

            var g = new TestGame(2).Main();
            var toph = g.Put(0, Real("Toph, Earthbending Master"));
            for (var i = 0; i < 3; i++)
            {
                land = g.Put(0, Forest, ZoneType.Hand);
                Effects(g).MoveCards(new[] { land.InstanceId }, ZoneType.Battlefield);
                Finish(g);
            }
            g.Attack((toph, At(1)));
            Finish(g);
            land = g.Named(0, "Forest").Single(l => l.IsCreature);
            Check("Toph", g);

            g = new TestGame(2).Main();
            g.Put(0, Real("Toph, the First Metalbender"));
            land = g.Put(0, Forest);
            g.AdvanceTo(TurnStep.EndStep);
            Finish(g, "Forest");
            Check("Metalbender", g);

            g = new TestGame(2).Main();
            g.Put(0, Real("Haru, Hidden Talent"));
            land = g.Put(0, Forest);
            Play(g, 0, Named("Friend", 1, 1, "Ally"), "G");
            Finish(g);
            Check("Haru", g);

            g = new TestGame(2).Main();
            g.Put(0, Real("Avatar Kyoshi, Earthbender"));
            land = g.Put(0, Forest);
            land.IsTapped = true;
            g.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(g);
            Assert.That(land.IsTapped, Is.False);
            Check("Kyoshi", g);

            g = new TestGame(2).Main();
            var work = g.Put(0, Real("Bitter Work"));
            land = g.Put(0, Forest);
            Spend(g, work, "Earthbend 4", "CCCC", On(land));
            Check("Work", g);

            g = new TestGame(2).Main();
            Turned(g, 0, Two("Aang, at the Crossroads"));
            land = g.Put(0, Forest);
            g.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(g);
            Assert.That(land.HasKeyword(Keyword.Vigilance), Is.True);
            Check("Aang", g);

            g = new TestGame(2).Main();
            var boulder = g.Put(0, Real("The Boulder, Ready to Rumble"));
            g.Put(0, Named("Giant", 4, 4));
            g.Put(0, Bear);
            land = g.Put(0, Forest);
            g.Attack((boulder, At(1)));
            Finish(g);
            Check("Boulder", g);
            Assert.That(string.Join(", ", counts), Is.EqualTo("Toph 3, Metalbender 2, Haru 1, Kyoshi 8, Work 4, Aang 2, Boulder 2"));
        }

        [Test]
        public void ShellsAndFarmers()
        {
            // Fecund Greenshell
            foreach (var isLand in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Fecund Greenshell"));
                var top = game.PutOnTop(0, isLand ? Forest : Artifact("Ring"));
                Play(game, 0, Named("Square", 2, 2), "G");
                Finish(game, "Yes");
                Assert.That(top.Zone, Is.EqualTo(ZoneType.Library));
                Play(game, 0, Named("Wall", 1, 2), "G");
                Finish(game, "Yes");
                Assert.That((top.Zone, top.IsTapped), Is.EqualTo(isLand ? (ZoneType.Battlefield, true) : (ZoneType.Hand, false)));
            }

            // Farmer Cotton
            {
                var game = new TestGame(2).Main();
                Play(game, 0, game.Put(0, Real("Farmer Cotton"), ZoneType.Hand), "GWCCC", null, 3);
                Finish(game);
                Assert.That((Tokens(game, 0, "Halfling"), Tokens(game, 0, "Food")), Is.EqualTo((3, 3)));
            }
        }

        [Test]
        public void EchoIsPaidOrNot([Values] bool pays)
        {
            var game = new TestGame(2).Main();
            var marshal = Play(game, 0, Real("Mogg War Marshal"), "RC");
            Finish(game);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            if (pays) for (var i = 0; i < 2; i++) game.Put(0, MockDecks.BasicLand('R'));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, pays ? "Yes" : "No", pays ? "Pay" : "Sacrifice");
            Assert.That((marshal.Zone, Tokens(game, 0, "Goblin")), Is.EqualTo(pays ? (ZoneType.Battlefield, 1) : (ZoneType.Graveyard, 2)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That(marshal.Zone, Is.EqualTo(pays ? ZoneType.Battlefield : ZoneType.Graveyard), "Only once.");
        }

        [Test]
        public void DiceAndCoins()
        {
            string Outcomes(int games, System.Func<TestGame, string> play)
            {
                var seen = new System.Collections.Generic.SortedSet<string>(System.StringComparer.Ordinal);
                for (var i = 0; i < games; i++)
                {
                    var game = new TestGame(2).Main();
                    for (var j = 0; j < i; j++) game.State.Random.Next(20);
                    seen.Add(play(game));
                }
                return string.Join(", ", seen);
            }

            Assert.That(Outcomes(12, game =>
            {
                Spend(game, game.Put(0, Real("The Gold Saucer")), "Flip a coin", "CC");
                return "" + Tokens(game, 0, "Treasure");
            }), Is.EqualTo("0, 1"));
            Assert.That(Outcomes(80, game =>
            {
                game.Attack((game.Put(0, Real("Hoarding Ogre")), At(1)));
                Finish(game);
                return "" + Tokens(game, 0, "Treasure");
            }), Is.EqualTo("1, 2, 3"));
            Assert.That(Outcomes(12, game =>
            {
                var pouch = game.Put(0, Real("Component Pouch"));
                Spend(game, pouch, "Roll a d20", "");
                return "" + pouch.GetCounters("component");
            }), Is.EqualTo("1, 2"));
            Assert.That(Outcomes(80, game =>
            {
                var hand = game.Player(0).Hand.Count;
                var ring = game.PutOnTop(0, Artifact("Wanted"));
                Spend(game, game.Put(0, Real("Treasure Chest")), "Roll a d20", "CCCC", null, "Wanted", "Yes");
                return $"{game.Player(0).Life} {Tokens(game, 0, "Treasure")} {game.Player(0).Hand.Count - hand} {ring.Zone == ZoneType.Battlefield}";
            }), Is.EqualTo("37 0 0 False, 40 0 0 True, 40 5 0 False, 43 0 3 False"));
        }

        [Test]
        public void AVindicatorGivesDamageBack()
        {
            var game = new TestGame(2).Main();
            var horror = game.Put(0, Real("Phyrexian Vindicator"));
            Play(game, 1, Instant("This spell deals 7 damage to target creature."), "G", On(horror));
            Finish(game, "P1");
            Assert.That((horror.Zone, horror.DamageMarked, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 0, 33)));
        }

        [Test]
        public void TillersAndScarecrows()
        {
            foreach (var mode in new[] { "Untap that land", "Tap target nonland" })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Tiller Engine"));
                var ring = game.Put(1, Artifact("Ring"));
                var land = game.Put(0, Real("Gateway Plaza"), ZoneType.Hand);
                game.GiveMana(0, "C");
                game.Submit(new PlayLand(0, land.InstanceId));
                Finish(game, mode, "Pay", "Yes", "Ring");
                Assert.That((land.IsTapped, ring.IsTapped), Is.EqualTo(mode[0] == 'U' ? (false, false) : (true, true)));
            }
            foreach (var mode in new[] { "from your hand", "from your graveyard" })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var crow = game.Put(0, Real("Scaretiller"));
                var (own, dead) = (game.Put(0, Forest, ZoneType.Hand), game.Put(0, Real("Command Tower"), ZoneType.Graveyard));
                game.Attack((crow, At(1)));
                Finish(game, mode, "Yes", "Forest");
                Assert.That((own.Zone, dead.Zone), Is.EqualTo(mode.EndsWith("hand") ? (ZoneType.Battlefield, ZoneType.Graveyard) : (ZoneType.Hand, ZoneType.Battlefield)));
                Assert.That((own.Zone == ZoneType.Battlefield ? own : dead).IsTapped, Is.True);
            }
        }

        [Test]
        public void SpellsThatAreBetterLater()
        {
            // Visions of Beyond
            foreach (var cards in new[] { 19, 20 })
            {
                var game = new TestGame(2).Main();
                for (var i = 0; i < cards; i++) game.Put(1, Forest, ZoneType.Graveyard);
                var hand = game.Player(0).Hand.Count;
                Play(game, 0, Real("Visions of Beyond"), "U");
                Finish(game);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(cards == 20 ? 3 : 1));
            }

            // Increasing Devotion and Ignite the Future
            {
                var game = new TestGame(2).Main();
                var devotion = game.Put(0, Real("Increasing Devotion"), ZoneType.Graveyard);
                Play(game, 0, devotion, "WWCCCCCCC", "Flashback");
                Finish(game);
                Assert.That((Tokens(game, 0, "Human"), devotion.Zone), Is.EqualTo((10, ZoneType.Exile)));
                var tops = new[] { game.PutOnTop(0, Artifact("One", 9)), game.PutOnTop(0, Artifact("Two", 9)), game.PutOnTop(0, Forest) };
                Play(game, 0, game.Put(0, Real("Ignite the Future"), ZoneType.Graveyard), "RCCCCCCC", "Flashback");
                Finish(game);
                Play(game, 0, tops[0], "");
                Finish(game);
                game.Submit(new PlayLand(0, tops[2].InstanceId));
                Assert.That(string.Join(",", tops.Select(t => t.Zone)), Is.EqualTo("Battlefield,Exile,Battlefield"));
            }

            // Haunting Voyage
            {
                var game = new TestGame(2).Main();
                var dead = Enumerable.Range(0, 3).Select(i => game.Put(0, Named("Dead" + i, 1, 1, "Zombie"), ZoneType.Graveyard)).ToList();
                var elf = game.Put(0, Named("Elf", 1, 1, "Elf"), ZoneType.Graveyard);
                var voyage = game.Put(0, Real("Haunting Voyage"), ZoneType.Hand);
                Spend(game, voyage, "oretell", "CC");
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                Play(game, 0, voyage, "BBCCCCC", null);
                Finish(game, "Zombie");
                Assert.That((dead.Count(d => d.Zone == ZoneType.Battlefield), elf.Zone), Is.EqualTo((3, ZoneType.Graveyard)));
            }

            // Traverse the Ulvenwald, Thirst for Discovery and Accumulate Wisdom
            foreach (var isRich in new[] { false, true })
            {
                var game = new TestGame(2).Main();
                if (isRich) foreach (var card in new[] { Forest, Bear, Artifact("Ring"), Spell("enchantment") }) game.Put(0, card, ZoneType.Graveyard);
                var (basic, wolf) = (game.PutOnTop(0, MockDecks.BasicLand('W')), game.PutOnTop(0, Named("Wolf", 2, 2)));
                Play(game, 0, Real("Traverse the Ulvenwald"), "G");
                Finish(game, "Wolf", "Plains");
                Assert.That((basic.Zone, wolf.Zone), Is.EqualTo(isRich ? (ZoneType.Library, ZoneType.Hand) : (ZoneType.Hand, ZoneType.Library)));

                game = new TestGame(2).Main();
                EmptyHand(game, 0);
                for (var i = 0; i < 3; i++) game.PutOnTop(0, Artifact("Ring" + i));
                game.Put(0, isRich ? Forest : Bear, ZoneType.Hand);
                Play(game, 0, Real("Thirst for Discovery"), "UCC");
                Finish(game, "Discard a basic land", "Yes", "Forest");
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(isRich ? 3 : 2));

                game = new TestGame(2).Main();
                if (isRich) for (var i = 0; i < 3; i++) game.Put(0, MockDecks.Card("Lesson", "{G}", "Instant \u2014 Lesson", ""), ZoneType.Graveyard);
                var hand = game.Player(0).Hand.Count;
                Play(game, 0, Real("Accumulate Wisdom"), "UC");
                Finish(game);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(isRich ? 3 : 1));
            }
        }

        [Test]
        public void GarnaAsksWhetherItAttacked()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Garna, Bloodfist of Keld"));
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            var hand = game.Player(0).Hand.Count;
            game.Attack((one, At(1)));
            Kill(game, one);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(1).Life), Is.EqualTo((1, 40)));
            Kill(game, two);
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((1, 39, 39)));
        }

        [Test]
        public void ABankbusterRunsOut()
        {
            var game = new TestGame(2).Main();
            var truck = Play(game, 0, Real("Reckoner Bankbuster"), "CC");
            Finish(game);
            for (var i = 0; i < 3; i++)
            {
                Assert.That(Tokens(game, 0), Is.EqualTo(0));
                truck.IsTapped = false;
                Spend(game, truck, "Draw a card", "CC");
            }
            Assert.That((Tokens(game, 0, "Treasure"), Tokens(game, 0, "Pilot")), Is.EqualTo((1, 1)));
            truck.IsTapped = false;
            game.Use(0, truck, "Crew 3");
            Finish(game, "Pilot");
            Assert.That((truck.IsCreature, game.Named(0, "Pilot").Single().IsTapped), Is.EqualTo((true, true)), "Its power counts as 3.");
        }

        // ---------------------------------------------------------------- What had nothing to do in every game: places 1 to 5,500

        [Test]
        public void WhatUntapsSomethingUntapsIt()
        {
            var wrong = new System.Collections.Generic.List<string>();
            void Check(string name, System.Func<TestGame, CardInstance> act)
            {
                var game = new TestGame(2).Main();
                if (act(game).IsTapped) wrong.Add(name);
            }
            CardInstance Tapped(TestGame g, int player, CardDefinition card)
            {
                var instance = g.Put(player, card);
                instance.IsTapped = true;
                return instance;
            }

            var elf = Named("Elf", 1, 1, "Elf");
            foreach (var (card, text, mana, target) in new[]
            {
                (Real("Arbor Elf"), "Untap target Forest", "", Forest), (Real("Patriar's Seal"), "Untap target legendary", "C", Legend("Hero")),
                (Real("Wirewood Lodge"), "Untap target Elf", "G", elf), (Real("Vizier of Tumbling Sands"), "Untap another target", "", Artifact("Ring")),
                (Real("Seeker of Skybreak"), "Untap target creature", "", Bear), (Real("Aphetto Alchemist"), "Untap target artifact", "", Artifact("Ring")),
                (Real("Tyvar Kell"), "+1/+1 counter", "", elf), (Real("Tezzeret, Cruel Captain"), "Untap target artifact", "", Artifact("Ring")),
                (Real("Kelpie Guide"), "Untap another target", "", Artifact("Ring")),
            })
            {
                Check(card.Name, g =>
                {
                    var tapped = Tapped(g, 0, target);
                    Spend(g, g.Put(0, card), text, mana, On(tapped));
                    return tapped;
                });
            }

            // It untaps itself.
            foreach (var (card, mana) in new[]
            {
                (Real("Grim Monolith"), "CCCC"), (Real("Staff of Compleation"), "CCCCC"), (Real("Fain, the Broker"), "BCCC"), (Real("Retrofitter Foundry"), "CCC"), (Real("Honor-Worn Shaku"), ""),
            })
            {
                Check(card.Name, g =>
                {
                    var hero = g.Put(0, Legend("Hero"));
                    var tapped = Tapped(g, 0, card);
                    Spend(g, tapped, "Untap", mana);
                    Assert.That(hero.IsTapped, Is.EqualTo(card.Name == "Honor-Worn Shaku"));
                    return tapped;
                });
            }

            // Another card that is cast or enters untaps it.
            foreach (var (card, spell) in new[]
            {
                (Real("Gwenna, Eyes of Gaea"), Named("Giant", 5, 5)), (Real("Thermo-Alchemist"), Spell("instant")), (Real("Unruly Catapult"), Spell("sorcery")),
                (Real("Grinding Station"), Artifact("Ring")), (Real("Blasting Station"), Bear), (Real("Spider Manifestation"), Artifact("Big", 4)),
            })
            {
                Check(card.Name, g =>
                {
                    var tapped = Tapped(g, 0, card);
                    Play(g, 0, spell, "GCCC");
                    Finish(g, "Yes");
                    return tapped;
                });
            }

            // Spells that untap their target.
            foreach (var (card, mana) in new[]
            {
                (Real("Shore Up"), "U"), (Real("Gift of the Viper"), "G"), (Real("Magic Damper"), "U"), (Real("Octopus Form"), "U"), (Real("Biosynthic Burst"), "GC"), (Real("Seize the Day"), "RCCC"),
            })
            {
                Check(card.Name, g =>
                {
                    var tapped = Tapped(g, 0, Bear);
                    Play(g, 0, card, mana, On(tapped));
                    Finish(g);
                    return tapped;
                });
            }

            // Returning something is the cost.
            foreach (var (card, returned) in new[] { (Real("Quirion Ranger"), Forest), (Real("Scryb Ranger"), Forest), (Real("Wirewood Symbiote"), elf) })
            {
                Check(card.Name, g =>
                {
                    var tapped = Tapped(g, 0, Bear);
                    var cost = g.Put(0, returned);
                    var ranger = g.Put(0, card);
                    Spend(g, ranger, "Untap target creature", "", On(tapped));
                    Assert.That((cost.Zone, CanUse(g, ranger, "Untap target creature")), Is.EqualTo((ZoneType.Hand, false)));
                    return tapped;
                });
            }
            Check("Pemmin's Aura", g =>
            {
                var tapped = Tapped(g, 0, Bear);
                var aura = g.Put(0, Real("Pemmin's Aura"), ZoneType.Hand);
                Play(g, 0, aura, "UUC", null, null, On(tapped));
                Finish(g);
                Spend(g, aura, "Untap", "U");
                return tapped;
            });
            Check("Ioreth of the Healing House", g =>
            {
                var tapped = new[] { Tapped(g, 0, Legend("One")), Tapped(g, 1, Legend("Two")) };
                g.Use(0, g.Put(0, Real("Ioreth of the Healing House")), "two other", On(tapped[0]), On(tapped[1]));
                Finish(g);
                return tapped[tapped[0].IsTapped ? 0 : 1];
            });
            Check("Vizier of Tumbling Sands, cycled", g =>
            {
                var tapped = Tapped(g, 0, Artifact("Ring"));
                Spend(g, g.Put(0, Real("Vizier of Tumbling Sands"), ZoneType.Hand), "Cycling", "UC");
                return tapped;
            });
            Assert.That(string.Join(", ", wrong), Is.Empty);
        }

        [Test]
        public void StolenCreaturesCanAttack()
        {
            foreach (var (card, mana) in new[] { (Real("Act of Treason"), "RCC"), (Real("Coercive Recruiter"), "RCCCC"), (Real("Flayer of Loyalties"), "CCCCCCCCCC") })
            {
                var game = new TestGame(2).Main();
                var victim = game.Put(1, Bear);
                victim.IsTapped = true;
                var spell = game.Put(0, card, ZoneType.Hand);
                Play(game, 0, spell, mana, null, null, card.Name != "Act of Treason" ? System.Array.Empty<GameTarget>() : new[] { On(victim) });
                Finish(game, "Bear");
                Assert.That((victim.ControllerId, victim.IsTapped, victim.HasKeyword(Keyword.Haste)), Is.EqualTo((0, false, true)), card.Name);
                Assert.That((victim.Power, victim.Effective.HasType("Pirate")), Is.EqualTo((card.Name.StartsWith("Flayer") ? 10 : 2, card.Name.StartsWith("Coercive"))));
                GoTo(game, TurnStep.PrecombatMain, 1);
                Assert.That(victim.ControllerId, Is.EqualTo(1));
            }

            var crew = new TestGame(3).Main();
            var own = crew.Put(1, Bear);
            own.IsTapped = true;
            Spend(crew, crew.Put(0, Real("Captivating Crew")), "Gain control", "RCCC", On(own));
            Assert.That((own.ControllerId, own.IsTapped), Is.EqualTo((0, false)));

            var ring = new TestGame(3).Main();
            var victims = new[] { ring.Put(1, Bear), ring.Put(2, Named("Wolf", 3, 3)), ring.Put(2, Named("Cat", 1, 1)) };
            foreach (var victim in victims) victim.IsTapped = true;
            GoToChapter(ring, ring.Put(0, Real("In the Darkness Bind Them")), 4, "Bear", "Wolf");
            Assert.That(string.Join(",", victims.Select(v => v.ControllerId + (v.IsTapped ? "t" : ""))), Is.EqualTo("0,0,2t"));
        }

        [Test]
        public void MoreCombats()
        {
            foreach (var (card, mana) in new[] { (Real("Relentless Assault"), "RRCC"), (Real("Overpowering Attack"), "RRCCC") })
            {
                var game = new TestGame(2).Main();
                var (bear, idle) = (game.Put(0, Bear), game.Put(0, Bear));
                idle.IsTapped = true;
                game.Attack((bear, At(1)));
                game.PassAround();
                game.AdvanceTo(TurnStep.PostcombatMain, 0);
                Assert.That(bear.IsTapped, Is.True);
                Play(game, 0, card, mana);
                Finish(game);
                Assert.That((bear.IsTapped, idle.IsTapped), Is.EqualTo((false, true)), card.Name);
                game.AdvanceTo(TurnStep.DeclareAttackers, 0);
                Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            }

            // Fear of Missing Out
            {
                var game = new TestGame(2).Main();
                foreach (var card in new[] { Forest, Bear, Artifact("Ring"), Spell("instant") }) game.Put(0, card, ZoneType.Graveyard);
                var fear = game.Put(0, Real("Fear of Missing Out"));
                game.Attack((fear, At(1)));
                Finish(game);
                Assert.That(fear.IsTapped, Is.False);
                game.AdvanceTo(TurnStep.CombatDamage, 0);
                game.AdvanceTo(TurnStep.DeclareAttackers, 0);
                game.Submit(new DeclareAttackers(0, new AttackDeclaration(fear.InstanceId, At(1))));
                Finish(game);
                Assert.That(fear.IsTapped, Is.True, "It attacks for the second time.");
            }
        }

        [Test]
        public void TheInitiativeUntapsEverything([Values] bool isDone)
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("White Plume Adventurer"));
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            if (isDone) game.Player(0).CompletedDungeons.Add("Undercity");
            game.AdvanceTo(TurnStep.EndStep, 0);
            one.IsTapped = two.IsTapped = true;
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Finish(game, "Bear");
            Assert.That(new[] { one, two }.Count(b => b.IsTapped), Is.EqualTo(isDone ? 0 : 1));
        }

        [Test]
        public void EquippedAgain()
        {
            foreach (var (card, mana) in new[]
            {
                (Real("Hammer of Nazahn"), "CCCC"), (Real("Embercleave"), "CCC"), (Real("Cranial Plating"), "C"), (Real("Celestial Armor"), "WCCC"), (Real("Maul of the Skyclaves"), "WWCC"),
            })
            {
                var game = new TestGame(2).Main();
                var (one, two) = (game.Put(0, Named("One", 1, 1)), game.Put(0, Named("Two", 1, 1)));
                var equipment = Play(game, 0, card, "WRRCCCC");
                Finish(game, "One", "Yes");
                game.Player(0).ManaPool.Clear();
                Assert.That(equipment.AttachedToId, Is.EqualTo(card.Name == "Cranial Plating" ? (int?)null : one.InstanceId), card.Name);
                Spend(game, equipment, "Equip", mana, On(two));
                Assert.That((equipment.AttachedToId.Value, one.Power, two.Power > 1), Is.EqualTo((two.InstanceId, 1, true)), card.Name);
            }
        }

        [Test]
        public void CopiesForOneTurn()
        {
            foreach (var (card, text, mana) in new[]
            {
                (Real("The Fire Crystal"), "Create a token", "RRCCCC"), (Real("The Jolly Balloon Man"), "Create a token", "C"), (Real("Saheeli, the Sun's Brilliance"), "Create a token", "UR"),
            })
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                Spend(game, game.Put(0, card), text, mana, On(bear));
                var token = game.Named(0, "Bear").Single(b => b.IsToken);
                Assert.That((token.Power, token.HasKeyword(Keyword.Haste), token.HasKeyword(Keyword.Flying), token.Effective.HasType("Artifact")),
                    Is.EqualTo(card.Name == "The Jolly Balloon Man" ? (1, true, true, false) : (2, true, false, card.Name.StartsWith("Saheeli"))), card.Name);
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Assert.That((Tokens(game, 0), bear.Zone), Is.EqualTo((0, ZoneType.Battlefield)));
            }

            // Zurgo's tokens stay, but only while Zurgo is there.
            foreach (var isThere in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var zurgo = game.Put(0, Real("Zurgo, Thunder's Decree"));
                game.Attack((zurgo, At(1)));
                Finish(game);
                Assert.That(Tokens(game, 0, "Warrior"), Is.EqualTo(2));
                if (!isThere) Kill(game, zurgo);
                GoTo(game, TurnStep.Upkeep, 1);
                Assert.That(Tokens(game, 0, "Warrior"), Is.EqualTo(isThere ? 2 : 0));
            }
        }

        [Test]
        public void AttackersGoHome()
        {
            var game = new TestGame(2).Main();
            var (bear, other) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Attack((bear, At(1)));
            HandOver(game, 1);
            Play(game, 1, Real("Aetherize"), "UCCC");
            Finish(game);
            Assert.That((bear.Zone, other.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void AConduitCastsOnlyOneSpell([Values] bool isSecond)
        {
            var game = new TestGame(2).Main();
            var conduit = game.Put(0, Real("Conduit of Worlds"));
            var dead = game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(0, Artifact("Ring", 0), ZoneType.Hand);
            if (isSecond) CastFree(game, 0);
            Finish(game);
            Spend(game, conduit, "Choose target nonland", "GC", On(dead), "Yes", "Cast");
            Finish(game);
            Assert.That(dead.Zone, Is.EqualTo(isSecond ? ZoneType.Graveyard : ZoneType.Battlefield));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(), Is.EqualTo(isSecond));
        }

        [Test]
        public void HiddenCardsWithAGoal()
        {
            foreach (var count in new[] { 2, 3 })
            {
                var game = new TestGame(2).Main();
                var (land, top) = (game.Put(0, Real("Windbrisk Heights"), ZoneType.Hand), game.PutOnTop(0, Artifact("Big", 9)));
                game.Submit(new PlayLand(0, land.InstanceId));
                Finish(game, "Big");
                Assert.That(top.Zone, Is.EqualTo(ZoneType.Exile));
                land.IsTapped = false;
                game.Attack(Enumerable.Range(0, count).Select(i => (game.Put(0, Bear), At(1))).ToArray());
                Spend(game, land, "You may play", "W", null, "Yes");
                Assert.That(top.Zone, Is.EqualTo(count == 3 ? ZoneType.Battlefield : ZoneType.Exile));
            }
            foreach (var count in new[] { 3, 4 })
            {
                var game = new TestGame(2).Main();
                var (land, top) = (game.Put(0, Real("Clive's Hideaway"), ZoneType.Hand), game.PutOnTop(0, Artifact("Big", 9)));
                game.Submit(new PlayLand(0, land.InstanceId));
                Finish(game, "Big");
                for (var i = 0; i < count; i++) game.Put(0, Legend("Hero" + i));
                Spend(game, land, "You may play", "CC", null, "Yes");
                Assert.That(top.Zone, Is.EqualTo(count == 4 ? ZoneType.Battlefield : ZoneType.Exile));
            }
        }

        [Test]
        public void ThingsHappenOnlyTheSecondTime()
        {
            // Tannuk, Memorial Ensign
            var game = new TestGame(2).Main();
            game.Put(0, Real("Tannuk, Memorial Ensign"));
            var drawn = new System.Collections.Generic.List<int>();
            var hand = game.Player(0).Hand.Count;
            for (var i = 0; i < 3; i++)
            {
                Effects(game).MoveCards(new[] { game.PutOnTop(0, Forest).InstanceId }, ZoneType.Battlefield);
                Finish(game);
                drawn.Add(game.Player(0).Hand.Count - hand);
            }
            Assert.That((string.Join(",", drawn), game.Player(1).Life), Is.EqualTo(("0,1,1", 37)));

            // Rite of Flame
            game = new TestGame(2).Main();
            game.Put(0, Real("Rite of Flame"), ZoneType.Graveyard);
            game.Put(1, Real("Rite of Flame"), ZoneType.Graveyard);
            Play(game, 0, Real("Rite of Flame"), "R");
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));

            // Arid Archway
            foreach (var name in new[] { "Desert", "Forest" })
            {
                game = new TestGame(2).Main();
                var land = game.Put(0, name == "Desert" ? MockDecks.Card("Dunes", "", "Land \u2014 Desert", "") : Forest);
                game.PutOnTop(0, Bear);
                var dead = game.Player(0).Graveyard.Count;
                game.Submit(new PlayLand(0, game.Put(0, Real("Arid Archway"), ZoneType.Hand).InstanceId));
                Finish(game, land.Name, "raveyard");
                Assert.That((land.Zone, game.Player(0).Graveyard.Count - dead), Is.EqualTo((ZoneType.Hand, name == "Desert" ? 1 : 0)));
            }
        }

        [Test]
        public void WhatWinsTheGame()
        {
            // Jace, Wielder of Mysteries
            foreach (var cards in new[] { 7, 8 })
            {
                var game = new TestGame(2).Main();
                var jace = game.Put(0, Real("Jace, Wielder of Mysteries"));
                Effects(game).AddCounters(jace.InstanceId, CounterType.Loyalty, 8);
                while (game.Player(0).Library.Count > cards) game.Engine.MoveCard(game.Player(0).Library[0], ZoneType.Exile);
                game.Use(0, jace, "Draw seven cards");
                Finish(game);
                Assert.That((game.State.IsGameOver, game.State.WinnerId == 0), Is.EqualTo((cards == 7, cards == 7)));
            }

            // Twenty-Toed Toad
            foreach (var (counters, hand) in new[] { (19, 19), (20, 0), (0, 20) })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                FillHand(game, 0, hand);
                var toad = game.Put(0, Real("Twenty-Toed Toad"));
                Effects(game).AddCounters(toad.InstanceId, "charge", counters);
                game.Attack((toad, At(1)));
                Finish(game);
                Assert.That(game.State.IsGameOver, Is.EqualTo(counters != 19));
            }

            // Strixhaven Stadium
            {
                var game = new TestGame(3).Main();
                var stadium = game.Put(0, Real("Strixhaven Stadium"));
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == stadium.InstanceId));
                Effects(game).AddCounters(stadium.InstanceId, "point", 7);
                game.Attack((game.Put(0, Bear), At(1)), (game.Put(0, Bear), At(2)));
                game.PassAround();
                game.PassAround();
                Finish(game);
                Assert.That((game.Player(1).HasLost, game.Player(2).HasLost, stadium.GetCounters("point")), Is.EqualTo((false, true, 0)).Or.EqualTo((true, false, 0)), "The tenth counter.");
            }
        }

        [Test]
        public void CountersGoAway()
        {
            // Heartless Act
            var game = new TestGame(2).Main();
            var bear = game.Put(1, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 4);
            PlayModes(game, 0, Real("Heartless Act"), "BC", new[] { 1 }, On(bear));
            Finish(game, "3");
            Assert.That(Counters(bear), Is.EqualTo(1));

            // Glissa Sunslayer
            var glissa = game.Put(0, Real("Glissa Sunslayer"));
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Fight(glissa, At(1));
            game.PassAround();
            Finish(game, "Remove up to three", "Bear", "2");
            Assert.That(Counters(bear), Is.EqualTo(0));

            // Goldberry, River-Daughter
            game = new TestGame(2).Main();
            var goldberry = game.Put(0, Real("Goldberry, River-Daughter"));
            bear = game.Put(0, Bear);
            Effects(game).AddCounters(goldberry.InstanceId, CounterType.PlusOnePlusOne, 2);
            var hand = game.Player(0).Hand.Count;
            Spend(game, goldberry, "Move one or more", "U", On(bear), "2");
            Assert.That((Counters(goldberry) + Counters(bear), Counters(bear) > 0, game.Player(0).Hand.Count - hand), Is.EqualTo((2, true, 1)));
        }

        [Test]
        public void AnotherTableOfConditions()
        {
            // Card, what is played before, mana, what is counted, and what it has to be.
            var results = new System.Collections.Generic.List<string>();
            void Note(string name, object result) => results.Add(name + " " + result);

            // Blacksmith's Skill
            foreach (var type in new[] { "Artifact Creature \u2014 Golem", "Creature \u2014 Golem" })
            {
                var game = new TestGame(2).Main();
                var golem = game.Put(0, Sized("{2}", type));
                Play(game, 0, Real("Blacksmith's Skill"), "W", On(golem));
                Finish(game);
                Note("skill", golem.Power);
            }

            // Hydaelyn, the Mothercrystal
            foreach (var isLegend in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                Turned(game, 0, Two("Venat, Heart of Hydaelyn"));
                var friend = game.Put(0, isLegend ? Legend("Hero") : Bear);
                var hand = game.Player(0).Hand.Count;
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                Finish(game);
                Note("crystal", $"{Counters(friend)} {friend.HasKeyword(Keyword.Indestructible)} {game.Player(0).Hand.Count - hand}");
            }

            // Reckless Handling
            foreach (var other in new[] { true, false })
            {
                var game = new TestGame(3).Main();
                EmptyHand(game, 0);
                if (!other) game.Put(0, Artifact("Ring"), ZoneType.Library);
                Play(game, 0, Real("Reckless Handling"), "RC");
                Finish(game, "Ring");
                Note("handling", game.Player(1).Life + game.Player(2).Life);
            }

            // Shoreline Looter
            foreach (var cards in new[] { 5, 6 })
            {
                var game = new TestGame(2).Main();
                for (var i = 0; i < cards; i++) game.Put(0, Forest, ZoneType.Graveyard);
                if (cards == 6) game.Put(0, Forest, ZoneType.Graveyard);
                var hand = game.Player(0).Hand.Count;
                game.Fight(game.Put(0, Real("Shoreline Looter")), At(1));
                game.PassAround();
                Finish(game);
                Note("looter", game.Player(0).Hand.Count - hand);
            }

            // Finale of Glory
            foreach (var x in new[] { 9, 10 })
            {
                var game = new TestGame(2).Main();
                Play(game, 0, game.Put(0, Real("Finale of Glory"), ZoneType.Hand), "WW" + new string('C', x), null, x);
                Finish(game);
                Note("finale", $"{Tokens(game, 0, "Soldier")} {Tokens(game, 0, "Angel")}");
            }

            // Boomerang Basics
            foreach (var owner in new[] { 0, 1 })
            {
                var game = new TestGame(2).Main();
                var ring = game.Put(owner, Artifact("Ring"));
                EmptyHand(game, 0);
                Play(game, 0, Real("Boomerang Basics"), "U", On(ring));
                Finish(game);
                Note("boomerang", game.Player(0).Hand.Count);
            }

            // Tevesh Szat, Doom of Fools
            foreach (var isCommander in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var szat = game.Put(0, Real("Tevesh Szat, Doom of Fools"));
                game.Put(0, Legend("Hero"), ZoneType.Battlefield, isCommander);
                EmptyHand(game, 0);
                game.Use(0, szat, "You may sacrifice");
                Finish(game, "Yes", "Hero");
                Note("szat", game.Player(0).Hand.Count(c => c.Name != "Hero"));
            }

            // Sorin, Imperious Bloodlord
            foreach (var type in new[] { "Vampire", "Human" })
            {
                var game = new TestGame(2).Main();
                var friend = game.Put(0, Named("Friend", 1, 1, type));
                game.Use(0, game.Put(0, Real("Sorin, Imperious Bloodlord")), "deathtouch and lifelink", On(friend));
                Finish(game);
                Note("sorin", $"{Counters(friend)} {friend.HasKeyword(Keyword.Lifelink)}");
            }

            // Bottle-Cap Blast and Contest of Claws
            foreach (var toughness in new[] { 5, 3 })
            {
                var game = new TestGame(2).Main();
                Play(game, 0, Real("Bottle-Cap Blast"), "RCCCC", On(game.Put(1, Named("Giant", 1, toughness))));
                Finish(game);
                var claws = new TestGame(2).Main();
                claws.PutOnTop(0, Artifact("Big", 3));
                var found = claws.PutOnTop(0, Artifact("Two", 2));
                claws.PutOnTop(0, Artifact("Three", 3));
                Play(claws, 0, Real("Contest of Claws"), "GC", On(claws.Put(0, Named("Cat", 5, 5))), On(claws.Put(1, Named("Giant", 1, toughness))));
                Finish(claws, "Cast", "Yes");
                Note("excess", $"{Tokens(game, 0, "Treasure")} {game.Named(0, "Treasure").All(t => t.IsTapped)} {found.Zone}");
            }

            // Minsc & Boo, Timeless Heroes
            foreach (var type in new[] { "Hamster", "Bear" })
            {
                var game = new TestGame(2).Main();
                var minsc = game.Put(0, Real("Minsc & Boo, Timeless Heroes"));
                game.Put(0, Named("Friend", 3, 3, type));
                var hand = game.Player(0).Hand.Count;
                game.Use(0, minsc, "Sacrifice a creature");
                Finish(game, "P1");
                Note("minsc", $"{game.Player(1).Life} {game.Player(0).Hand.Count - hand}");
            }

            // Blue Sun's Twilight and Black Sun's Twilight
            foreach (var x in new[] { 4, 5 })
            {
                var game = new TestGame(2).Main();
                var victim = game.Put(1, Bear);
                Play(game, 0, game.Put(0, Real("Blue Sun's Twilight"), ZoneType.Hand), "UU" + new string('C', x), null, x, On(victim));
                Finish(game);
                var black = new TestGame(2).Main();
                var (target, dead) = (black.Put(1, Named("Giant", 9, 5)), black.Put(0, Bear, ZoneType.Graveyard));
                Play(black, 0, black.Put(0, Real("Black Sun's Twilight"), ZoneType.Hand), "B" + new string('C', x), null, x, On(target));
                Finish(black);
                Note("twilight", $"{victim.ControllerId} {game.Named(0, "Bear").Count} {target.Zone} {dead.Zone} {dead.IsTapped}");
            }

            // Rundvelt Hordemaster
            foreach (var type in new[] { "Goblin", "Bear" })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Rundvelt Hordemaster"));
                var top = game.PutOnTop(0, Named("Next", 1, 1, type));
                Kill(game, game.Put(0, Named("Dead", 1, 1, "Goblin")));
                game.GiveMana(0, "G");
                Note("hordemaster", $"{top.Zone} {LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == top.InstanceId)}");
            }

            // Oriq Loremage
            foreach (var kind in new[] { "instant", "creature" })
            {
                var game = new TestGame(2).Main();
                var loremage = game.Put(0, Real("Oriq Loremage"));
                var wanted = game.PutOnTop(0, Spell(kind));
                Spend(game, loremage, "Search your library", "", null, wanted.Name);
                Note("loremage", $"{wanted.Zone} {Counters(loremage)}");
            }

            // Ring of Valkas
            foreach (var color in new[] { "R", "G" })
            {
                var game = new TestGame(2).Main();
                var friend = game.Put(0, Colored(color));
                Equip(game, 0, Real("Ring of Valkas"), friend);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                Note("valkas", Counters(friend));
            }

            // Aerith, Last Ancient
            foreach (var life in new[] { 6, 7 })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Aerith, Last Ancient"));
                var dead = game.Put(0, Bear, ZoneType.Graveyard);
                Effects(game).ChangeLife(0, life);
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Note("aerith", dead.Zone);
            }

            // Nibelheim Aflame
            foreach (var isFromHand in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var (hero, other) = (game.Put(0, Named("Hero", 3, 3)), game.Put(1, Named("Other", 3, 3)));
                EmptyHand(game, 0);
                FillHand(game, 0, 2);
                Play(game, 0, game.Put(0, Real("Nibelheim Aflame"), isFromHand ? ZoneType.Hand : ZoneType.Graveyard), "RRCCCCC", isFromHand ? CastSpell.Normally : "Flashback", null, On(hero));
                Finish(game);
                Note("nibelheim", $"{hero.Zone} {other.Zone} {game.Player(0).Hand.Count}");
            }

            // Tinybones, Trinket Thief
            foreach (var cards in new[] { 0, 1 })
            {
                var game = new TestGame(3).Main();
                EmptyHand(game, 1);
                FillHand(game, 1, cards);
                Spend(game, game.Put(0, Real("Tinybones, Trinket Thief")), "loses 10 life", "BBCCCC");
                Note("tinybones", $"{game.Player(1).Life} {game.Player(2).Life}");
            }

            // Emeritus of Abundance
            foreach (var lands in new[] { 7, 8 })
            {
                var game = new TestGame(2).Main();
                for (var i = 0; i < lands; i++) game.Put(0, Forest);
                var druid = game.Put(0, Two("Emeritus of Abundance"));
                game.Attack((druid, At(1)));
                Finish(game);
                Note("emeritus", druid.IsPrepared);
            }

            // Purphoros, Bronze-Blooded
            foreach (var card in new[] { Spell("red creature"), Sized("{4}", "Artifact Creature \u2014 Golem"), Bear })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var friend = game.Put(0, card, ZoneType.Hand);
                Spend(game, game.Put(0, Real("Purphoros, Bronze-Blooded")), "You may put", "RCC", null, "Yes", friend.Name);
                var haste = friend.HasKeyword(Keyword.Haste);
                var there = friend.Zone;
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Note("purphoros", $"{there} {haste} {friend.Zone}");
            }

            // Composer of Spring
            foreach (var count in new[] { 5, 6 })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                game.Put(0, Real("Composer of Spring"));
                for (var i = 0; i < count - 1; i++) game.Put(0, Spell("enchantment"));
                var friend = game.Put(0, Bear, ZoneType.Hand);
                Play(game, 0, Spell("enchantment"), "G");
                Finish(game, "Yes", "Bear");
                Note("composer", $"{friend.Zone} {friend.IsTapped}");
            }

            Assert.That(string.Join("\n", results), Is.EqualTo(string.Join("\n",
                "skill 4", "skill 2", "crystal 1 True 1", "crystal 1 True 0", "handling 80", "handling 76", "looter 0", "looter 1", "finale 9 0", "finale 10 10", "boomerang 2", "boomerang 0",
                "szat 3", "szat 2", "sorin 1 True", "sorin 0 True", "excess 0 True Library", "excess 2 True Battlefield", "minsc 37 3", "minsc 37 0",
                "twilight 0 1 Battlefield Graveyard False", "twilight 0 2 Graveyard Battlefield True", "hordemaster Exile True", "hordemaster Exile False", "loremage Graveyard 1", "loremage Graveyard 0",
                "valkas 1", "valkas 0", "aerith Hand", "aerith Battlefield", "nibelheim Battlefield Graveyard 2", "nibelheim Battlefield Graveyard 4", "tinybones 30 40", "tinybones 40 40",
                "emeritus False", "emeritus True", "purphoros Battlefield True Graveyard", "purphoros Battlefield True Graveyard", "purphoros Hand False Hand", "composer Hand False", "composer Battlefield True")));
        }

        [Test]
        public void EarthbendersBringLandsBack()
        {
            var wrong = new System.Collections.Generic.List<string>();
            void Check(string name, int counters, System.Action<TestGame, CardInstance> act)
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var land = game.Put(0, Forest);
                act(game, land);
                Finish(game);
                if (Counters(land) != counters) wrong.Add($"{name}: {Counters(land)} counters");
                Kill(game, land);
                if (land.Zone != ZoneType.Battlefield || !land.IsTapped || land.IsCreature) wrong.Add($"{name}: {land.Zone}");
            }

            foreach (var (card, mana, counters) in new[]
            {
                (Real("Toph, the Blind Bandit"), "GCC", 2), (Real("Bumi, Unleashed"), "RGCCC", 4), (Real("Badgermole"), "GCCCC", 2), (Real("Earthbending Lesson"), "GCCC", 4),
                (Real("Bumi, Eclectic Earthbender"), "GGCCC", 1), (Real("Earth Kingdom General"), "GCCC", 2), (Real("Toph, Greatest Earthbender"), "RGCC", 4), (Real("Earthbending Student"), "GCC", 2),
            })
            {
                Check(card.Name, counters, (g, land) =>
                {
                    var spell = g.Put(0, card, ZoneType.Hand);
                    Play(g, 0, spell, mana, null, null, card.Name == "Earthbending Lesson" ? new[] { On(land) } : System.Array.Empty<GameTarget>());
                });
            }
            Check("The Legend of Kyoshi", 3, (g, land) =>
            {
                FillHand(g, 0, 2);
                g.Put(0, Named("Zero", 1, 1));
                GoToChapter(g, g.Put(0, Two("The Legend of Kyoshi")), 2);
                if (!land.Effective.HasType("Island") || !land.Effective.HasType("Forest")) wrong.Add("no Island");
            });
            Assert.That(string.Join("\n", wrong), Is.Empty);
        }

        [Test]
        public void ChandraWantsYouToCastIt()
        {
            foreach (var (card, answer, life) in new[] { (Forest, "Yes", 38), (Artifact("Ring"), "nothing", 38), (Artifact("Ring"), "Yes", 40) })
            {
                var game = new TestGame(2).Main();
                var top = game.PutOnTop(0, card);
                game.GiveMana(0, "C");
                game.Use(0, game.Put(0, Real("Chandra, Torch of Defiance")), "Exile the top card");
                Finish(game, answer);
                Assert.That((game.Player(1).Life, top.Zone), Is.EqualTo((life, life == 40 ? ZoneType.Battlefield : ZoneType.Exile)));
            }
        }

        [Test]
        public void TopCardsInAnyOrder()
        {
            var game = new TestGame(2).Main();
            foreach (var name in new[] { "Three", "Two", "One" }) game.PutOnTop(0, Artifact(name));
            game.Submit(new PlayLand(0, game.Put(0, Real("Halimar Depths"), ZoneType.Hand).InstanceId));
            Finish(game, "Three", "Two", "One");
            Assert.That(string.Join(",", game.Player(0).Library.Take(3).Select(c => c.Name)), Is.EqualTo("Three,Two,One").Or.EqualTo("One,Two,Three"));
            Assert.That(game.Player(0).Library.Take(3).Any(c => c.Name == "Three"), Is.True);
        }

        [Test]
        public void SolidarityDoublesNewTokens()
        {
            var game = new TestGame(2).Main();
            var old = CastTokens(game);
            Play(game, 0, Real("Renewed Solidarity"), "WCC");
            Finish(game, "Goblin");
            Assert.That((old, Tokens(game, 0, "Goblin")), Is.EqualTo((2, 2)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((Tokens(game, 0, "Goblin"), Tokens(game, 0, "Elf")), Is.EqualTo((4, 1)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(Tokens(game, 0, "Goblin"), Is.EqualTo(4), "They entered in another turn.");
        }

        private static int CastTokens(TestGame game)
        {
            Play(game, 0, Sorcery("Create two 1/1 red Goblin creature tokens. Create a 1/1 green Elf creature token."), "G");
            Finish(game);
            return Tokens(game, 0, "Goblin");
        }

        [Test]
        public void ABlastZoneCountsItsCounters()
        {
            var game = new TestGame(2).Main();
            game.Submit(new PlayLand(0, game.Put(0, Real("Blast Zone"), ZoneType.Hand).InstanceId));
            var zone = game.Named(0, "Blast Zone").Single();
            var (one, two, three, land) = (game.Put(0, Artifact("One", 1)), game.Put(1, Artifact("Two", 2)), game.Put(1, Artifact("Three", 3)), game.Put(1, Forest));
            Effects(game).AddCounters(zone.InstanceId, "charge", 1);
            Spend(game, zone, "Destroy each nonland", "CCC");
            Assert.That(string.Join(",", new[] { one, two, three, land, zone }.Select(c => c.Zone == ZoneType.Battlefield)), Is.EqualTo("True,False,True,True,False"));

            // Dauntless Dismantler
            var dismantler = game.Put(0, Real("Dauntless Dismantler"));
            game.GiveMana(0, "WCCCCCC");
            game.Submit(new ActivateAbility(0, dismantler.InstanceId, 0, null, null, 3));
            Finish(game);
            Assert.That((one.Zone, three.Zone, dismantler.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void ACommandoWatchesTheOthers()
        {
            foreach (var target in new[] { 0, 2 })
            {
                var game = new TestGame(3);
                game.Main(1);
                game.Put(0, Real("Firemane Commando"));
                var hand = game.Player(1).Hand.Count;
                game.Attack((game.Put(1, Bear), At(target)), (game.Put(1, Bear), At(2)));
                Finish(game);
                Assert.That(game.Player(1).Hand.Count - hand, Is.EqualTo(target == 2 ? 1 : 0));
            }
        }

        [Test]
        public void CountersAreDoubled()
        {
            foreach (var (card, text, mana) in new[] { (Real("Aetheric Amplifier"), "target permanent", "CCCC"), (Real("Vorel of the Hull Clade"), "Double", "GU") })
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 2);
                Effects(game).AddCounters(bear.InstanceId, "charge", 3);
                var doubler = game.Put(0, card);
                game.GiveMana(0, mana);
                if (card.Name == "Aetheric Amplifier") game.Submit(new ActivateAbility(0, doubler.InstanceId, 0, new[] { On(bear) }, new[] { 0 }));
                else game.Use(0, doubler, text, On(bear));
                Finish(game);
                Assert.That((Counters(bear), bear.GetCounters("charge")), Is.EqualTo((4, 6)), card.Name);
            }
            var energy = new TestGame(2).Main();
            Play(energy, 0, Sorcery("You get {E}{E}{E}."), "G");
            Finish(energy);
            energy.GiveMana(0, "CCCC");
            energy.Submit(new ActivateAbility(0, energy.Put(0, Real("Aetheric Amplifier")).InstanceId, 0, null, new[] { 1 }));
            Finish(energy);
            Assert.That(energy.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(6));
        }

        [Test]
        public void AWholeFamilyReturns()
        {
            var game = new TestGame(2).Main();
            var cards = new[] { game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Named("Other", 1, 1, "Bear"), ZoneType.Graveyard), game.Put(0, Named("Wolf", 1, 1, "Wolf"), ZoneType.Graveyard), game.Put(1, Bear, ZoneType.Graveyard) };
            Play(game, 0, Real("Bloodline Bidding"), "BBCCCCCC");
            Finish(game, "Bear");
            Assert.That(string.Join(",", cards.Select(c => c.Zone == ZoneType.Battlefield)), Is.EqualTo("True,True,False,False"));
        }

        [Test]
        public void AForgeForNewCommanders()
        {
            var game = new TestGame(2).Main();
            var forge = game.Put(0, Real("Forge of Heroes"));
            game.Put(0, Legend("Old"), ZoneType.Battlefield, true);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(CanUse(game, forge, "Choose target commander"), Is.False);
            var hero = game.Put(0, Legend("Hero"), ZoneType.Command, true);
            Play(game, 0, hero, "G");
            Finish(game);
            Spend(game, forge, "Choose target commander", "", On(hero));
            Assert.That(Counters(hero), Is.EqualTo(1));
            forge.IsTapped = false;
            var walker = game.Put(0, Real("Tevesh Szat, Doom of Fools"), ZoneType.Command, true);
            Play(game, 0, walker, "BCCCC");
            Finish(game);
            Spend(game, forge, "Choose target commander", "", On(walker));
            Assert.That((walker.Loyalty, Counters(walker)), Is.EqualTo((5, 0)));
        }

        [Test]
        public void AlandraDrawsFiveCards()
        {
            var game = new TestGame(2).Main();
            EmptyHand(game, 0);
            var alandra = game.Put(0, Real("Alandra, Sky Dreamer"));
            Effects(game).DrawCards(0, 2);
            Finish(game);
            Assert.That(Tokens(game, 0, "Drake"), Is.EqualTo(1));
            Effects(game).DrawCards(0, 3);
            Finish(game);
            var drake = game.Named(0, "Drake").Single();
            Assert.That((game.Player(0).Hand.Count, alandra.Power, drake.Power), Is.EqualTo((5, 7, 7)));
        }

        [Test]
        public void ABaubleLooksAndDraws()
        {
            var game = new TestGame(2).Main();
            EmptyHand(game, 1);
            game.Put(1, Artifact("Secret"), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.Use(0, game.Put(0, Real("Urza's Bauble")), "Look at a card", At(1));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            Assert.That(game.State.PendingChoice.Prompt + string.Join(",", game.Options), Does.Contain("Secret"));
            Finish(game);
            GoTo(game, TurnStep.Draw, 1);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
        }

        [Test]
        public void ASpikefieldHazardExiles()
        {
            var game = new TestGame(2).Main();
            var (small, big) = (game.Put(1, Named("Small", 1, 1)), game.Put(1, Named("Big", 3, 3)));
            Play(game, 0, Two("Spikefield Hazard"), "R", On(small));
            Finish(game);
            Play(game, 0, Two("Spikefield Hazard"), "R", On(big));
            Finish(game);
            Kill(game, big);
            Assert.That((small.Zone, big.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
        }

        [Test]
        public void APlanetariumCastsTheTopCard()
        {
            var game = new TestGame(2).Main();
            var planetarium = game.Put(0, Real("Planetarium of Wan Shi Tong"));
            var tops = new[] { game.PutOnTop(0, Artifact("Third", 9)), game.PutOnTop(0, Artifact("Second", 9)), game.PutOnTop(0, Artifact("First", 9)) };
            for (var i = 0; i < 2; i++)
            {
                planetarium.IsTapped = false;
                Spend(game, planetarium, "Scry 2", "C", null, "Yes", "Cast");
            }
            Assert.That(tops.Count(t => t.Zone == ZoneType.Battlefield), Is.EqualTo(1), "Only once each turn.");
        }

        [Test]
        public void EorlingasTakeTheCrown()
        {
            var game = new TestGame(2).Main();
            Play(game, 0, game.Put(0, Real("Forth Eorlingas!"), ZoneType.Hand), "RWCC", null, 2);
            Finish(game);
            var knights = game.Named(0, "Human Knight");
            game.Attack(knights.Select(k => (k, At(1))).ToArray());
            game.PassAround();
            Assert.That(game.State.MonarchId == null, Is.True);
            game.PassAround();
            Finish(game);
            Assert.That((knights.Count, game.State.MonarchId == 0, game.Player(1).Life), Is.EqualTo((2, true, 36)));
        }

        [Test]
        public void CommandsWithTwoChoices()
        {
            // Quandrix Command
            var game = new TestGame(2).Main();
            var spell = Play(game, 0, Artifact("Ring"), "C");
            var bear = game.Put(1, Bear);
            PlayModes(game, 1, Real("Quandrix Command"), "GUC", new[] { 1, 2 }, On(spell), On(bear));
            Finish(game);
            Assert.That((spell.Zone, Counters(bear)), Is.EqualTo((ZoneType.Graveyard, 2)));
            var (one, two, three) = (game.Put(1, Forest, ZoneType.Graveyard), game.Put(1, Bear, ZoneType.Graveyard), game.Put(1, Artifact("Other"), ZoneType.Graveyard));
            var card = game.Put(1, Real("Quandrix Command"), ZoneType.Hand);
            game.GiveMana(1, "GUC");
            HandOver(game, 1);
            game.Submit(new CastSpell(1, card.InstanceId, 0, new[] { On(bear), At(1), On(one), On(two), GameTarget.None }, new[] { 0, 3 }));
            Finish(game);
            Assert.That((bear.Zone, one.Zone, two.Zone, three.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Library, ZoneType.Library, ZoneType.Graveyard)));

            // Verdant Command
            game = new TestGame(2).Main();
            var walker = game.Put(0, Planeswalker(3, "+1: You gain 2 life."));
            game.Use(0, walker, "You gain 2 life");
            var ability = GameTarget.Ability(game.State.Stack.Last().Id);
            PlayModes(game, 1, Real("Verdant Command"), "GC", new[] { 0, 1 }, At(1), ability);
            Finish(game);
            Assert.That((game.Player(0).Life, walker.Loyalty, game.Named(1, "Squirrel").Count(s => s.IsTapped)), Is.EqualTo((40, 4, 2)));

            // Airbender's Reversal
            game = new TestGame(2).Main();
            var attacker = game.Put(1, Bear);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Attack((attacker, At(0)));
            HandOver(game, 0);
            PlayModes(game, 0, Real("Airbender's Reversal"), "WC", new[] { 0 }, On(attacker));
            Finish(game);
            var own = game.Put(0, Bear);
            HandOver(game, 0);
            PlayModes(game, 0, Real("Airbender's Reversal"), "WC", new[] { 1 }, On(own));
            Finish(game);
            Assert.That((attacker.Zone, own.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile)));
            game.GiveMana(0, "CC");
            GoTo(game, TurnStep.PrecombatMain, 0);
            Play(game, 0, own, "CC");
            Finish(game);
            Assert.That(own.Zone, Is.EqualTo(ZoneType.Battlefield), "It costs {2} instead of its mana cost.");
        }

        [Test]
        public void ConfinementCostsACardEachTurn([Values] bool pays)
        {
            var game = new TestGame(2).Main();
            var confinement = game.Put(0, Real("Solitary Confinement"));
            GoTo(game, TurnStep.PrecombatMain, 1);
            FillHand(game, 0, 3);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, pays ? "Discard" : "Don't");
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((confinement.Zone, game.Player(0).Hand.Count), Is.EqualTo(pays ? (ZoneType.Battlefield, 2) : (ZoneType.Graveyard, 4)), "The draw step is skipped only while it is there.");
        }

        [Test]
        public void ATowerCountsToTwelve()
        {
            var game = new TestGame(2).Main();
            var tower = game.Put(0, Real("Trenzalore Clocktower"));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == tower.InstanceId));
            Assert.That(tower.GetCounters("time"), Is.EqualTo(1));
            Effects(game).AddCounters(tower.InstanceId, "time", 11);
            tower.IsTapped = false;
            game.GiveMana(0, "UC");
            Assert.That(CanUse(game, tower, "draw seven cards"), Is.False);
            game.Put(0, Named("Doctor", 1, 1, "Time Lord"));
            for (var i = 0; i < 5; i++) game.Put(0, Forest, ZoneType.Graveyard);
            Spend(game, tower, "draw seven cards", "");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count, tower.Zone), Is.EqualTo((7, 0, ZoneType.Exile)));
        }

        [Test]
        public void AuronExilesTheWeak()
        {
            var game = new TestGame(2).Main();
            var auron = game.Put(0, Real("Auron, Venerated Guardian"));
            var (weak, strong) = (game.Put(1, Bear), game.Put(1, Named("Strong", 3, 3)));
            game.Attack((auron, At(1)));
            Finish(game);
            Assert.That((Counters(auron), weak.Zone, strong.Zone), Is.EqualTo((1, ZoneType.Exile, ZoneType.Battlefield)));
            Kill(game, auron);
            Assert.That(weak.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void BearsFight()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Ayula, Queen Among Bears"));
            var victim = game.Put(1, Named("Victim", 1, 2));
            var bear = Play(game, 0, Bear, "GC");
            Finish(game, "fights", "Bear");
            Assert.That((victim.Zone, bear.DamageMarked + game.Named(0, "Ayula, Queen Among Bears").Single().DamageMarked), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void ASwordForTappedAndUntapped()
        {
            var game = new TestGame(2).Main();
            var (hero, tapped, untapped) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear));
            tapped.IsTapped = true;
            var sword = Equip(game, 0, Real("Sword of the Paruns"), hero);
            string Stats() => string.Join(" ", new[] { hero, tapped, untapped }.Select(c => c.Power + "/" + c.Toughness));
            Assert.That(Stats(), Is.EqualTo("2/4 2/2 2/4"));
            Spend(game, sword, "You may tap or untap", "CCC", null, "Yes", "Tap it");
            Assert.That((hero.IsTapped, Stats()), Is.EqualTo((true, "4/2 4/2 2/2")));
            Spend(game, sword, "You may tap or untap", "CCC", null, "Yes", "Untap it");
            Assert.That((hero.IsTapped, Stats()), Is.EqualTo((false, "2/4 2/2 2/4")));
        }

        [Test]
        public void RokusDragonsMakeMana()
        {
            var game = new TestGame(2).Main();
            var roku = Turned(game, 0, Two("The Legend of Roku"));
            Spend(game, roku, "Create a 4/4", "CCCCCCCC");
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            var dragon = game.Named(0, "Dragon").Single();
            game.Attack((dragon, At(1)));
            Finish(game);
            Assert.That((dragon.HasKeyword(Keyword.Flying), game.Player(0).ManaPool.Total), Is.EqualTo((true, 4)));
        }

        [Test]
        public void HandsAreShownToEverybody()
        {
            foreach (var (card, mana, wanted) in new[] { (Real("Duress"), "B", "Charm"), (Real("Thoughtseize"), "B", "Wolf"), (Real("The Cruelty of Gix"), "BBCCC", "Wolf") })
            {
                var game = new TestGame(3).Main();
                EmptyHand(game, 1);
                var cards = new[] { Forest, Spell("creature"), Spell("enchantment") }.Select(c => game.Put(1, c, ZoneType.Hand)).ToList();
                var spell = game.Put(0, card, ZoneType.Hand);
                Play(game, 0, spell, mana, null, null, card.Name == "The Cruelty of Gix" ? System.Array.Empty<GameTarget>() : new[] { At(1) });
                if (card.Name == "The Cruelty of Gix")
                {
                    game.ResolveStack();
                    Assert.That(game.Options.Count, Is.EqualTo(3), "Read ahead.");
                    game.Choose(0);
                    Finish(game, "P1");
                }
                else
                {
                    game.ResolveStack();
                }
                var options = game.State.PendingChoice == null ? "" : string.Join(",", game.Options);
                Finish(game, wanted);
                Assert.That(cards.Where(c => c.Zone == ZoneType.Graveyard).Select(c => c.Name).Single(), Is.EqualTo(wanted), card.Name + " offered " + options);
                Assert.That(game.Player(0).Life, Is.EqualTo(card.Name == "Thoughtseize" ? 38 : 40));
            }
        }

        [Test]
        public void AStudyHallForACommander()
        {
            var game = new TestGame(2).Main();
            var hero = game.Put(0, MockDecks.Card("Hero", "{1}", "Legendary Artifact", ""), ZoneType.Command, true);
            var hall = game.Put(0, Real("Study Hall"));
            var asked = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 2; i++)
            {
                hall.IsTapped = false;
                game.GiveMana(0, "C");
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Last(t => t.CardId == hall.InstanceId));
                if (i == 1) game.GiveMana(0, "CC");
                game.Submit(new CastSpell(0, hero.InstanceId));
                game.Notice();
                while (game.State.Stack.Count > 0 || game.State.PendingChoice != null)
                {
                    if (game.State.PendingChoice != null)
                    {
                        asked.Add(game.State.PendingChoice.Prompt);
                        game.Choose(0);
                    }
                    else game.ResolveStack();
                }
                Effects(game).MoveCards(new[] { hero.InstanceId }, ZoneType.Command);
                Finish(game, "Yes");
            }
            Assert.That(string.Join(" / ", asked), Does.Contain("cry").Or.Contain("top").Or.Contain("bottom"));
            Assert.That(asked.Count, Is.EqualTo(3), "One card, and then two.");
        }

        [Test]
        public void ABlessingFindsAnAura([Values] bool takes)
        {
            var game = new TestGame(2).Main();
            var bird = game.Put(0, Bear);
            var blessing = game.Put(0, Real("Songbirds' Blessing"), ZoneType.Hand);
            Play(game, 0, blessing, "WCCC", null, null, On(bird));
            Finish(game);
            var aura = game.PutOnTop(0, Spell("aura"));
            var top = game.PutOnTop(0, Forest);
            game.Attack((bird, At(1)));
            Finish(game, takes ? "Yes" : "No", "Bear");
            Assert.That((aura.Zone, top.Zone, game.Player(0).Library.Last() == top), Is.EqualTo((takes ? ZoneType.Battlefield : ZoneType.Hand, ZoneType.Library, true)));
        }

        [Test]
        public void TheFinalActInParts()
        {
            var game = new TestGame(2).Main();
            var siege = game.Put(0, TestCards.WithStats(MockDecks.Card("Siege", "{G}", "Battle \u2014 Siege", ""), null, null));
            var (bear, walker, dead) = (game.Put(1, Bear), game.Put(1, Planeswalker(3, "+1: You gain 2 life.")), game.Put(1, Bear, ZoneType.Graveyard));
            Effects(game).AddCounters(siege.InstanceId, "defense", 3);
            PlayModes(game, 0, Real("Final Act"), "BBCCCC", new[] { 1, 2, 3 });
            Finish(game);
            Assert.That((siege.Zone, bear.Zone, walker.Zone, dead.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, ZoneType.Exile, ZoneType.Exile)));
        }

        [Test]
        public void AMetalworkerShowsArtifacts()
        {
            var game = new TestGame(2).Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 3; i++) game.Put(0, Artifact("Ring" + i), ZoneType.Hand);
            game.Put(0, Bear, ZoneType.Hand);
            Assert.That(ManaFrom(game, game.Put(0, Real("Metalworker")), "All", "Ring0", "Ring1", "Ring2"), Is.EqualTo("CCCCCC"));
        }

        [Test]
        public void JazalLeadsTheAttack()
        {
            var game = new TestGame(2).Main();
            var (jazal, one, two, idle) = (game.Put(0, Real("Jazal Goldmane")), game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear));
            game.Attack((one, At(1)), (two, At(1)));
            Spend(game, jazal, "Attacking creatures", "WWCCC");
            Assert.That((one.Power, two.Toughness, idle.Power, jazal.Power), Is.EqualTo((4, 4, 2, 4)));
        }

        [Test]
        public void ALithoformingOfLands()
        {
            var game = new TestGame(2).Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 3; i++) game.Put(0, Forest);
            var lands = Enumerable.Range(0, 4).Select(_ => game.Put(0, Real("Command Tower"), ZoneType.Hand)).ToList();
            Play(game, 0, game.Put(0, Real("Nahiri's Lithoforming"), ZoneType.Hand), "RRCC", null, 2);
            Finish(game, "Forest");
            Assert.That((game.Named(0, "Forest").Count, game.Player(0).Hand.Count), Is.EqualTo((1, 6)));
            foreach (var land in lands.Take(3)) game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(lands.Count(l => l.IsTapped), Is.EqualTo(3));
            game.AssertRejected(new PlayLand(0, lands[3].InstanceId), "land");
        }

        [Test]
        public void BezaHelpsWhoIsBehind()
        {
            foreach (var isBehind in new[] { false, true })
            {
                var game = new TestGame(3).Main();
                foreach (var player in new[] { 0, 1, 2 }) EmptyHand(game, player);
                if (isBehind)
                {
                    game.Put(1, Forest);
                    game.Put(2, Bear);
                    game.Put(2, Bear);
                    FillHand(game, 1, 1);
                    Effects(game).ChangeLife(2, 1);
                }
                Play(game, 0, Real("Beza, the Bounding Spring"), "WWCC");
                Finish(game);
                Assert.That($"{Tokens(game, 0, "Treasure")} {game.Player(0).Life} {Tokens(game, 0, "Fish")} {game.Player(0).Hand.Count}", Is.EqualTo(isBehind ? "1 44 2 1" : "0 40 0 0"));
            }
        }

        [Test]
        public void DancersOpenADoor()
        {
            var game = new TestGame(2).Main();
            var card = Play(game, 0, Two("Mirror Room"), "UCC");
            Finish(game);
            Assert.That(card.Name, Is.EqualTo("Mirror Room"));
            Play(game, 0, Real("Ghostly Dancers"), "WWCCC");
            Finish(game, "nlock", "Fractured Realm");
            Assert.That((card.IsUnlocked(0), card.IsUnlocked(1), Tokens(game, 0, "Spirit")), Is.EqualTo((true, true, 2)), "It is fully unlocked now, and the Fractured Realm doubles that ability.");
        }

        [Test]
        public void AJitteWithoutItsPump()
        {
            foreach (var (mode, target) in new[] { ("+1/+1 counter", "hero"), ("Untap target land", "land"), ("can't block", "blocker") })
            {
                var game = new TestGame(2).Main();
                var (hero, land, blocker) = (game.Put(0, Bear), game.Put(0, Forest), game.Put(1, Bear));
                land.IsTapped = true;
                var jitte = Equip(game, 0, Real("Lost Jitte"), hero);
                game.Fight(hero, At(1));
                game.PassAround();
                Finish(game);
                Assert.That(jitte.GetCounters("charge"), Is.EqualTo(1));
                var ability = jitte.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Remove a charge counter"));
                var index = target == "hero" ? 2 : target == "land" ? 0 : 1;
                game.Submit(new ActivateAbility(0, jitte.InstanceId, ability, target == "hero" ? null : new[] { On(target == "land" ? land : blocker) }, new[] { index }));
                Finish(game);
                Assert.That((Counters(hero), land.IsTapped, CanBlock(game, blocker, hero)), Is.EqualTo((target == "hero" ? 1 : 0, target != "land", target != "blocker")), mode);
            }
        }

        [Test]
        public void SmallPartsOfOtherCards()
        {
            // Kelpie Guide
            var game = new TestGame(2).Main();
            var guide = game.Put(0, Real("Kelpie Guide"));
            for (var i = 0; i < 7; i++) game.Put(0, Forest);
            Assert.That(CanUse(game, guide, "Tap target permanent"), Is.False);
            game.Put(0, Forest);
            var victim = game.Put(1, Artifact("Ring"));
            Spend(game, guide, "Tap target permanent", "", On(victim));
            Assert.That(victim.IsTapped, Is.True);

            // Lady Octopus, Inspired Inventor
            game = new TestGame(2).Main();
            EmptyHand(game, 0);
            var octopus = game.Put(0, Real("Lady Octopus, Inspired Inventor"));
            Effects(game).DrawCards(0, 3);
            Finish(game);
            Assert.That(octopus.GetCounters("ingenuity"), Is.EqualTo(2));
            var (two, three) = (game.Put(0, Artifact("Two", 2), ZoneType.Hand), game.Put(0, Artifact("Three", 3), ZoneType.Hand));
            Spend(game, octopus, "You may cast an artifact", "", null, "Two", "Three", "Yes");
            Assert.That((two.Zone, three.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand)));

            // Ureni, the Song Unending
            game = new TestGame(3).Main();
            for (var i = 0; i < 4; i++) game.Put(0, Forest);
            var (one, other, own) = (game.Put(1, Named("One", 1, 2)), game.Put(2, Named("Other", 1, 2)), game.Put(0, Named("Own", 1, 2)));
            Play(game, 0, Real("Ureni, the Song Unending"), "GURCCCCC");
            game.ResolveStack();
            game.Notice();
            Assert.That(string.Join(",", game.Options), Does.Not.Contain("Own"));
            Finish(game, "One (", "Other (", "2 for One");
            Assert.That((one.Zone, other.Zone, own.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield)));

            // Cyber Conversion
            game = new TestGame(2).Main();
            var giant = game.Put(1, TestCards.WithStats(MockDecks.Card("Giant", "{G}", "Creature \u2014 Giant", "Flying"), "5", "5"));
            Play(game, 0, Real("Cyber Conversion"), "UU", On(giant));
            Finish(game);
            Assert.That((giant.IsFaceDown, giant.Power, giant.Effective.HasType("Artifact"), giant.Effective.HasType("Cyberman"), giant.HasKeyword(Keyword.Flying)), Is.EqualTo((true, 2, true, true, false)));

            // Reverse the Polarity
            game = new TestGame(2).Main();
            var spells = new[] { Play(game, 0, Bear, "GC"), Play(game, 1, Instant("You gain 5 life."), "G") };
            PlayModes(game, 0, Real("Reverse the Polarity"), "UUC", new[] { 0 });
            Finish(game);
            Assert.That((string.Join(",", spells.Select(s => s.Zone)), game.Player(1).Life), Is.EqualTo(("Graveyard,Graveyard", 40)));
        }

        [Test]
        public void CoinsForTurnsAndPiles()
        {
            string Outcomes(System.Func<TestGame, string> play)
            {
                var seen = new System.Collections.Generic.SortedSet<string>(System.StringComparer.Ordinal);
                for (var i = 0; i < 12; i++)
                {
                    var game = new TestGame(2).Main();
                    for (var j = 0; j < i; j++) game.State.Random.Next(20);
                    seen.Add(play(game));
                }
                return string.Join(", ", seen);
            }

            Assert.That(Outcomes(game =>
            {
                Play(game, 0, Real("Stitch in Time"), "URC");
                Finish(game);
                return "" + game.State.ExtraTurns.Count(p => p == 0);
            }), Is.EqualTo("0, 1"));
            Assert.That(Outcomes(game =>
            {
                var (land, ring) = (game.Put(1, Forest), game.Put(1, Artifact("Ring")));
                var pile = game.Put(0, Real("Boompile"));
                Spend(game, pile, "Flip a coin", "");
                return $"{land.Zone} {ring.Zone} {pile.Zone}";
            }), Is.EqualTo("Battlefield Battlefield Battlefield, Battlefield Graveyard Graveyard"));
            Assert.That(Outcomes(game =>
            {
                game.Put(0, Artifact("Ring"));
                Spend(game, game.Put(0, Real("Tavern Scoundrel")), "Flip a coin", "C");
                return "" + Tokens(game, 0, "Treasure");
            }), Is.EqualTo("0, 2"));
        }

        [Test]
        public void LonisTakesWithClues()
        {
            var game = new TestGame(2).Main();
            var lonis = game.Put(0, Real("Lonis, Cryptozoologist"));
            for (var i = 0; i < 3; i++)
            {
                Play(game, 0, Bear, "GC");
                Finish(game);
            }
            Assert.That(Tokens(game, 0, "Clue"), Is.EqualTo(3));
            var (big, small, land) = (game.PutOnTop(1, Artifact("Big", 3)), game.PutOnTop(1, Artifact("Small", 2)), game.PutOnTop(1, Forest));
            var deeper = big;
            game.Submit(new ActivateAbility(0, lonis.InstanceId, 0, new[] { At(1) }, null, 2));
            Finish(game, "Yes", "Small");
            Assert.That((small.Zone, small.ControllerId, land.Zone, deeper.Zone, Tokens(game, 0, "Clue")), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Library, ZoneType.Library, 1)));
            Assert.That(game.Player(1).Library.Last(), Is.EqualTo(land));
        }

        [Test]
        public void HowManyTargetsThereAreIsDecidedOnce()
        {
            // Endurance Bobblehead
            var game = new TestGame(2).Main();
            var (head, other) = (game.Put(0, Real("Endurance Bobblehead")), game.Put(0, Real("Agility Bobblehead")));
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            game.GiveMana(0, "CCC");
            game.Use(0, head, "Up to X target", On(one), On(two));
            Effects(game).Destroy(new[] { other.InstanceId });
            Finish(game);
            Assert.That((one.Power, two.Power), Is.EqualTo((3, 3)));

            // Ureni, the Song Unending
            game = new TestGame(2).Main();
            var lands = Enumerable.Range(0, 4).Select(_ => game.Put(0, Forest)).ToList();
            var victims = Enumerable.Range(0, 4).Select(i => game.Put(1, Named("Victim" + i, 1, 1))).ToList();
            Play(game, 0, Real("Ureni, the Song Unending"), "GURCCCCC");
            game.ResolveStack();
            game.Notice();
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).Destroy(lands.Take(3).Select(l => l.InstanceId).ToArray());
            Finish(game);
            Assert.That(victims.Count(v => v.Zone == ZoneType.Graveyard), Is.EqualTo(4));
        }

        // ---------------------------------------------------------------- What was always false or zero: places 1 to 5,500

        /// <summary>A creature that counts how often its ability triggers with +1/+1 counters.</summary>
        private static CardDefinition Counting(string subtype, int power = 1, string type = "Creature", string color = "{G}") =>
            TestCards.WithStats(MockDecks.Card("Counting " + subtype, color, type + " \u2014 " + subtype, "Whenever you gain life, put a charge counter on this creature."), "" + power, "4");

        [Test]
        public void AbilitiesThatTriggerTwice()
        {
            var results = new System.Collections.Generic.List<string>();
            void Check(string name, CardDefinition doubler, params CardDefinition[] cards)
            {
                var game = new TestGame(2).Main();
                game.Put(0, doubler);
                var counting = cards.Select(c => game.Put(0, c)).ToList();
                Effects(game).ChangeLife(0, 1);
                Finish(game);
                results.Add(name + " " + string.Join(",", counting.Select(c => c.GetCounters("charge"))));
            }

            Check("prodigy", Real("Harmonic Prodigy"), Counting("Shaman"), Counting("Wizard"), Counting("Bear"));
            Check("delney", Real("Delney, Streetwise Lookout"), Counting("Bear", 2), Counting("Giant", 3));
            Check("annie", Real("Annie Joins Up"), Counting("Bear", 1, "Legendary Creature"), Counting("Giant"));
            Check("twinflame", Real("Twinflame Travelers"), Counting("Elemental"), Counting("Bear"));
            Check("echoes", Real("Echoes of Eternity"), Counting("Eldrazi", 1, "Creature", "{2}"), Counting("Bear"));
            Assert.That(string.Join("\n", results), Is.EqualTo("prodigy 2,2,1\ndelney 2,1\nannie 2,1\ntwinflame 2,1\nechoes 2,1"));
        }

        [Test]
        public void OtherWaysToTriggerTwice()
        {
            // Echoes of Eternity: abilities of spells. The copy is not cast.
            var game = new TestGame(2).Main();
            game.Put(0, Real("Echoes of Eternity"));
            EmptyHand(game, 0);
            Play(game, 0, TestCards.WithStats(MockDecks.Card("Eldrazi", "{2}", "Creature \u2014 Eldrazi", "When you cast this spell, draw a card."), "1", "1"), "CC");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Named(0, "Eldrazi").Count), Is.EqualTo((2, 2)));

            // Cloud, Midgar Mercenary
            foreach (var isEquipped in new[] { true, false })
            {
                game = new TestGame(2).Main();
                var cloud = game.Put(0, Real("Cloud, Midgar Mercenary"));
                var sword = MockDecks.Card("Sword", "{1}", "Artifact \u2014 Equipment", "Whenever you gain life, put a charge counter on this Equipment.\nEquip {1}");
                var card = game.Put(0, sword);
                if (isEquipped) Effects(game).Attach(card.InstanceId, cloud.InstanceId);
                Effects(game).ChangeLife(0, 1);
                Finish(game);
                Assert.That(card.GetCounters("charge"), Is.EqualTo(isEquipped ? 2 : 1));
                EmptyHand(game, 0);
                game.PutOnTop(0, Named("Other", 1, 1));
                var found = Enumerable.Range(0, 2).Select(i => game.Put(0, MockDecks.Card("Blade" + i, "{1}", "Artifact \u2014 Equipment", "Equip {1}"), ZoneType.Library)).ToList();
                Effects(game).MoveCards(new[] { cloud.InstanceId }, ZoneType.Hand);
                Play(game, 0, cloud, "WW");
                Finish(game, "Blade");
                Assert.That(found.Count(c => c.Zone == ZoneType.Hand), Is.EqualTo(1), "It has just entered, without anything attached to it.");
            }

            // Gandalf the White
            foreach (var (type, enters, leaves) in new[] { ("Artifact", 2, 2), ("Legendary Enchantment", 2, 2), ("Enchantment", 1, 1) })
            {
                game = new TestGame(2).Main();
                game.Put(0, Real("Gandalf the White"));
                game.Put(0, MockDecks.Card("Altar", "{G}", "Enchantment", "Whenever a permanent you control enters, you gain 1 life."));
                game.Put(0, MockDecks.Card("Grave", "{G}", "Enchantment", "Whenever a permanent you control is put into a graveyard from the battlefield, you gain 1 life."));
                var thing = Play(game, 0, MockDecks.Card("Thing", "{G}", type, ""), "G");
                Finish(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(40 + enters), type);
                Kill(game, thing);
                Assert.That(game.Player(0).Life, Is.EqualTo(40 + enters + leaves), type);
            }

            // It counts once for each Gandalf, whatever the ability calls it, and also for the one that leaves.
            foreach (var text in new[] { "Whenever a creature dies, you gain 1 life.", "Whenever a creature you control leaves the battlefield, you gain 1 life.", "Whenever a creature is put into a graveyard from the battlefield, you gain 1 life." })
            {
                game = new TestGame(2).Main();
                var gandalf = game.Put(0, Real("Gandalf the White"));
                game.Put(0, MockDecks.Card("Grave", "{G}", "Enchantment", text));
                Kill(game, game.Put(0, Legend("Hero")));
                Assert.That(game.Player(0).Life, Is.EqualTo(42), text);
                Kill(game, gandalf, game.Put(0, Bear));
                Assert.That(game.Player(0).Life, Is.EqualTo(45), text);
            }

            // Echoes of Eternity: keywords of spells are triggered abilities too.
            game = new TestGame(2).Main();
            game.Put(0, Real("Echoes of Eternity"));
            for (var i = 0; i < 3; i++) game.PutOnTop(0, Artifact("Small" + i, 1));
            Play(game, 0, MockDecks.Card("Cascader", "{5}", "Artifact", "Cascade"), "CCCCC");
            Finish(game, "Cast", "Yes");
            Assert.That(game.Player(0).Battlefield.Count(c => c.Name.StartsWith("Small") && !c.IsToken), Is.EqualTo(2));
        }

        [Test]
        public void MoreCountersThanUsual()
        {
            foreach (var (card, expected) in new[] { (Real("Branching Evolution"), "4,2"), (Real("High Score"), "3,2") })
            {
                var game = new TestGame(2).Main();
                game.Put(0, card);
                var (bear, ring) = (game.Put(0, Bear), game.Put(0, Artifact("Ring")));
                foreach (var target in new[] { bear, ring }) Effects(game).AddCounters(target.InstanceId, CounterType.PlusOnePlusOne, 2);
                Assert.That(Counters(bear) + "," + Counters(ring), Is.EqualTo(expected), card.Name);
            }
        }

        [Test]
        public void ArtifactsThatUntapInEveryTurn()
        {
            foreach (var card in new[] { Real("Bender's Waterskin"), Real("Victory Chimes") })
            {
                var game = new TestGame(3).Main();
                var (skin, ring) = (game.Put(0, card), game.Put(0, Artifact("Ring")));
                foreach (var player in new[] { 1, 2, 0 })
                {
                    skin.IsTapped = ring.IsTapped = true;
                    GoTo(game, TurnStep.PrecombatMain, player);
                    Assert.That((skin.IsTapped, ring.IsTapped), Is.EqualTo((false, player != 0)), $"{card.Name} in the turn of P{player}");
                }
            }
        }

        [Test]
        public void MischiefCostsLife()
        {
            var game = new TestGame(2).Main();
            var (own, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            var bolt = Play(game, 0, MockDecks.Card("Bolt", "{2}{R}", "Instant", "This spell deals 3 damage to target creature."), "RCC", On(theirs));
            Play(game, 1, Real("Imp's Mischief"), "BC", On(bolt));
            Finish(game, "Bear");
            Assert.That((own.Zone, theirs.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 37)));
        }

        [Test]
        public void ForceOfVigorInAnotherTurn()
        {
            foreach (var player in new[] { 0, 1 })
            {
                var game = new TestGame(2).Main(player);
                EmptyHand(game, 0);
                var (force, green, ring) = (game.Put(0, Real("Force of Vigor"), ZoneType.Hand), game.Put(0, Bear, ZoneType.Hand), game.Put(1, Artifact("Ring")));
                HandOver(game, 0);
                var casts = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(c => c.CardId == force.InstanceId).ToList();
                Assert.That(casts.Count > 0, Is.EqualTo(player == 1));
                if (player == 0) continue;
                Play(game, 0, force, "", null, null, On(ring));
                Finish(game);
                Assert.That((green.Zone, ring.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
            }
        }

        [Test]
        public void HelpAgainstManyAttackers()
        {
            foreach (var isSpiders in new[] { true, false })
            {
                var game = new TestGame(3).Main();
                var attackers = Enumerable.Range(0, 4).Select(_ => game.Put(0, Bear)).ToList();
                var lands = game.Player(1).Library.Count(c => c.Name == "Forest");
                game.Attack(attackers.Select((a, i) => (a, At(i < 3 ? 1 : 2))).ToArray());
                HandOver(game, 1);
                Play(game, 1, isSpiders ? Real("Arachnogenesis") : Real("Jaheira's Respite"), "GCCCC");
                Finish(game, "Forest");
                Assert.That(Tokens(game, 1, "Spider"), Is.EqualTo(isSpiders ? 3 : 0));
                Assert.That(game.Named(1, "Forest").Count(f => f.IsTapped), Is.EqualTo(isSpiders ? 0 : 3));
                game.AdvanceTo(TurnStep.EndStep);
                Assert.That((game.Player(1).Life, game.Player(2).Life, lands > 0), Is.EqualTo((40, 40, true)));
            }
        }

        [Test]
        public void SpidersStillDealDamage()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            HandOver(game, 1);
            var giant = game.Put(1, Named("Giant", 5, 5));
            Play(game, 1, Real("Arachnogenesis"), "GCC");
            Finish(game);
            game.PassAround();
            var spider = game.Named(1, "Spider").Single();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(spider.InstanceId, bear.InstanceId), new BlockDeclaration(giant.InstanceId, bear.InstanceId)));
            game.PassAround();
            Assert.That((bear.DamageMarked, spider.Zone, giant.DamageMarked), Is.EqualTo((1, ZoneType.Battlefield, 0)));
        }

        [Test]
        public void ShieldsForAttackers()
        {
            foreach (var card in new[] { Real("Dolmen Gate"), Real("Losheel, Clockwork Scholar") })
            {
                foreach (var isArtifact in new[] { true, false })
                {
                    var game = new TestGame(2).Main();
                    game.Put(0, card);
                    var attacker = game.Put(0, Sized("{2}", isArtifact ? "Artifact Creature \u2014 Golem" : "Creature \u2014 Golem"));
                    var blocker = game.Put(1, Bear);
                    game.Fight(attacker, At(1), blocker);
                    game.PassAround();
                    Assert.That((attacker.Zone, blocker.Zone), Is.EqualTo((isArtifact || card.Name == "Dolmen Gate" ? ZoneType.Battlefield : ZoneType.Graveyard, ZoneType.Graveyard)), card.Name + isArtifact);
                }
            }

            // Obscuring Haze
            {
                var game = new TestGame(2).Main();
                game.Put(1, Legend("Hero"), ZoneType.Battlefield, true);
                var attacker = game.Put(0, Bear);
                game.Attack((attacker, At(1)));
                HandOver(game, 1);
                Play(game, 1, game.Put(1, Real("Obscuring Haze"), ZoneType.Hand), "", null);
                Finish(game);
                game.AdvanceTo(TurnStep.EndStep);
                Assert.That(game.Player(1).Life, Is.EqualTo(40));
            }

            // Caduceus, Staff of Hermes
            foreach (var life in new[] { 30, 29 })
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                Equip(game, 0, Real("Caduceus, Staff of Hermes"), bear);
                Effects(game).ChangeLife(0, life - 40);
                Effects(game).DealDamage(game.Put(1, Bear).InstanceId, On(bear), 1);
                Assert.That((bear.Power, bear.DamageMarked, bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo(life == 30 ? (7, 0, true) : (2, 1, false)));
            }
        }

        [Test]
        public void ACauldronForEveryColor()
        {
            var game = new TestGame(2).Main();
            var creature = game.Put(0, TestCards.WithStats(MockDecks.Card("Mage", "{U}", "Creature \u2014 Wizard", "{U}{U}: You gain 1 life."), "1", "1"));
            var stone = game.Put(0, MockDecks.Card("Stone", "{1}", "Artifact", "{U}: You gain 5 life."));
            game.GiveMana(0, "RR");
            Assert.That(CanUse(game, creature), Is.False);
            game.Put(0, Real("Agatha's Soul Cauldron"));
            Assert.That((CanUse(game, creature), CanUse(game, stone)), Is.EqualTo((true, false)));
            Spend(game, creature, "You gain 1 life", "");
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void TutorsFindOnlyTheirKind()
        {
            var results = new System.Collections.Generic.List<string>();
            void Check(string name, System.Action<TestGame> act, params (string Name, CardDefinition Card)[] cards)
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
                foreach (var (_, card) in cards) game.Put(0, card, ZoneType.Library);
                act(game);
                var offered = new System.Collections.Generic.SortedSet<string>(System.StringComparer.Ordinal);
                game.Notice();
                for (var i = 0; i < 40 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
                {
                    if (game.State.PendingChoice == null)
                    {
                        game.ResolveStack();
                        continue;
                    }
                    foreach (var option in game.Options) foreach (var (wanted, _) in cards) if (option.Contains(wanted)) offered.Add(wanted);
                    game.Choose(0);
                }
                results.Add(name + ": " + string.Join(",", offered));
            }

            Check("teachings", g => Play(g, 0, Two("Waterlogged Teachings"), "UCCC"), ("Fast", WithFlash("Fast")), ("Slow", Artifact("Slow")), ("Bolt", MockDecks.Card("Bolt", "{R}", "Instant", "You gain 1 life.")), ("Sorc", MockDecks.Card("Sorc", "{R}", "Sorcery", "You gain 1 life.")));
            Check("pod", g =>
            {
                g.Put(0, Named("Food", 1, 1));
                g.GiveMana(0, "GC");
                g.Use(0, g.Put(0, Real("Birthing Pod")), "Search your library");
            }, ("Two", MockDecks.Creature("Two", "{1}{G}", "Bear", 2, 2)), ("Three", MockDecks.Creature("Three", "{2}{G}", "Bear", 2, 2)));
            Check("tribute", g => Play(g, 0, Real("Tribute Mage"), "UCC"), ("One", Artifact("One", 1)), ("Two", Artifact("Two", 2)), ("Bear", Bear));
            Check("icon", g =>
            {
                Play(g, 0, Real("Icon of Ancestry"), "CCC");
                Finish(g, "Bear");
                g.GiveMana(0, "CCC");
                g.Use(0, g.Named(0, "Icon of Ancestry").Single(), "Look at the top three");
            }, ("Bruin", Named("Bruin", 2, 2, "Bear")), ("Wolf", Named("Wolf", 1, 1, "Wolf")), ("Ring", Artifact("Ring")));
            Assert.That(string.Join("\n", results), Is.EqualTo("teachings: Bolt,Fast\npod: Two\ntribute: Two\nicon: Bruin"));
        }

        [Test]
        public void WhatEscapesIsLarger()
        {
            var game = new TestGame(2).Main();
            var strider = game.Put(0, Real("Woe Strider"), ZoneType.Graveyard);
            for (var i = 0; i < 4; i++) game.Put(0, Forest, ZoneType.Graveyard);
            Play(game, 0, strider, "BBCCC", null);
            Finish(game);
            Assert.That((Counters(strider), game.Player(0).Graveyard.Count, Tokens(game, 0, "Goat")), Is.EqualTo((2, 0, 1)));
        }

        [Test]
        public void GingerbruteRunsAway()
        {
            var game = new TestGame(2).Main();
            var (brute, slow, fast) = (game.Put(0, Real("Gingerbrute")), game.Put(1, Bear), game.Put(1, Creature(1, 1, "Haste")));
            Spend(game, brute, "can't be blocked", "C");
            game.Attack((brute, At(1)));
            game.PassAround();
            Assert.That((CanBlock(game, slow, brute), CanBlock(game, fast, brute)), Is.EqualTo((false, true)));
        }

        [Test]
        public void AnEmissaryOfEveryKind()
        {
            foreach (var (kind, dealsDamage, canTarget) in new[] { ("Creature", false, true), ("Sorcery", true, false), ("Artifact", true, true) })
            {
                var game = new TestGame(2).Main();
                Play(game, 0, Real("Serra's Emissary"), "WWWCCCC");
                Finish(game, kind);
                var (bear, attacker) = (game.Put(0, Bear), game.Put(1, Bear));
                Effects(game).DealDamage(attacker.InstanceId, At(0), 2);
                Effects(game).DealDamage(attacker.InstanceId, On(bear), 1);
                Assert.That((game.Player(0).Life, bear.DamageMarked), Is.EqualTo(dealsDamage ? (38, 1) : (40, 0)), kind);
                GoTo(game, TurnStep.PrecombatMain, 1);
                var spell = game.Put(1, Sorcery("Destroy target creature."), ZoneType.Hand);
                game.GiveMana(1, "G");
                Assert.That(game.Engine.SubmitAction(new CastSpell(1, spell.InstanceId, 0, new[] { On(bear) })).IsAccepted, Is.EqualTo(canTarget), kind);
            }
        }

        [Test]
        public void OneThingOfEachPlayer()
        {
            // What each of three players loses: a creature (1), an artifact (2), a card in the graveyard (3).
            var results = new System.Collections.Generic.List<string>();
            void Check(string name, System.Action<TestGame> act, params string[] answers)
            {
                var game = new TestGame(3).Main();
                var cards = Enumerable.Range(0, 3).Select(p => new[]
                {
                    game.Put(p, Sized("{2}", "Creature \u2014 Golem")), game.Put(p, Artifact("Ring", 2)), game.Put(p, Named("Dead" + p, 1, 1), ZoneType.Graveyard)
                }).ToList();
                var bolts = Enumerable.Range(0, 3).Select(p => game.Put(p, Spell("instant"), ZoneType.Graveyard)).ToList();
                act(game);
                Finish(game, answers);
                string Show(CardInstance card, int owner, ZoneType zone) => card.Zone != zone ? card.Zone.ToString().Substring(0, 1) + (card.ControllerId == 0 && card.Zone == ZoneType.Battlefield ? "0" : "") :
                    card.ControllerId != owner ? "" + card.ControllerId : Counters(card) > 0 ? "+" : card.IsTapped ? "t" : card.Effective.HasType("Treasure") ? "$" : "-";
                results.Add(name + " " + string.Join(" ", cards.Select((c, p) => Show(c[0], p, ZoneType.Battlefield) + Show(c[1], p, ZoneType.Battlefield) + Show(c[2], p, ZoneType.Graveyard) + Show(bolts[p], p, ZoneType.Graveyard))));
            }

            Check("scriptures", g => GoToChapter(g, Turned(g, 0, Two("Sheoldred")), 1, "Thing"));
            Check("primordial", g => Play(g, 0, Real("Sepulchral Primordial"), "BBCCCCC"), "Dead");
            Check("judgment", g => Play(g, 0, Real("Windgrace's Judgment"), "BGCCC"), "Ring");
            Check("theorist", g => g.Use(0, g.Put(0, Real("The Theorist, Jace Beleren")), "For each opponent"), "Ring");
            Check("riptide", g => Play(g, 0, Real("Riptide Gearhulk"), "WWUUC"), "Ring");
            Check("nils", g =>
            {
                g.Put(0, Real("Nils, Discipline Enforcer"));
                g.AdvanceTo(TurnStep.EndStep);
            }, "Thing");
            Check("reality", g => Play(g, 0, Real("Desecrate Reality"), "WWWWWWW"), "Ring");
            Check("loam", g => Play(g, 0, Real("Afterlife from the Loam"), "BBBCCCCC"), "Dead");
            Check("taskmaster", g => Play(g, 0, Real("Hideous Taskmaster"), "RCCCCCC"), "Thing");
            Check("junker", g => Play(g, 0, Real("Demonic Junker"), "BCCCCCC"), "Thing");
            Check("foragers", g => Play(g, 0, Real("Bronzebeak Foragers"), "WCCC"), "Ring");
            Check("wave", g => Play(g, 0, Real("Dismantling Wave"), "WCC"), "Ring");
            Check("larcenist", g => Play(g, 0, Real("Kitesail Larcenist"), "UCC"), "Ring");
            Check("tasha", g => g.Use(0, g.Put(0, Real("Tasha, the Witch Queen")), "Draw a card"), "Instant");
            Check("balrog", g => Kill(g, g.Put(0, Real("The Balrog of Moria"))), "Thing");
            Check("hammers", g => g.Attack((g.Put(0, Real("Hammers of Moradin")), At(1))), "Thing");
            Assert.That(string.Join("\n", results), Is.EqualTo(string.Join("\n", "scriptures ---- G--- G---", "primordial ---- --B0- --B0-", "judgment ---- -G-- -G--", "theorist ---- -H-- -H--", "riptide ---- -L-- -L--",
                "nils +--- +--- +---", "reality ---- -E-- -E--", "loam --B0- --B0- --B0-", "taskmaster ---- 0--- 0---", "junker G--- G--- G---", "foragers ---- -E-- -E--", "wave ---- -G-- -G--", "larcenist -$-- -$-- -$--",
                "tasha ---- ---E ---E", "balrog ---- E--- E---", "hammers ---- t--- t---")));
        }

        /// <summary>Plays this land with these permanents on the battlefield, and says whether it entered tapped.</summary>
        private static bool EntersTapped(CardDefinition land, params CardDefinition[] own)
        {
            var game = new TestGame(2).Main();
            foreach (var card in own) game.Put(0, card);
            var played = game.Put(0, land, ZoneType.Hand);
            game.Submit(new PlayLand(0, played.InstanceId));
            Finish(game, "Don't", "No");
            return played.IsTapped;
        }

        [Test]
        public void LandsThatLookAtOtherLands()
        {
            var wrong = new System.Collections.Generic.List<string>();
            foreach (var (land, types) in new[]
            {
                (Real("Sulfur Falls"), "UR"), (Real("Clifftop Retreat"), "RW"), (Real("Dragonskull Summit"), "BR"), (Real("Isolated Chapel"), "WB"), (Real("Drowned Catacomb"), "UB"), (Real("Hinterland Harbor"), "GU"),
                (Real("Woodland Cemetery"), "BG"), (Real("Rootbound Crag"), "RG"), (Real("Sunpetal Grove"), "GW"), (Real("Glacial Fortress"), "WU"), (Real("Mistrise Village"), "RG"),
            })
            {
                foreach (var color in "WUBRG")
                {
                    if (EntersTapped(land, MockDecks.BasicLand(color)) == types.Contains(color)) wrong.Add($"{land.Name} with {color}");
                }
                if (!EntersTapped(land, Real("Command Tower"))) wrong.Add(land.Name + " alone");
            }
            foreach (var land in new[] { Real("Blackcleave Cliffs"), Real("Seachrome Coast"), Real("Concealed Courtyard"), Real("Razorverge Thicket"), Real("Darkslick Shores"), Real("Inspiring Vantage"), Real("Copperline Gorge"), Real("Spirebluff Canal"), Real("Blooming Marsh"), Real("Botanical Sanctum") })
            {
                if (EntersTapped(land, Forest, Forest) || !EntersTapped(land, Forest, Forest, Forest)) wrong.Add(land.Name);
            }
            foreach (var land in new[] { Real("Lair of the Hydra"), Real("Den of the Bugbear") })
            {
                if (EntersTapped(land, Forest) || !EntersTapped(land, Forest, Forest)) wrong.Add(land.Name);
            }
            if (EntersTapped(Real("Gateway Plaza"), Real("Gond Gate")) || EntersTapped(Real("Gond Gate"), Real("Gond Gate")) || !EntersTapped(MockDecks.Card("Cave", "", "Land", "This land enters tapped.\n{T}: Add {R}."), Real("Gond Gate"))) wrong.Add("Gond Gate");
            Assert.That(string.Join("\n", wrong), Is.Empty);
        }

        [Test]
        public void ATempleForDragons()
        {
            foreach (var what in new[] { "nothing", "hand", "battlefield" })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                if (what != "nothing") game.Put(0, Named("Drake", 2, 2, "Dragon"), what == "hand" ? ZoneType.Hand : ZoneType.Battlefield);
                var temple = game.Put(0, Real("Temple of the Dragon Queen"), ZoneType.Hand);
                game.Submit(new PlayLand(0, temple.InstanceId));
                Finish(game, "Reveal", "Yes", "Blue");
                Assert.That(temple.IsTapped, Is.EqualTo(what == "nothing"), what);
                temple.IsTapped = false;
                Assert.That(ManaFrom(game, temple), Is.EqualTo("U"));
            }
        }

        [Test]
        public void ManaThatRemembers()
        {
            // Crystalline Crawler
            var game = new TestGame(2).Main();
            var crawler = Play(game, 0, Real("Crystalline Crawler"), "WUBC");
            Finish(game);
            Assert.That(Counters(crawler), Is.EqualTo(3));

            // Jeweled Amulet
            var amulet = game.Put(0, Real("Jeweled Amulet"));
            Spend(game, amulet, "Put a charge counter", "R");
            Assert.That((amulet.GetCounters("charge"), CanUse(game, amulet)), Is.EqualTo((1, false)));
            amulet.IsTapped = false;
            Assert.That((ManaFrom(game, amulet), amulet.GetCounters("charge")), Is.EqualTo(("R", 0)));

            // Pit of Offerings
            game = new TestGame(2).Main();
            var pit = game.Put(0, Real("Pit of Offerings"), ZoneType.Hand);
            game.Put(0, Colored("WU"), ZoneType.Graveyard);
            game.Put(1, Artifact("Ring"), ZoneType.Graveyard);
            game.Submit(new PlayLand(0, pit.InstanceId));
            Finish(game);
            pit.IsTapped = false;
            var options = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(t => t.CardId == pit.InstanceId).ToList();
            var made = new System.Collections.Generic.SortedSet<string>(System.StringComparer.Ordinal);
            foreach (var option in options)
            {
                pit.IsTapped = false;
                game.Player(0).ManaPool.Clear();
                game.Submit(option);
                Finish(game);
                made.Add(string.Concat("WUBRGC".Where((_, i) => game.Player(0).ManaPool[(ManaType)i] > 0)));
            }
            Assert.That(string.Join(",", made), Is.EqualTo("C,U,W"));

            // Katilda, Dawnhart Prime
            game = new TestGame(2).Main();
            game.Put(0, Real("Katilda, Dawnhart Prime"));
            var human = game.Put(0, Named("Farmer", 1, 1, "Human"));
            Assert.That(ManaFrom(game, human), Is.EqualTo("G"), "It is green, whatever the colors of Katilda are.");
        }

        [Test]
        public void ManaOnlyForSomeSpells()
        {
            // Mech Hangar
            var game = new TestGame(2).Main();
            EmptyHand(game, 0);
            var hangar = game.Put(0, Real("Mech Hangar"));
            var cards = new[] { Named("Ace", 1, 1, "Pilot"), MockDecks.Card("Truck", "{G}", "Artifact \u2014 Vehicle", "Crew 1"), Named("Wolf", 1, 1) }.Select(c => game.Put(0, c, ZoneType.Hand)).ToList();
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(t => t.CardId == hangar.InstanceId).Last());
            Finish(game, "Green");
            Assert.That(string.Join(",", cards.Select(c => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == c.InstanceId))), Is.EqualTo("True,True,False"));

            // Ashling, Rimebound
            game = new TestGame(2);
            game.Main(1);
            var ashling = Turned(game, 0, Two("Ashling, Rekindled"));
            Assert.That(ashling.Name, Is.EqualTo("Ashling, Rimebound"));
            EmptyHand(game, 0);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game, "Green", "No");
            EmptyHand(game, 0);
            var (four, two) = (game.Put(0, Artifact("Four", 4), ZoneType.Hand), game.Put(0, Artifact("Two", 2), ZoneType.Hand));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.GiveMana(0, "CC");
            Play(game, 0, four, "", null);
            Finish(game);
            Assert.That((four.Zone, two.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Hand)));
        }

        [Test]
        public void ATotemStopsCreatures()
        {
            var game = new TestGame(2).Main();
            var elf = game.Put(0, Creature(1, 1, "{T}: Add {G}."));
            var mage = game.Put(0, Creature(1, 1, "{T}: You gain 1 life."));
            var stone = game.Put(0, MockDecks.Card("Stone", "{1}", "Artifact", "{T}: You gain 1 life."));
            Assert.That((LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(t => t.CardId == elf.InstanceId), CanUse(game, mage), CanUse(game, stone)), Is.EqualTo((true, true, true)));
            game.Put(1, Real("Cursed Totem"));
            Assert.That((LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(t => t.CardId == elf.InstanceId), CanUse(game, mage), CanUse(game, stone)), Is.EqualTo((false, false, true)));
        }

        [Test]
        public void ThingsOfOpponentsEnterTapped()
        {
            var game = new TestGame(2);
            game.Put(0, Real("Thalia and The Gitrog Monster"));
            game.Main(1);
            var (basic, tower) = (game.Put(1, Forest, ZoneType.Hand), game.Put(1, Real("Command Tower"), ZoneType.Library));
            game.Submit(new PlayLand(1, basic.InstanceId));
            Play(game, 1, Sorcery("Search your library for a land card, put it onto the battlefield, then shuffle."), "G");
            Finish(game, "Command Tower");
            var bear = Play(game, 1, Bear, "GC");
            Finish(game);
            var ring = Play(game, 1, Artifact("Ring"), "C");
            Finish(game);
            Assert.That((basic.IsTapped, tower.IsTapped, bear.IsTapped, ring.IsTapped), Is.EqualTo((false, true, true, false)));
        }

        [Test]
        public void FamiliesThatGrow()
        {
            // Headless Rider
            var game = new TestGame(2).Main();
            game.Put(0, Real("Headless Rider"));
            Kill(game, game.Put(0, Named("Dead", 1, 1, "Zombie")));
            Assert.That(Tokens(game, 0, "Zombie"), Is.EqualTo(1));
            Kill(game, game.Named(0, "Zombie").Single(), game.Put(0, Bear));
            Assert.That(Tokens(game, 0, "Zombie"), Is.EqualTo(0));

            // Go-Shintai of Life's Origin
            game = new TestGame(2).Main();
            Play(game, 0, Real("Go-Shintai of Life's Origin"), "GCCC");
            Finish(game);
            Play(game, 0, MockDecks.Card("Altar", "{G}", "Enchantment \u2014 Shrine", ""), "G");
            Finish(game);
            Assert.That(Tokens(game, 0, "Shrine"), Is.EqualTo(2), "The tokens themselves do not count.");

            // Hare Apparent
            game = new TestGame(2).Main();
            for (var i = 0; i < 3; i++)
            {
                Play(game, 0, Real("Hare Apparent"), "WC");
                Finish(game);
            }
            Assert.That(Tokens(game, 0, "Rabbit"), Is.EqualTo(3));
        }

        [Test]
        public void PartnersFindEachOther()
        {
            foreach (var (one, other) in new[]
            {
                (Real("Alisaie Leveilleur"), Real("Alphinaud Leveilleur")), (Real("Pippin, Warden of Isengard"), Real("Merry, Warden of Isengard")), (Real("Brallin, Skyshark Rider"), Real("Shabraz, the Skyshark")),
                (Real("Frodo, Adventurous Hobbit"), Real("Sam, Loyal Attendant")), (Real("Toothy, Imaginary Friend"), Real("Pir, Imaginative Rascal")),
            })
            {
                foreach (var (first, second) in new[] { (one, other), (other, one) })
                {
                    var game = new TestGame(2).Main();
                    var wanted = game.Put(1, second, ZoneType.Library);
                    Play(game, 0, first, "WWUUBBRRGGCC");
                    Finish(game, "P1", "Yes", second.Name);
                    Assert.That(wanted.Zone, Is.EqualTo(ZoneType.Hand), first.Name);
                }
            }
        }

        [Test]
        public void MoreAmounts()
        {
            // Wildsear, Scouring Maw
            var game = new TestGame(2).Main();
            game.Put(0, Real("Wildsear, Scouring Maw"));
            var (small, large) = (game.PutOnTop(0, Artifact("Small", 1)), game.PutOnTop(0, Artifact("Large", 2)));
            Play(game, 0, MockDecks.Card("Charm", "{1}{G}", "Enchantment", ""), "GC");
            Finish(game, "Cast", "Yes");
            Assert.That((small.Zone, large.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Library)), "Less than 2.");

            // Access Denied
            game = new TestGame(2).Main();
            var spell = Play(game, 0, Artifact("Large", 4), "CCCC");
            Play(game, 1, Real("Access Denied"), "UUCCC", On(spell));
            Finish(game);
            Assert.That((spell.Zone, Tokens(game, 1, "Thopter")), Is.EqualTo((ZoneType.Graveyard, 4)));

            // Jaws of Defeat
            game = new TestGame(2).Main();
            game.Put(0, Real("Jaws of Defeat"));
            foreach (var (power, toughness) in new[] { (5, 2), (1, 4), (3, 3) })
            {
                Play(game, 0, Named("Friend", power, toughness), "G");
                Finish(game);
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(34));

            // Omnath, Locus of Creation
            game = new TestGame(3).Main();
            game.Put(0, Real("Omnath, Locus of Creation"));
            var (theirs, own) = (game.Put(1, Planeswalker(5, "+1: You gain 2 life.")), game.Put(0, Planeswalker(5, "+1: You gain 2 life.")));
            var seen = new System.Collections.Generic.List<string>();
            for (var i = 0; i < 4; i++)
            {
                Effects(game).MoveCards(new[] { game.PutOnTop(0, Forest).InstanceId }, ZoneType.Battlefield);
                Finish(game);
                seen.Add($"{game.Player(0).Life} {game.Player(0).ManaPool.Total} {game.Player(1).Life} {game.Player(2).Life} {theirs.Loyalty} {own.Loyalty}");
            }
            Assert.That(string.Join("\n", seen), Is.EqualTo("44 0 40 40 5 5\n44 4 40 40 5 5\n44 4 36 36 1 5\n44 4 36 36 1 5"));

            // Keep Watch
            game = new TestGame(2).Main();
            var hand = game.Player(1).Hand.Count;
            game.Attack((game.Put(0, Bear), At(1)), (game.Put(0, Bear), At(1)));
            HandOver(game, 1);
            Play(game, 1, Real("Keep Watch"), "UCC");
            Finish(game);
            Assert.That(game.Player(1).Hand.Count - hand, Is.EqualTo(2));

            // Fiendlash
            game = new TestGame(2).Main();
            var bear = game.Put(0, Named("Tough", 2, 9));
            Equip(game, 0, Real("Fiendlash"), bear);
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, On(bear), 1);
            Finish(game, "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void ACurseSharesTheCards()
        {
            var game = new TestGame(3).Main();
            var curse = game.Put(0, Real("Curse of Verbosity"), ZoneType.Hand);
            Play(game, 0, curse, "UCC", null, null, At(2));
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.Attack((game.Put(1, Bear), At(2)), (game.Put(1, Bear), At(2)));
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select((p, i) => p.Hand.Count - hands[i])), Is.EqualTo("1,1,0"));
        }

        [Test]
        public void ErietteCharmsAttackers()
        {
            var game = new TestGame(3);
            game.Main(1);
            game.Put(0, Real("Eriette of the Charmed Apple"));
            var (charmed, free) = (game.Put(1, Bear), game.Put(1, Bear));
            var aura = game.Put(0, Spell("aura"));
            Effects(game).Attach(aura.InstanceId, charmed.InstanceId);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(charmed.InstanceId, At(0))), "attack");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(charmed.InstanceId, At(2)), new AttackDeclaration(free.InstanceId, At(0))));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("39,39,37"));
        }

        [Test]
        public void NeyithDrawsForFightsAndBlocks()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Neyith of the Dire Hunt"));
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            var hand = game.Player(0).Hand.Count;
            Play(game, 0, Sorcery("Target creature you control fights target creature you don't control."), "G", On(one), On(game.Put(1, Named("Rat", 1, 1))));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
            game.Fight(two, At(1), game.Put(1, Bear));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void SorceriesAtUnusualTimes()
        {
            // Flash Photography
            foreach (var owner in new[] { 0, 1 })
            {
                var game = new TestGame(2).Main(1);
                var ring = game.Put(owner, Artifact("Ring"));
                var photo = game.Put(0, Real("Flash Photography"), ZoneType.Hand);
                game.GiveMana(0, "UUCC");
                HandOver(game, 0);
                Assert.That(game.Engine.SubmitAction(new CastSpell(0, photo.InstanceId, 0, new[] { On(ring) })).IsAccepted, Is.EqualTo(owner == 0));
                Finish(game);
                Assert.That(Tokens(game, 0, "Ring"), Is.EqualTo(owner == 0 ? 1 : 0));
            }

            // Splinter's Technique and Restart Sequence
            {
                var game = new TestGame(2).Main();
                var ninja = game.Put(0, Bear);
                var (sneak, wanted) = (game.Put(0, Real("Splinter's Technique"), ZoneType.Hand), game.PutOnTop(0, Artifact("Wanted")));
                game.Attack((ninja, At(1)));
                game.PassAround();
                if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(1));
                Play(game, 0, sneak, "BC", "Sneak");
                Finish(game, "Bear", "Wanted");
                Assert.That((ninja.Zone, wanted.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));

                game = new TestGame(2).Main();
                var assassin = game.Put(0, Named("Assassin", 2, 2, "Assassin"));
                var (dead, restart) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Real("Restart Sequence"), ZoneType.Hand));
                game.GiveMana(0, "BC");
                Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == restart.InstanceId), Is.False);
                game.Player(0).ManaPool.Clear();
                game.Fight(assassin, At(1));
                game.AdvanceTo(TurnStep.PostcombatMain);
                Play(game, 0, restart, "BC", "Freerunning", null, On(dead));
                Finish(game);
                Assert.That(dead.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
        }

        [Test]
        public void ASiegeOfDragons()
        {
            var game = new TestGame(2).Main();
            Play(game, 0, Real("Outpost Siege"), "RCCC");
            Finish(game, "Dragons");
            var bear = game.Put(0, Bear);
            Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Hand);
            Finish(game, "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
        }

        [Test]
        public void LegendsFromTheTop()
        {
            // Heroes' Podium
            var game = new TestGame(2).Main();
            var podium = game.Put(0, Real("Heroes' Podium"));
            var (hero, deep) = (game.Put(0, Legend("Deep"), ZoneType.Library), game.PutOnTop(0, Legend("Hero")));
            game.PutOnTop(0, Bear);
            game.GiveMana(0, "CC");
            game.Submit(new ActivateAbility(0, podium.InstanceId, 0, null, null, 2));
            Finish(game, "Hero", "Yes");
            Assert.That((deep.Zone, hero.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Library)));

            // Dihada, Binder of Wills
            game = new TestGame(2).Main();
            EmptyHand(game, 0);
            var tops = new[] { game.PutOnTop(0, Forest), game.PutOnTop(0, Legend("One")), game.PutOnTop(0, MockDecks.Card("Hall", "", "Legendary Land", "")), game.PutOnTop(0, Bear) };
            game.Use(0, game.Put(0, Real("Dihada, Binder of Wills")), "Reveal the top four");
            Finish(game, "One", "Hall");
            Assert.That((string.Join(",", tops.Select(t => t.Zone)), Tokens(game, 0, "Treasure")), Is.EqualTo(("Graveyard,Hand,Hand,Graveyard", 2)));

            // Atraxa, Grand Unifier
            game = new TestGame(2).Main();
            EmptyHand(game, 0);
            foreach (var card in new[] { Forest, Bear, Artifact("Ring"), Planeswalker(3, "+1: You gain 2 life."), MockDecks.Card("Siege", "{G}", "Battle \u2014 Siege", ""), MockDecks.Card("Kin", "{G}", "Kindred Instant \u2014 Elf", "You gain 1 life."), Spell("sorcery"), Spell("enchantment"), Forest, Bear }) game.PutOnTop(0, card);
            Play(game, 0, Real("Atraxa, Grand Unifier"), "GWUBCCC");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(8), "The instant is also the only kindred card.");
        }

        // ---------------------------------------------------------------- Places 5,500 to 10,500

        [Test]
        public void MoreNinjasReplaceAnAttackerThatWasNotBlocked()
        {
            TestGame After(CardDefinition card, string mana, out CardInstance ninja, System.Action<TestGame> prepare = null)
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                prepare?.Invoke(game);
                ninja = game.Put(0, card, ZoneType.Hand);
                game.GiveMana(0, mana);
                Assert.That(CanUse(game, ninja), Is.False, "Not before the blocks.");
                game.Fight(bear, At(1));
                game.GiveMana(0, mana);
                game.Use(0, ninja, "injutsu");
                Answer(game, "Bear");
                Assert.That((bear.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 0)), card.Name);
                Finish(game, "Target", "Club", "Yes");
                Assert.That((ninja.Zone, ninja.IsTapped, IsAttacking(game, ninja)), Is.EqualTo((ZoneType.Battlefield, true, true)), card.Name);
                return game;
            }

            void Hit(TestGame game, CardInstance ninja, params string[] answers)
            {
                var (power, life) = (ninja.Power, game.Player(1).Life);
                for (var i = 0; i < 20 && game.State.Step < TurnStep.CombatDamage; i++) game.PassAround();
                Finish(game, answers);
                Assert.That(life - game.Player(1).Life, Is.EqualTo(power), ninja.Name);
            }

            // Nezumi Prowler gives deathtouch and lifelink as it enters, also to itself.
            var play = After(Real("Nezumi Prowler"), "BC", out var rat);
            Hit(play, rat);
            Assert.That((rat.HasKeyword(Keyword.Deathtouch), play.Player(0).Life), Is.EqualTo((true, 43)));

            CardInstance one = null, two = null, three = null;
            play = After(Real("Skullsnatcher"), "B", out rat, g => (one, two, three) = (g.Put(1, Forest, ZoneType.Graveyard), g.Put(1, Bear, ZoneType.Graveyard), g.Put(1, Named("Third", 1, 1), ZoneType.Graveyard)));
            Hit(play, rat, "Forest", "Bear");
            Assert.That((one.Zone, two.Zone, three.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Graveyard)));

            play = After(Real("Dokuchi Silencer"), "BC", out rat, g => { EmptyHand(g, 0); (one, two) = (g.Put(1, Named("Guard", 5, 5)), g.Put(0, Named("Fodder", 1, 1), ZoneType.Hand)); one.IsTapped = true; });
            Hit(play, rat, "Yes", "Fodder", "Guard");
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));

            play = After(Real("Moonsnare Specialist"), "UCC", out rat, g => (one = g.Put(1, Named("Target", 5, 5))).IsTapped = true);
            Hit(play, rat);
            Assert.That(one.Zone, Is.EqualTo(ZoneType.Hand));

            play = After(Real("Spring-Leaf Avenger"), "GCCC", out rat, g => (one, two) = (g.Put(0, Spell("instant"), ZoneType.Graveyard), g.Put(0, Forest, ZoneType.Graveyard)));
            Hit(play, rat);
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand)));

            play = After(Real("Biting-Palm Ninja"), "BCC", out rat, g => { EmptyHand(g, 1); (one, two) = (g.Put(1, Forest, ZoneType.Hand), g.Put(1, Bear, ZoneType.Hand)); });
            Assert.That(rat.GetCounters("menace"), Is.EqualTo(1));
            Hit(play, rat, "Yes", "Bear");
            Assert.That((rat.GetCounters("menace"), one.Zone, two.Zone), Is.EqualTo((0, ZoneType.Hand, ZoneType.Exile)));

            play = After(Real("Kappa Tech-Wrecker"), "GC", out rat, g => one = g.Put(1, Artifact("Ring")));
            Hit(play, rat, "Yes", "Ring");
            Assert.That((rat.GetCounters("deathtouch"), one.Zone), Is.EqualTo((0, ZoneType.Exile)));

            play = After(Real("Okiba-Gang Shinobi"), "BCCC", out rat, g => FillHand(g, 1, 3));
            Hit(play, rat);
            Assert.That(play.Player(1).Hand.Count, Is.EqualTo(1));

            play = After(Real("Yuffie, Materia Hunter"), "RC", out rat, g => one = g.Put(1, Spell("equipment")));
            Assert.That((one.ControllerId, one.AttachedToId), Is.EqualTo((0, (int?)rat.InstanceId)));
        }

        [Test]
        public void MoreSpellsAsThoughTheyHadFlash()
        {
            var cards = new[]
            {
                (Card: Real("Gandalf, Friend of the Shire"), Kinds: "instant,sorcery"), (Card: Two("Whirlwing Stormbrood"), Kinds: "instant,sorcery"),
                (Card: Real("Raff Capashen, Ship's Mage"), Kinds: "artifact,equipment,instant"), (Card: Real("Renari, Merchant of Marvels"), Kinds: "artifact,equipment,instant"),
                (Card: Real("Mai and Zuko"), Kinds: "artifact,equipment,instant"), (Card: Real("Singer of Swift Rivers"), Kinds: "instant"),
            };
            foreach (var (card, kinds) in cards)
            {
                var game = new TestGame(2).Main(1);
                game.Put(0, card);
                game.Pass();
                Assert.That(Castable(game, 0), Is.EqualTo(kinds), card.Name);
                // Merfolk, Dragons, Allies and legends
                foreach (var (type, wanted) in new[] { ("Creature \u2014 Merfolk", "Singer"), ("Creature \u2014 Dragon", "Whirlwing Renari"), ("Creature \u2014 Ally", "Mai"), ("Legendary Creature \u2014 Elf", "Raff"), ("Enchantment \u2014 Saga", "Raff") })
                {
                    game.GiveMana(0, "G");
                    var spell = game.Put(0, Sized("{G}", type), ZoneType.Hand);
                    var isPossible = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == spell.InstanceId);
                    Assert.That(isPossible, Is.EqualTo(wanted.Contains(card.Name.Split(',', ' ')[0])), card.Name + " and " + type);
                }
            }

            var turn = new TestGame(2).Main(1);
            Spend(turn, turn.Put(0, Real("Winding Canyons")), "flash", "CC");
            turn.Pass();
            Assert.That(Castable(turn, 0), Is.EqualTo("creature,red creature,instant,sliver"));
        }

        [Test]
        public void ASavageSummoningHelpsOneCreature()
        {
            var game = new TestGame(2).Main(1);
            Play(game, 0, Real("Savage Summoning"), "G");
            Finish(game);
            var ring = game.Put(0, Artifact("Ring"), ZoneType.Hand);
            var (first, second) = (game.Put(0, Named("First", 2, 2), ZoneType.Hand), game.Put(0, Named("Second", 2, 2), ZoneType.Hand));
            game.GiveMana(0, "GGG");
            HandOver(game, 0);
            var casts = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Select(c => c.CardId).ToList();
            Assert.That((casts.Contains(first.InstanceId), casts.Contains(ring.InstanceId)), Is.EqualTo((true, false)));
            game.Submit(new CastSpell(0, first.InstanceId));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == second.InstanceId), Is.False);
            Play(game, 1, TestCards.Counterspell, "UU", On(first));
            Finish(game);
            Assert.That((first.Zone, Counters(first)), Is.EqualTo((ZoneType.Battlefield, 1)));

            game = new TestGame(2).Main();
            var summoning = Play(game, 0, Real("Savage Summoning"), "G");
            Play(game, 1, TestCards.Counterspell, "UU", On(summoning));
            Finish(game);
            Assert.That((CanCounter(game, "sorcery"), CanCounter(game, "creature"), CanCounter(game, "creature")), Is.EqualTo((true, false, true)));
        }

        [Test]
        public void MoreSpellsThatCannotBeCountered()
        {
            var cards = new[]
            {
                (Card: Real("Root Sliver"), Kinds: "sliver"), (Card: Real("Sphinx of the Final Word"), Kinds: "instant,sorcery"), (Card: Real("Taigam, Ojutai Master"), Kinds: "instant,sorcery"),
            };
            var wrong = cards.SelectMany(c => AllKinds.Append("sliver").Where(kind =>
            {
                var game = new TestGame(2).Main();
                game.Put(0, c.Card);
                return CanCounter(game, kind) == c.Kinds.Split(',').Contains(kind);
            }).Select(kind => c.Card.Name + ": " + kind));
            Assert.That(string.Join("; ", wrong), Is.Empty);

            var taigam = new TestGame(2).Main();
            taigam.Put(0, Real("Taigam, Ojutai Master"));
            var dragon = Play(taigam, 0, Sized("{G}", "Creature \u2014 Dragon"), "G");
            Play(taigam, 1, TestCards.Counterspell, "UU", On(dragon));
            Finish(taigam);
            Assert.That(dragon.Zone, Is.EqualTo(ZoneType.Battlefield));

            // Slivers of everybody
            var slivers = new TestGame(2).Main();
            slivers.Put(1, Real("Root Sliver"));
            Assert.That(CanCounter(slivers, "sliver"), Is.False);
        }

        [Test]
        public void DamageThatCannotBePrevented()
        {
            foreach (var card in new[] { "Insult", "Pyrewood Gearhulk", "Fear, Fire, Foes!" })
            {
                var game = new TestGame(2).Main();
                var (one, two) = (game.Put(1, Named("One", 5, 5)), game.Put(1, Named("Two", 5, 5)));
                game.Put(1, MockDecks.Card("Shelter", "{G}", "Enchantment", "Prevent all damage that would be dealt to creatures you control."));
                Play(game, 0, Instant("This spell deals 1 damage to target creature."), "G", On(two));
                Finish(game);
                Assert.That(two.DamageMarked, Is.EqualTo(0), "It is prevented.");
                if (card == "Insult") Play(game, 0, Two("Insult"), "RCC");
                else if (card[0] == 'P') Play(game, 0, Real("Pyrewood Gearhulk"), "RRGGCC");
                else Play(game, 0, game.Put(0, Real("Fear, Fire, Foes!"), ZoneType.Hand), "RCCC", null, 3, On(one));
                Finish(game);
                Assert.That((one.DamageMarked, two.DamageMarked), Is.EqualTo(card[0] == 'F' ? (3, 1) : (0, 0)), card);
                Play(game, 0, Instant("This spell deals 1 damage to target creature."), "G", On(two));
                Finish(game);
                Assert.That(two.DamageMarked, Is.EqualTo(card[0] == 'P' ? 1 : 2), card);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Play(game, 0, Instant("This spell deals 1 damage to target creature."), "G", On(two));
                Finish(game);
                Assert.That(two.DamageMarked, Is.EqualTo(0), "Only this turn.");
            }

            // Injury from the graveyard
            var later = new TestGame(2).Main();
            var victim = later.Put(1, Bear);
            PlayFace(later, 0, later.Put(0, Two("Insult"), ZoneType.Graveyard), 1, "RCC", null, null, On(victim), At(1));
            Finish(later);
            Assert.That((victim.Zone, later.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 38)));
        }

        [Test]
        public void MoreLandsAndAurasThatGiveMoreMana()
        {
            foreach (var (name, expected) in new[] { ("Dictate of Karametra", "GG,GG,CC"), ("Zhur-Taa Ancient", "GG,GG,CC"), ("Lavaleaper", "GG,GG,C") })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real(name));
                var lands = new[] { game.Put(0, Forest), game.Put(1, Forest), game.Put(0, MockDecks.Card("Waste", "", "Land", "{T}: Add {C}.")) };
                Assert.That(string.Join(",", lands.Select(c => ManaFrom(game, c))), Is.EqualTo(expected), name);
            }
            foreach (var (name, mana) in new[] { ("Trace of Abundance", "RG"), ("Buried in the Garden", "GWCC") })
            {
                var game = new TestGame(2).Main();
                var (land, ring) = (game.Put(0, Forest), game.Put(1, Artifact("Ring")));
                Play(game, 0, Real(name), mana, On(land));
                Finish(game, "Ring");
                Assert.That((ManaFrom(game, land, "Blue", "{U}"), land.HasKeyword(Keyword.Shroud), ring.Zone), Is.EqualTo(("UG", name[0] == 'T', name[0] == 'T' ? ZoneType.Battlefield : ZoneType.Exile)), name);
            }
        }

        [Test]
        public void MorePlayersWhoSeeTheTopOfALibrary()
        {
            string Views(TestGame game) => string.Join(";", game.State.TopCardViews.Select(v => v.PlayerId + " by " + (v.ViewerId?.ToString() ?? "all")));
            foreach (var name in new[] { "Verge Rangers", "Summoning Materia", "Vivien, Monsters' Advocate", "Elsha of the Infinite", "Falco Spara, Pactweaver", "Into the Pit", "Errant and Giada", "Nalia de'Arnise", "Radha, Heart of Keld", "Iron Lad, Diverging Destiny" })
            {
                var game = new TestGame(3).Main();
                game.Put(1, Real(name));
                Assert.That(Views(game), Is.EqualTo("1 by 1"), name);
            }
            foreach (var name in new[] { "Future Sight", "Melek, Izzet Paragon", "Vampire Nocturnus", "Garruk's Horde" })
            {
                var game = new TestGame(3).Main();
                game.Put(1, Real(name));
                Assert.That(Views(game), Is.EqualTo("1 by all"), name);
            }

            // Ranger Class at level 3
            var ranger = new TestGame(2).Main();
            var card = ranger.Put(0, Real("Ranger Class"));
            Spend(ranger, card, "Level 2", "GC");
            Assert.That(Views(ranger), Is.Empty);
            Spend(ranger, card, "Level 3", "GCCC");
            Assert.That(Views(ranger), Is.EqualTo("0 by 0"));

            // The Belligerent, for the turn in which it attacks
            var ship = new TestGame(2).Main();
            var vehicle = ship.Put(0, Real("The Belligerent"));
            ship.Put(0, Named("Pilot", 3, 3));
            Spend(ship, vehicle, "Crew", "");
            Assert.That(Views(ship), Is.Empty);
            ship.Attack((vehicle, At(1)));
            Finish(ship);
            Assert.That((Views(ship), Tokens(ship, 0, "Treasure")), Is.EqualTo(("0 by 0", 1)));
            ship.AdvanceTo(TurnStep.PostcombatMain);
            var land = ship.PutOnTop(0, Forest);
            ship.Submit(new PlayLand(0, land.InstanceId));
            ship.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(Views(ship), Is.Empty);
        }

        [Test]
        public void VampiresBelowABlackCard()
        {
            var game = new TestGame(2).Main();
            var (lord, vampire) = (game.Put(0, Real("Vampire Nocturnus")), game.Put(0, Named("Bat", 1, 1, "Vampire")));
            game.PutOnTop(0, Forest);
            Assert.That((lord.Power, vampire.Power, vampire.HasKeyword(Keyword.Flying)), Is.EqualTo((3, 1, false)));
            game.PutOnTop(0, MockDecks.Creature("Imp", "{B}", "Imp", 1, 1));
            Assert.That((lord.Power, lord.Toughness, vampire.Power, vampire.Toughness, vampire.HasKeyword(Keyword.Flying)), Is.EqualTo((5, 4, 3, 2, true)));
        }

        [Test]
        public void CardsPutOntoTheBattlefieldEnterAsUsual()
        {
            // Green Sun's Twilight
            foreach (var x in new[] { 4, 5 })
            {
                var game = new TestGame(2).Main();
                for (var i = 0; i < 3; i++) game.PutOnTop(0, Artifact("Ring"));
                var hydra = game.PutOnTop(0, Creature(1, 1, "This creature enters with two +1/+1 counters on it."));
                var land = game.PutOnTop(0, MockDecks.Card("Slow Land", "", "Land", "This land enters tapped.\n{T}: Add {C}."));
                Play(game, 0, game.Put(0, Real("Green Sun's Twilight"), ZoneType.Hand), "G" + new string('C', x), null, x);
                Finish(game, hydra.Name, "Slow Land", "battlefield", "Yes");
                Assert.That((hydra.Zone, land.Zone, Counters(hydra), land.IsTapped), Is.EqualTo(x == 5 ? (ZoneType.Battlefield, ZoneType.Battlefield, 2, true) : (ZoneType.Hand, ZoneType.Hand, 0, false)));
            }

            // Empty the Laboratory
            var zombies = new TestGame(2).Main();
            var old = new[] { zombies.Put(0, Named("One", 1, 1, "Zombie")), zombies.Put(0, Named("Two", 1, 1, "Zombie")) };
            var (other, deep) = (zombies.PutOnTop(0, Named("Third", 1, 1, "Zombie")), zombies.PutOnTop(0, Named("Giant", 7, 7)));
            var fresh = zombies.PutOnTop(0, TestCards.WithStats(MockDecks.Card("Fresh", "{B}", "Creature \u2014 Zombie", "This creature enters with a +1/+1 counter on it.\nWhen this creature enters, you gain 1 life."), "1", "1"));
            Play(zombies, 0, zombies.Put(0, Real("Empty the Laboratory"), ZoneType.Hand), "UUCC", null, 2);
            Finish(zombies, "One", "Two");
            Assert.That((old.All(z => z.Zone == ZoneType.Graveyard), fresh.Zone, other.Zone, deep.Zone, Counters(fresh), zombies.Player(0).Life),
                Is.EqualTo((true, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Library, 1, 41)));
        }

        [Test]
        public void MoreDoorsThatAreUnlockedLater()
        {
            foreach (var card in new[] { Two("Defiled Crypt"), Two("Polluted Cistern"), Two("Greenhouse"), Two("Roaring Furnace"), Two("Restricted Office"), Two("Cramped Vents"), Two("Central Elevator"), Two("Moldering Gym"), Two("Derelict Attic"),
                Two("Meat Locker"), Two("Surgical Suite"), Two("Glassworks"), Two("Experimental Lab") })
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
        public void WhatHappensAsADoorOpens()
        {
            // Restricted Office and Lecture Hall
            var game = new TestGame(2).Main();
            var (small, large) = (game.Put(0, Named("Small", 2, 9)), game.Put(1, Named("Large", 3, 1)));
            var room = Second(game, 0, Two("Restricted Office"), "UUCCCCC");
            Finish(game);
            Assert.That((small.HasKeyword(Keyword.Hexproof), room.HasKeyword(Keyword.Hexproof), large.Zone), Is.EqualTo((true, false, ZoneType.Battlefield)));
            Spend(game, room, "Unlock", "WWCC");
            Assert.That((small.Zone, large.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));

            // Defiled Crypt and Cadaver Lab: the creature leaves the graveyard after the first door is open.
            game = new TestGame(2).Main();
            var dead = game.Put(0, Bear, ZoneType.Graveyard);
            room = Play(game, 0, Two("Defiled Crypt"), "BCCC");
            Finish(game);
            Spend(game, room, "Unlock", "B", null, "Bear");
            Assert.That((dead.Zone, Tokens(game, 0, "Horror")), Is.EqualTo((ZoneType.Hand, 1)));
            Effects(game).MoveCards(new[] { game.Put(0, Forest, ZoneType.Graveyard).InstanceId }, ZoneType.Exile);
            Finish(game);
            Assert.That(Tokens(game, 0, "Horror"), Is.EqualTo(1), "Only once each turn.");

            // Polluted Cistern and Dim Oubliette
            game = new TestGame(2).Main();
            room = Play(game, 0, Two("Polluted Cistern"), "BC");
            Finish(game);
            foreach (var card in new[] { Sized("{1}", "Artifact Creature \u2014 Golem"), Forest, Forest }) game.PutOnTop(0, card);
            Spend(game, room, "Unlock", "BCCCC", null, "Thing");
            Assert.That((game.Player(1).Life, game.Named(0, "Thing").Count), Is.EqualTo((37, 1)), "An artifact, a creature and lands.");

            // Roaring Furnace and Steaming Sauna
            game = new TestGame(2).Main();
            FillHand(game, 0, 4);
            large = game.Put(1, Named("Large", 9, 9));
            room = Second(game, 0, Two("Roaring Furnace"), "UUCCC");
            Finish(game);
            Spend(game, room, "Unlock", "RC", null, "Large");
            Assert.That((large.DamageMarked, game.Player(0).Hand.Count), Is.EqualTo((4, 4)));

            // Cramped Vents and Access Maze
            game = new TestGame(2).Main();
            large = game.Put(1, Named("Large", 4, 4));
            room = Second(game, 0, Two("Cramped Vents"), "BBCCCCC");
            Finish(game);
            Spend(game, room, "Unlock", "BCCC", null, "Large");
            Assert.That((large.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 42)));

            // Central Elevator does not find a Room that you have.
            game = new TestGame(2).Main();
            foreach (var card in new[] { Two("Central Elevator"), Two("Meat Locker") }) game.PutOnTop(0, card);
            room = Second(game, 0, Two("Central Elevator"), "UCC");
            Finish(game);
            Spend(game, room, "Unlock", "UCCC", null, "Meat Locker");
            Assert.That(game.Player(0).Hand.Any(c => c.Definition.Name.Contains("Meat Locker")), Is.True);

            // Moldering Gym
            game = new TestGame(2).Main();
            room = Second(game, 0, Two("Moldering Gym"), "GCCCCC");
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsFaceDown && Counters(c) == 3), Is.EqualTo(1));
            Spend(game, room, "Unlock", "GCC", null, "Forest");
            Assert.That(game.Named(0, "Forest").Single().IsTapped, Is.True);

            // Derelict Attic
            game = new TestGame(2).Main();
            room = Second(game, 0, Two("Derelict Attic"), "BCCC");
            Finish(game);
            var hand = game.Player(0).Hand.Count;
            Spend(game, room, "Unlock", "BCC");
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((2, 38)));

            // Meat Locker and Drowned Diner
            game = new TestGame(2).Main();
            large = game.Put(1, Named("Large", 4, 4));
            hand = game.Player(0).Hand.Count;
            room = Second(game, 0, Two("Meat Locker"), "UUCCC");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
            Spend(game, room, "Unlock", "UCC", null, "Large");
            Assert.That((large.IsTapped, large.GetCounters("stun")), Is.EqualTo((true, 2)));

            // Surgical Suite and Hospital Room
            game = new TestGame(2).Main();
            dead = game.Put(0, Sized("{2}{G}", "Creature \u2014 Elf"), ZoneType.Graveyard);
            game.Put(0, Sized("{3}{G}", "Creature \u2014 Elf"), ZoneType.Graveyard);
            room = Second(game, 0, Two("Surgical Suite"), "WCCC");
            Finish(game);
            Spend(game, room, "Unlock", "WC");
            Assert.That((dead.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Battlefield, 1)));

            // Glassworks and Shattered Yard
            game = new TestGame(2).Main();
            large = game.Put(1, Named("Large", 5, 5));
            room = Second(game, 0, Two("Glassworks"), "RCCCC");
            Finish(game);
            Spend(game, room, "Unlock", "RCC", null, "Large");
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(large.DamageMarked, Is.EqualTo(4));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(39));

            // Experimental Lab
            game = new TestGame(2).Main();
            room = Second(game, 0, Two("Experimental Lab"), "GCC");
            Finish(game);
            Spend(game, room, "Unlock", "GCCC");
            var hidden = game.Player(0).Battlefield.Single(c => c.IsFaceDown);
            Assert.That((Counters(hidden), hidden.HasKeyword(Keyword.Trample)), Is.EqualTo((2, true)));

            // Greenhouse and Rickety Gazebo
            game = new TestGame(2).Main();
            foreach (var card in new[] { Forest, Bear, Spell("instant"), Artifact("Ring") }) game.PutOnTop(0, card);
            hand = game.Player(0).Hand.Count;
            room = Second(game, 0, Two("Greenhouse"), "GCCC");
            Finish(game, "Ring", "Bear");
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count), Is.EqualTo((2, 2)));
            Spend(game, room, "Unlock", "GCC");
            var waste = game.Put(0, MockDecks.Card("Waste", "", "Land", ""));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Count(t => t.CardId == waste.InstanceId), Is.EqualTo(5), "One for each color.");
        }

        [Test]
        public void CounterspellsOfLessPlayedCards()
        {
            var bird = Sized("{U}", "Creature \u2014 Bird");
            string Use(CardDefinition source, string text, string mana, CardDefinition spell, string left = "", bool isFromHand = false, int extra = 0)
            {
                var game = new TestGame(2).Main();
                var card = game.Put(1, source, isFromHand ? ZoneType.Hand : ZoneType.Battlefield);
                if (extra > 0) Effects(game).AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, extra);
                var cast = Play(game, 0, spell, "WUBRGWUBRG");
                game.Player(0).ManaPool.Clear();
                game.GiveMana(0, left);
                game.GiveMana(1, mana);
                HandOver(game, 1);
                var index = card.Effective.Activated.ToList().FindIndex(a => a.Text.Contains(text));
                if (!game.Engine.SubmitAction(new ActivateAbility(1, card.InstanceId, index, new[] { On(cast) })).IsAccepted) return "illegal";
                Finish(game, "Pay", "Yes");
                Assert.That(card.Zone, Is.EqualTo(ZoneType.Graveyard), "That is the cost.");
                return cast.Zone == ZoneType.Graveyard && game.Player(0).Life <= 40 ? "countered" : "resolved";
            }
            var results = new[]
            {
                "familiar, 0 left: " + Use(Real("Judge's Familiar"), "Counter", "", Spell("sorcery")),
                "familiar, 1 left: " + Use(Real("Judge's Familiar"), "Counter", "", Spell("instant"), "C"),
                "familiar, creature: " + Use(Real("Judge's Familiar"), "Counter", "", bird),
                "wanderer 3, 2 left: " + Use(Real("Mausoleum Wanderer"), "Counter", "", Spell("sorcery"), "CC", false, 2),
                "wanderer 3, 3 left: " + Use(Real("Mausoleum Wanderer"), "Counter", "", Spell("sorcery"), "CCC", false, 2),
                "unit, 2 left: " + Use(Real("Diversion Unit"), "Counter", "U", Spell("sorcery"), "CC"),
                "unit, 3 left: " + Use(Real("Diversion Unit"), "Counter", "U", Spell("sorcery"), "CCC"),
                "crab, 2 left: " + Use(Real("Mirrorshell Crab"), "Counter", "UCC", bird, "CC", true),
                "crab, 3 left: " + Use(Real("Mirrorshell Crab"), "Counter", "UCC", bird, "CCC", true),
                "gale, bird: " + Answered(Real("Glorious Gale"), "UC", bird), "gale, artifact: " + Answered(Real("Glorious Gale"), "UC", Sized("{2}")),
                "capture: " + Answered(Real("Essence Capture"), "UU", bird), "capture, artifact: " + Answered(Real("Essence Capture"), "UU", Sized("{2}")),
                "flux: " + Answered(Real("Counterflux"), "UUR", bird),
                "defabricate, creature: " + Answered(Real("Defabricate"), "UC", bird, "", new[] { 0 }),
                "snare, 2: " + Answered(Real("Spell Snare"), "U", Sized("{2}")), "snare, 1: " + Answered(Real("Spell Snare"), "U", bird), "snare, 3: " + Answered(Real("Spell Snare"), "U", Sized("{3}")),
                "guttural, blue: " + Answered(Real("Guttural Response"), "R", Instant("You gain 5 life.", "{U}")), "guttural, green: " + Answered(Real("Guttural Response"), "R", Spell("instant")),
                "guttural, sorcery: " + Answered(Real("Guttural Response"), "R", Sorcery("You gain 5 life.", "{U}")),
                "gate, creature: " + Answered(Real("Bar the Gate"), "UCC", bird), "gate, planeswalker: " + Answered(Real("Bar the Gate"), "UCC", Planeswalker(3, "+1: You gain 2 life.")), "gate, artifact: " + Answered(Real("Bar the Gate"), "UCC", Sized("{2}")),
            };
            Assert.That(string.Join("\n", results), Is.EqualTo(string.Join("\n",
                "familiar, 0 left: countered", "familiar, 1 left: resolved", "familiar, creature: illegal", "wanderer 3, 2 left: countered", "wanderer 3, 3 left: resolved", "unit, 2 left: countered", "unit, 3 left: resolved",
                "crab, 2 left: countered", "crab, 3 left: resolved", "gale, bird: countered", "gale, artifact: illegal", "capture: countered", "capture, artifact: illegal", "flux: countered",
                "defabricate, creature: illegal", "snare, 2: countered", "snare, 1: illegal", "snare, 3: illegal", "guttural, blue: countered", "guttural, green: illegal", "guttural, sorcery: illegal",
                "gate, creature: countered", "gate, planeswalker: countered", "gate, artifact: illegal")));
        }

        [Test]
        public void WhatCounterspellsDoBesides()
        {
            // Defabricate exiles the spell, or counters an ability.
            var game = new TestGame(2).Main();
            var ring = Play(game, 0, Artifact("Ring"), "C");
            PlayModes(game, 1, Real("Defabricate"), "UC", new[] { 0 }, On(ring));
            Finish(game);
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Exile));
            game.Put(0, Creature(1, 1, "{G}: You gain 5 life."));
            foreach (var isTriggered in new[] { false, true })
            {
                if (isTriggered) Play(game, 0, Creature(1, 1, "When this creature enters, you gain 5 life."), "G");
                else
                {
                    game.GiveMana(0, "G");
                    game.Use(0, game.Player(0).Battlefield.Last(), "gain 5");
                }
                while (game.State.Stack.Last().Kind == StackItemKind.Spell) game.PassAround();
                PlayModes(game, 1, Real("Defabricate"), "UC", new[] { 1 }, GameTarget.Ability(game.State.Stack.Last().Id));
                Finish(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(40));
            }

            // Glorious Gale and a legend, Essence Capture, Bar the Gate
            var legend = Play(game, 0, Legend("Hero"), "G");
            var bear = game.Put(1, Bear);
            Play(game, 1, Real("Glorious Gale"), "UC", On(legend));
            Finish(game, "Bear");
            Assert.That((legend.Zone, game.Player(1).RingBearer == bear), Is.EqualTo((ZoneType.Graveyard, true)));
            var spell = Play(game, 0, Named("Wolf", 2, 2), "G");
            Play(game, 1, Real("Essence Capture"), "UU", On(spell), On(bear));
            Finish(game);
            Assert.That((spell.Zone, Counters(bear)), Is.EqualTo((ZoneType.Graveyard, 1)));
            spell = Play(game, 0, Named("Wolf", 2, 2), "G");
            var hand = game.Player(1).Hand.Count;
            Play(game, 1, Real("Bar the Gate"), "UCC", On(spell));
            Finish(game, "Phandelver");
            Assert.That((spell.Zone, game.Player(1).CommandZone.Any(c => c.Effective.HasType("Dungeon"))), Is.EqualTo((ZoneType.Graveyard, true)));

            // Turn Aside and Keep Safe answer only what aims at your things.
            foreach (var name in new[] { "Turn Aside", "Keep Safe" })
            {
                foreach (var isOwn in new[] { true, false })
                {
                    game = new TestGame(2).Main();
                    var mine = game.Put(isOwn ? 1 : 0, Bear);
                    var bolt = Play(game, 0, Instant("Destroy target creature."), "G", On(mine));
                    var counter = game.Put(1, Real(name), ZoneType.Hand);
                    game.GiveMana(1, "UC");
                    HandOver(game, 1);
                    Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(c => c.CardId == counter.InstanceId), Is.EqualTo(isOwn), name);
                    if (!isOwn) continue;
                    hand = game.Player(1).Hand.Count;
                    game.Submit(new CastSpell(1, counter.InstanceId, 0, new[] { On(bolt) }));
                    Finish(game);
                    Assert.That((mine.Zone, game.Player(1).Hand.Count - hand), Is.EqualTo((ZoneType.Battlefield, name[0] == 'K' ? 0 : -1)), name);
                }
            }

            // Overloaded Counterflux
            game = new TestGame(2).Main();
            var (first, second) = (Play(game, 0, Spell("instant"), "G"), Play(game, 0, Spell("instant"), "G"));
            var own = Play(game, 1, Spell("instant"), "G");
            Play(game, 1, game.Put(1, Real("Counterflux"), ZoneType.Hand), "UURC", "Overload");
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40, 45)));

            // Adric counters a triggered ability.
            game = new TestGame(2).Main();
            var adric = game.Put(1, Real("Adric, Mathematical Genius"));
            Play(game, 0, Creature(1, 1, "When this creature enters, you gain 5 life."), "G");
            game.PassAround();
            Spend(game, adric, "Counter", "UC", GameTarget.Ability(game.State.Stack.Last().Id));
            Assert.That((game.Player(0).Life, adric.Zone), Is.EqualTo((40, ZoneType.Graveyard)));

            // A crab in the hand counters an ability, too.
            game = new TestGame(2).Main();
            var crab = game.Put(1, Real("Mirrorshell Crab"), ZoneType.Hand);
            Play(game, 0, Creature(1, 1, "When this creature enters, you gain 5 life."), "G");
            game.PassAround();
            Spend(game, crab, "Counter", "UCC", GameTarget.Ability(game.State.Stack.Last().Id));
            Assert.That((game.Player(0).Life, crab.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void AFlockOfHungryTyranids()
        {
            foreach (var (name, mana, power) in new[] { ("Aberrant", "GC", 0), ("Zoanthrope", "UR", 0), ("Mawloc", "RG", 2), ("Exocrine", "RCC", 2), ("Hormagaunt Horde", "G", 1) })
            {
                foreach (var x in new[] { 4, 5 })
                {
                    var game = new TestGame(2).Main();
                    var hand = game.Player(0).Hand.Count;
                    var card = Play(game, 0, game.Put(0, Real(name), ZoneType.Hand), mana + new string('C', x), null, x);
                    Finish(game);
                    Assert.That((card.Zone, Counters(card), card.Power, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Battlefield, x, power + x, x == 5 ? 1 : 0)), name);
                }
            }
        }

        [Test]
        public void MoreWerewolvesTurnBackAfterTwoSpells()
        {
            foreach (var name in new[] { "Duskwatch Recruiter", "Scorned Villager", "Mayor of Avabruck", "Huntmaster of the Fells", "Kruin Outlaw" })
            {
                foreach (var isOnePlayer in new[] { true, false })
                {
                    var game = new TestGame(2).Main();
                    var wolf = game.Put(0, Two(name));
                    game.AdvanceTo(TurnStep.Upkeep, 1);
                    Finish(game);
                    Assert.That(wolf.Name, Is.EqualTo(wolf.Definition.CardFaces[1].Name), "Nobody cast a spell.");
                    CastFree(game, 1);
                    CastFree(game, isOnePlayer ? 1 : 0);
                    Finish(game);
                    game.AdvanceTo(TurnStep.Upkeep, 0);
                    Finish(game);
                    Assert.That(wolf.Name, Is.EqualTo(wolf.Definition.CardFaces[isOnePlayer ? 0 : 1].Name), name);
                }
            }
        }

        [Test]
        public void MoreSiegesThatAreDefeated()
        {
            foreach (var (name, back) in new[] { ("Invasion of Fiora", "Marchesa, Resolute Monarch"), ("Invasion of Theros", "Ephara, Ever-Sheltering"), ("Invasion of Tarkir", "Defiant Thundermaw"), ("Invasion of Kaldheim", "Pyre of the World Tree"),
                ("Invasion of Shandalar", "Leyline Surge"), ("Invasion of Gobakhan", "Lightshield Array"), ("Invasion of Segovia", "Caetus, Sea Tyrant of Segovia"), ("Invasion of Tolvada", "The Broken Sky") })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Bear, ZoneType.Graveyard);
                var siege = Play(game, 0, Two(name), "WWUUBBRRGGCCCC");
                Finish(game);
                Assert.That((siege.Zone, siege.ProtectorId), Is.EqualTo((ZoneType.Battlefield, (int?)1)), name);
                Effects(game).DealDamage(game.Put(0, Named("Hero", 1, 1)).InstanceId, On(siege), siege.GetCounters("defense"));
                Finish(game, "Cast", "Yes");
                Assert.That((siege.Zone, siege.Name, siege.ControllerId), Is.EqualTo((ZoneType.Battlefield, back, 0)), name);
            }
        }

        [Test]
        public void TheOtherSidesOfSieges()
        {
            // Marchesa, Resolute Monarch
            var game = new TestGame(2).Main();
            var marchesa = Turned(game, 0, Two("Invasion of Fiora"));
            var walker = game.Put(1, Planeswalker(4, "+1: You gain 2 life."));
            game.Attack((marchesa, At(1)));
            Finish(game, walker.Name);
            Assert.That(walker.Zone, Is.EqualTo(ZoneType.Graveyard));
            foreach (var isHurt in new[] { false, true })
            {
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                if (isHurt)
                {
                    game.Fight(game.Put(1, Named("Pest", 1, 1)), At(0));
                    game.PassAround();
                }
                var (hand, life) = (game.Player(0).Hand.Count, game.Player(0).Life);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game);
                Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life - life), Is.EqualTo(isHurt ? (0, 0) : (1, -1)));
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
            }

            // Defiant Thundermaw
            game = new TestGame(2).Main();
            var maw = Turned(game, 0, Two("Invasion of Tarkir"));
            var small = game.Put(0, Named("Whelp", 1, 1, "Dragon"));
            game.Attack((maw, At(1)), (small, At(1)));
            Finish(game, "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(36));

            // Caetus, Sea Tyrant of Segovia
            game = new TestGame(2).Main();
            Turned(game, 0, Two("Invasion of Segovia"));
            var helpers = Enumerable.Range(0, 5).Select(i => game.Put(0, Named("Helper" + i, 1, 1))).ToList();
            var ring = game.Put(0, Artifact("Ring", 2), ZoneType.Hand);
            game.Submit(new CastSpell(0, ring.InstanceId));
            Finish(game);
            Assert.That((ring.Zone, game.Player(0).Battlefield.Count(c => c.IsTapped)), Is.EqualTo((ZoneType.Battlefield, 2)));
            var creature = game.Put(0, Bear, ZoneType.Hand);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == creature.InstanceId), Is.False, "Only noncreature spells.");
            foreach (var helper in helpers) helper.IsTapped = true;
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "Helper0", "Helper1", "Helper2", "Helper3");
            Assert.That(helpers.Count(h => !h.IsTapped), Is.EqualTo(4));

            // Leyline Surge and The Broken Sky
            game = new TestGame(2).Main();
            Turned(game, 0, Two("Invasion of Shandalar"));
            Turned(game, 0, Two("Invasion of Tolvada"));
            EmptyHand(game, 0);
            var giant = game.Put(0, Named("Giant", 9, 9), ZoneType.Hand);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            var spirit = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((spirit.Power, spirit.HasKeyword(Keyword.Lifelink), spirit.HasKeyword(Keyword.Flying)), Is.EqualTo((2, true, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Giant", "Yes");
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ShrinesInTheAirTemples()
        {
            var shrine = MockDecks.Card("Altar", "{G}", "Enchantment \u2014 Shrine", "");
            foreach (var name in new[] { "Southern Air Temple", "Northern Air Temple", "Crescent Island Temple" })
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                game.Put(0, shrine);
                Play(game, 0, Real(name), "WBRCCC");
                Finish(game);
                string State() => Counters(bear) + "," + string.Join(",", game.State.Players.Select(p => p.Life)) + "," + Tokens(game, 0, "Monk");
                Assert.That(State(), Is.EqualTo(name[0] == 'S' ? "2,40,40,0" : name[0] == 'N' ? "0,42,38,0" : "0,40,40,2"), name);
                Play(game, 0, shrine, "G");
                Finish(game);
                Assert.That(State(), Is.EqualTo(name[0] == 'S' ? "3,40,40,0" : name[0] == 'N' ? "0,43,37,0" : "0,40,40,3"), name);
            }
        }

        /// <summary>The spell of a creature that enters prepared.</summary>
        private static CardInstance Prepared(TestGame game, CardInstance creature, string mana, int? x = null, params GameTarget[] targets)
        {
            Assert.That(FindPrepared(game, creature), Is.Not.Null, creature.Name + " is prepared.");
            return PlayFace(game, creature.ControllerId, FindPrepared(game, creature), 1, mana, null, x, targets);
        }

        private static System.Collections.Generic.List<CardInstance> InZone(TestGame game, string name, ZoneType zone) => game.Player(0).GetZone(zone).Where(c => c.Name == name).ToList();

        [Test]
        public void TheSecondHalvesOfLessPlayedCards()
        {
            // Flush Out: without a card in the hand nothing is drawn.
            foreach (var cards in new[] { 0, 2 })
            {
                var game = new TestGame(2).Main();
                FillHand(game, 0, cards);
                Second(game, 0, Two("Stormshriek Feral"), "RC");
                Finish(game);
                Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count, game.Player(0).Library.Any(c => c.Name == "Stormshriek Feral")), Is.EqualTo((cards == 0 ? 0 : 3, cards == 0 ? 0 : 1, true)));
            }

            // Roost Seek, Wild Idea, Silvan Rally, Bind Spirit
            {
                var game = new TestGame(2).Main();
                foreach (var card in new[] { Spell("instant"), Bear }) game.PutOnTop(0, card);
                EmptyHand(game, 0);
                Second(game, 0, Two("Sagu Wildling"), "G");
                Finish(game, "Forest");
                Assert.That(string.Join(",", game.Player(0).Hand.Select(c => c.Name)), Is.EqualTo("Forest"));
                EmptyHand(game, 0);
                var sanar = Play(game, 0, Two("Sanar, Unfinished Genius"), "UR");
                Finish(game);
                Prepared(game, sanar, "URCCC");
                Finish(game);
                Assert.That((game.Player(0).Hand.Count, game.Player(0).Hand[0].Effective.HasType("Instant"), FindPrepared(game, sanar) == null), Is.EqualTo((1, true, true)));
                EmptyHand(game, 0);
                foreach (var card in new[] { Named("Dead", 1, 1), Forest, Forest, Forest }) game.PutOnTop(0, card);
                Second(game, 0, Two("Thranduil, Sindarin Liege"), "GUC");
                Finish(game, "Forest");
                Assert.That((InZone(game, "Forest", ZoneType.Hand).Count, InZone(game, "Forest", ZoneType.Graveyard).Count, InZone(game, "Dead", ZoneType.Graveyard).Count), Is.EqualTo((2, 1, 1)));
                Second(game, 0, Two("Ghost Lantern"), "BC", On(InZone(game, "Dead", ZoneType.Graveyard)[0]));
                Finish(game);
                Assert.That(InZone(game, "Dead", ZoneType.Hand).Count, Is.EqualTo(1));
            }

            // Turn Stones: one Pest for each opponent
            {
                var game = new TestGame(3).Main();
                var finder = game.Put(0, Two("Eccentric Pestfinder"));
                CastFree(game, 0);
                Finish(game);
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Assert.That(FindPrepared(game, finder), Is.Not.Null);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                Prepared(game, finder, "BG");
                Finish(game);
                Assert.That(Tokens(game, 0, "Pest"), Is.EqualTo(2));
                Kill(game, game.Player(0).Battlefield.First(c => c.IsToken));
                Assert.That(game.Player(0).Life, Is.EqualTo(42));
            }

            // Easy Pickings, Bear Down, Capsizing Wave, Profane Insight, Steam Clean, Concerted Care, Plant Beans
            {
                var game = new TestGame(3).Main();
                var (own, one, two) = (game.Put(0, Named("Own", 1, 1)), game.Put(1, Named("One", 1, 1)), game.Put(2, Named("Two", 2, 2)));
                Second(game, 0, Two("Glóin the Mighty"), "RCC");
                Finish(game);
                Assert.That((own.Zone, one.Zone, two.DamageMarked), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, 1)));
                var (ring, charm) = (game.Put(1, Artifact("Ring")), game.Put(2, Spell("enchantment")));
                Second(game, 0, Two("Stormkeld Vanguard"), "GC", On(charm));
                Finish(game);
                Second(game, 0, Two("Embereth Shieldbreaker"), "R", On(ring));
                Finish(game);
                Assert.That((ring.Zone, charm.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
                Second(game, 0, Two("Sword Coast Serpent"), "UC", On(two));
                Finish(game);
                Assert.That(two.Zone, Is.EqualTo(ZoneType.Hand));
                var (hand, life) = (game.Player(0).Hand.Count, game.Player(0).Life);
                Second(game, 0, Two("Foulmire Knight"), "BCC");
                Finish(game);
                Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life - life), Is.EqualTo((1, -1)));
                ring = game.Put(1, Artifact("Ring"));
                Second(game, 0, Two("Scalding Viper"), "UC", On(ring));
                Finish(game);
                Assert.That(ring.Zone, Is.EqualTo(ZoneType.Hand));
                Second(game, 0, Two("Bofur, Reliable Guardian"), "WC", On(own));
                Finish(game);
                Kill(game, own);
                Assert.That((own.Zone, own.HasKeyword(Keyword.Hexproof)), Is.EqualTo((ZoneType.Battlefield, true)));
                var wurm = Second(game, 0, Two("Beanstalk Wurm"), "GC");
                Finish(game);
                for (var i = 0; i < 2; i++) game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
                Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Any(), Is.False);
                Play(game, 0, wurm, "GCCCC");
                Finish(game);
                Assert.That(wurm.Zone, Is.EqualTo(ZoneType.Battlefield), "From exile, after its Adventure.");
            }

            // Vandal's Edit, Deep Sight, Ancestral Craving, Pest Friend
            {
                var game = new TestGame(3).Main();
                var mage = game.Put(0, Two("Defacing Duskmage"));
                HandOver(game, 1);
                game.Cast(1, Instant("Draw two cards."), "G");
                Finish(game);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 2);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                var hand = game.Player(0).Hand.Count;
                Prepared(game, mage, "WBC");
                Finish(game);
                Assert.That((string.Join(",", game.State.Players.Select(p => p.Life)), game.Player(0).Hand.Count - hand), Is.EqualTo(("38,38,38", 2)));
                var tam = game.Put(0, Two("Tam, Observant Sequencer"));
                game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
                Finish(game);
                hand = game.Player(0).Hand.Count;
                Prepared(game, tam, "GU");
                Finish(game);
                Assert.That((game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((39, 1)));
                var vampire = game.Put(0, Two("Bloodline Recollector"));
                Kill(game, game.Put(1, Bear), game.Put(1, Bear), game.Put(2, Bear));
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                hand = game.Player(0).Hand.Count;
                Prepared(game, vampire, "B", null, At(0));
                Finish(game);
                Assert.That((game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((36, 3)));
            }
            {
                var game = new TestGame(2).Main();
                var student = Play(game, 0, Two("Lluwen, Exchange Student"), "BGCC");
                Finish(game);
                Prepared(game, student, "B");
                Finish(game);
                var pest = game.Player(0).Battlefield.Single(c => c.IsToken);
                game.Put(0, Bear, ZoneType.Graveyard);
                Spend(game, student, "becomes prepared", "");
                Assert.That((FindPrepared(game, student) != null, game.Player(0).Graveyard.Any(c => c.Name == "Bear")), Is.EqualTo((true, false)));
                pest.SummoningSickness = false;
                game.Attack((pest, At(1)));
                Finish(game);
                Assert.That((pest.Name, game.Player(0).Life), Is.EqualTo(("Pest", 41)));
            }

            // All Aboard
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(1, Bear);
                Take(game, 0, bear);
                var pilot = Play(game, 0, Two("Skycoach Conductor"), "UCC");
                Finish(game);
                game.GiveMana(0, "U");
                Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(c => c.CardId == FindPrepared(game, pilot).InstanceId).SelectMany(c => c.Targets).Any(t => t.CardId == pilot.InstanceId), Is.False);
                Prepared(game, pilot, "", null, On(bear));
                Finish(game);
                Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
            }

            // Plant Tadpoles, and the Harvester afterwards
            {
                var game = new TestGame(2).Main();
                var (one, two, three) = (game.Put(1, Named("One", 5, 5)), game.Put(1, Named("Two", 5, 5)), game.Put(1, Named("Three", 5, 5)));
                var harvester = PlayFace(game, 0, game.Put(0, Two("Illithid Harvester"), ZoneType.Hand), 1, "UUCC", null, 2, On(one), On(two));
                Finish(game);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Assert.That((one.IsTapped, two.IsTapped, three.IsTapped), Is.EqualTo((true, true, false)));
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                Play(game, 0, harvester, "UCCCC");
                Finish(game, "One", "Two", "Done");
                Assert.That((one.IsFaceDown, one.Power, one.Effective.HasType("Horror"), two.IsFaceDown, three.IsFaceDown), Is.EqualTo((true, 2, true, true, false)));
            }

            // Cast Off, Chop Down, Bone Offering, Curry Favor
            {
                var game = new TestGame(3).Main();
                var (giant, bear) = (game.Put(1, Named("Giant", 7, 7, "Giant")), game.Put(0, Bear));
                Second(game, 0, Two("Realm-Cloaked Giant"), "WWCCC");
                Finish(game);
                Assert.That((giant.Zone, bear.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
                Second(game, 0, Two("Giant Killer"), "WCC", On(giant));
                Finish(game);
                Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
                Second(game, 0, Two("Altar of Bhaal"), "BCC");
                Finish(game);
                var skeleton = game.Player(0).Battlefield.Single(c => c.IsToken);
                Assert.That((skeleton.IsTapped, skeleton.Power, skeleton.Toughness, skeleton.HasKeyword(Keyword.Menace)), Is.EqualTo((true, 4, 1, true)));
                for (var i = 0; i < 3; i++) game.Put(0, Named("Knight", 1, 1, "Knight"));
                Second(game, 0, Two("Smitten Swordmaster"), "B");
                Finish(game);
                Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("43,37,37"));
            }

            // Foul Rebirth: a Demon alone is not enough.
            foreach (var isDemon in new[] { false, true })
            {
                var game = new TestGame(2).Main();
                var victim = game.Put(0, Named("Victim", 1, 1, isDemon ? "Demon" : "Beast"));
                Second(game, 0, Two("Promise of Aclazotz"), "BCC");
                Finish(game);
                Assert.That((victim.Zone, Tokens(game, 0)), Is.EqualTo(isDemon ? (ZoneType.Battlefield, 0) : (ZoneType.Graveyard, 1)));
                if (isDemon) continue;
                var token = game.Player(0).Battlefield.Single(c => c.IsToken);
                Assert.That((token.Power, token.Toughness, token.Effective.HasType("Vampire"), token.Effective.HasType("Demon"), token.HasKeyword(Keyword.Flying)), Is.EqualTo((4, 3, true, true, true)));
            }

            // Follow Him, Blow Off Steam, Maestro's Gift, Skimming Strike, Dusk Sight, Seasonal Ritual, Run the Play, Sand Augury
            {
                var game = new TestGame(2).Main();
                PlayFace(game, 0, game.Put(0, Two("James, Wandering Dad"), ZoneType.Hand), 1, "UUCCC", null, 3);
                Finish(game);
                Assert.That(Tokens(game, 0, "Clue"), Is.EqualTo(3));
                Second(game, 0, Two("Frolicking Familiar"), "R", At(1));
                Finish(game);
                Assert.That(game.Player(1).Life, Is.EqualTo(39));
                var (bear, foe) = (game.Put(0, Bear), game.Put(1, Named("Foe", 3, 3)));
                var painter = Play(game, 0, Two("Inspired Skypainter"), "UR");
                Finish(game);
                Prepared(game, painter, "URCCC", null, On(bear));
                Finish(game);
                var copy = game.Named(0, "Bear").Single(c => c.IsToken);
                Assert.That((copy.HasKeyword(Keyword.Haste), copy.Power), Is.EqualTo((true, 2)));
                foreach (var hasTarget in new[] { true, false })
                {
                    foe.IsTapped = false;
                    var hand = game.Player(0).Hand.Count;
                    Second(game, 0, Two("Dirgur Island Dragon"), "UC", hasTarget ? On(foe) : GameTarget.None);
                    Finish(game);
                    Assert.That((foe.IsTapped, game.Player(0).Hand.Count - hand), Is.EqualTo((hasTarget, 1)));
                    Second(game, 0, Two("Feral Deathgorger"), "BC", hasTarget ? On(bear) : GameTarget.None);
                    Finish(game);
                    Assert.That((Counters(bear), game.Player(0).Hand.Count - hand), Is.EqualTo((1, 2)));
                }
                game.Player(0).ManaPool.Clear();
                Second(game, 0, Two("Rosethorn Acolyte"), "G");
                Finish(game, "Blue", "{U}");
                Assert.That((game.Player(0).ManaPool.Total, game.Player(0).ManaPool[ManaType.U]), Is.EqualTo((1, 1)));
                var cards = game.Player(0).Hand.Count;
                Second(game, 0, Two("Young Blue Dragon"), "UC");
                Finish(game);
                Assert.That(game.Player(0).Hand.Count - cards, Is.EqualTo(1));
            }
            {
                var game = new TestGame(2).Main();
                var caller = game.Put(0, Two("Striding Shotcaller"));
                var (one, two, three) = (game.Put(0, Named("One", 1, 1)), game.Put(0, Named("Two", 1, 1)), game.Put(0, Named("Three", 1, 1)));
                game.Fight(one, At(1));
                game.PassAround();
                Finish(game);
                game.AdvanceTo(TurnStep.PostcombatMain);
                var hand = game.Player(0).Hand.Count;
                Prepared(game, caller, "GUCC", 2, On(two), On(three));
                Finish(game);
                Assert.That((Counters(one), Counters(two), Counters(three), two.HasKeyword(Keyword.Flying), one.HasKeyword(Keyword.Flying), game.Player(0).Hand.Count - hand), Is.EqualTo((0, 1, 1, true, false, 1)));
            }

            // Replicate and Concoct
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                Second(game, 0, Two("Repudiate"), "GUC", On(bear));
                Finish(game);
                Assert.That(game.Named(0, "Bear").Count(c => c.IsToken), Is.EqualTo(1));
                var giant = game.PutOnTop(0, Named("Giant", 9, 9));
                Second(game, 0, Two("Connive"), "UBCCC");
                Finish(game, "Graveyard", "graveyard", "Giant");
                Assert.That(giant.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
        }

        [Test]
        public void WhatHappensAsCreaturesMutate()
        {
            CardInstance Mutate(TestGame game, CardDefinition card, string mana, params string[] answers)
            {
                var host = game.Put(0, Named("Host", 1, 1));
                var top = game.Put(0, card, ZoneType.Hand);
                game.GiveMana(0, mana);
                HandOver(game, 0);
                game.Submit(new CastSpell(0, top.InstanceId, top.PlayableFaces.Last(), new[] { On(host) }));
                Finish(game, answers);
                return host;
            }
            var play = new TestGame(2).Main();
            var foe = play.Put(1, Named("Foe", 9, 9));
            Mutate(play, Real("Pouncing Shoreshark"), "UCCC", "Yes", "top", "over");
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Hand));

            play = new TestGame(2).Main();
            var (land, spell) = (play.Put(0, Forest, ZoneType.Graveyard), play.Put(0, Spell("sorcery"), ZoneType.Graveyard));
            Mutate(play, Real("Boneyard Lurker"), "BBCC", "top", "over");
            Assert.That((land.Zone, spell.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));

            play = new TestGame(2).Main();
            var walker = play.Put(1, Planeswalker(5, "+1: You gain 2 life."));
            Mutate(play, Real("Dirge Bat"), "BBCCCC", "top", "over");
            Assert.That(walker.Zone, Is.EqualTo(ZoneType.Graveyard));

            play = new TestGame(2).Main();
            Mutate(play, Real("Trumpeting Gnarr"), "GGCCC", "top", "over");
            Assert.That(play.Player(0).Battlefield.Count(c => c.IsToken && c.Power == 3 && c.Effective.HasType("Beast")), Is.EqualTo(1));

            play = new TestGame(2).Main();
            var cat = Mutate(play, Real("Cubwarden"), "WWCC", "top", "over");
            Assert.That((cat.Name, play.Player(0).Battlefield.Count(c => c.IsToken && c.HasKeyword(Keyword.Lifelink) && c.Effective.HasType("Cat"))), Is.EqualTo(("Cubwarden", 2)));
        }

        [Test]
        public void CommandersWithABackgroundAttackTheRichest()
        {
            foreach (var name in new[] { "Agent of the Shadow Thieves", "Sword Coast Sailor" })
            {
                foreach (var isRichest in new[] { true, false })
                {
                    var game = new TestGame(3).Main();
                    game.Put(0, Real(name));
                    var (boss, bear, guard) = (game.Put(0, Legend("Boss"), isCommander: true), game.Put(0, Bear), game.Put(1, Named("Guard", 5, 5)));
                    game.Player(isRichest ? 2 : 1).Life = 20;
                    game.Attack((boss, At(1)), (bear, At(1)));
                    Finish(game);
                    game.PassAround();
                    Assert.That((Counters(boss), boss.HasKeyword(Keyword.Deathtouch), boss.HasKeyword(Keyword.Indestructible), CanBlock(game, guard, boss), Counters(bear), CanBlock(game, guard, bear)),
                        Is.EqualTo(name[0] == 'A' ? (isRichest ? 1 : 0, isRichest, isRichest, true, 0, true) : (0, false, false, !isRichest, 0, true)), name);
                }
            }
        }

        [Test]
        public void LandsAndArtifactsWithConditions()
        {
            // Sea Gate Wreckage
            var game = new TestGame(2).Main();
            var wreckage = game.Put(0, Real("Sea Gate Wreckage"));
            FillHand(game, 0, 1);
            game.GiveMana(0, "CCC");
            Assert.That(CanUse(game, wreckage), Is.False);
            game.Player(0).ManaPool.Clear();
            EmptyHand(game, 0);
            Spend(game, wreckage, "Draw a card", "CCC");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));

            // Ghost Town
            var town = game.Put(0, Real("Ghost Town"));
            Assert.That(CanUse(game, town), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Spend(game, town, "Return", "");
            Assert.That(town.Zone, Is.EqualTo(ZoneType.Hand));

            // Mystifying Maze
            game = new TestGame(2).Main(1);
            var maze = game.Put(0, Real("Mystifying Maze"));
            var bear = game.Put(1, Bear);
            game.Attack((bear, At(0)));
            Spend(game, maze, "Exile", "CCCC", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((bear.Zone, bear.IsTapped, bear.ControllerId, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, true, 1, 40)));

            // Sarevok's Tome
            game = new TestGame(2).Main();
            var tome = game.Put(0, Real("Sarevok's Tome"));
            Assert.That(ManaFrom(game, tome), Is.EqualTo("C"));
            tome.IsTapped = false;
            game.GiveMana(0, "CCC");
            Assert.That(CanUse(game, tome), Is.False);
            foreach (var card in new[] { Named("Giant", 9, 9), Forest, Forest }) game.PutOnTop(0, card);
            game.Put(0, Real("Acererak the Archlich"));
            for (var i = 0; i < 12 && !CanUse(game, tome); i++)
            {
                game.Player(0).ManaPool.Clear();
                game.Cast(0, Sorcery("Venture into the dungeon."), "G");
                Finish(game, "Phandelver");
                game.GiveMana(0, "CCC");
            }
            Assert.That(CanUse(game, tome), Is.True, "A dungeon is completed.");
            foreach (var card in new[] { Named("Giant", 9, 9), Forest, Forest }) game.PutOnTop(0, card);
            Spend(game, tome, "Exile cards", "", null, "Cast Giant", "Cast", "Yes");
            Assert.That((game.Named(0, "Giant").Count, game.Player(0).Exile.Count(c => c.Name == "Forest")), Is.EqualTo((1, 2)));

            // Balamb Garden
            game = new TestGame(2).Main();
            var garden = game.Put(0, Two("Balamb Garden, SeeD Academy"));
            for (var i = 0; i < 2; i++) game.Put(0, MockDecks.Card("Village", "", "Land \u2014 Town", "{T}: Add {C}."));
            Spend(game, garden, "Transform", "GUCCC");
            Assert.That((garden.Name, garden.IsCreature), Is.EqualTo(("Balamb Garden, Airborne", false)));
            game.Put(0, Named("Pilot", 1, 1));
            garden.IsTapped = garden.SummoningSickness = false;
            Spend(game, garden, "Crew", "");
            var hand = game.Player(0).Hand.Count;
            game.Attack((garden, At(1)));
            Finish(game);
            Assert.That((garden.IsCreature, game.Player(0).Hand.Count - hand), Is.EqualTo((true, 1)));

            // Racers' Scoreboard
            game = new TestGame(2).Main();
            game.Put(0, Real("Racers' Scoreboard"));
            game.Notice();
            var ring = game.Put(0, Artifact("Ring", 3), ZoneType.Hand);
            game.GiveMana(0, "CC");
            bool CanCast() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == ring.InstanceId);
            Assert.That((game.Player(0).Speed, CanCast()), Is.EqualTo((1, false)));
            game.Player(0).Speed = 4;
            Assert.That(CanCast(), Is.True);
        }

        [Test]
        public void CopiesOfAbilitiesFromColorlessSources()
        {
            var game = new TestGame(2).Main();
            var archaic = game.Put(0, Real("Abstruse Archaic"));
            var (wand, elf) = (game.Put(0, MockDecks.Card("Wand", "{1}", "Artifact", "{0}: Target player loses 2 life.")), game.Put(0, Creature(1, 1, "{0}: Target player loses 1 life.")));
            game.Use(0, elf, "loses 1", At(1));
            game.GiveMana(0, "C");
            Assert.That(CanUse(game, archaic), Is.False, "A green source.");
            game.Use(0, wand, "loses 2", At(1));
            game.Use(0, archaic, "Copy", GameTarget.Ability(game.State.Stack.Last().Id));
            Finish(game, "Keep", "No");
            Assert.That(game.Player(1).Life, Is.EqualTo(35));

            // Echo copies those of creatures, Errant spells that were not cast.
            game = new TestGame(2).Main();
            var echo = game.Put(0, Real("Echo, Perceptive Prodigy"));
            elf = game.Put(0, Creature(1, 1, "{0}: Target player loses 1 life."));
            wand = game.Put(0, MockDecks.Card("Wand", "{1}", "Artifact", "{0}: Target player loses 2 life."));
            game.Use(0, wand, "loses 2", At(1));
            game.GiveMana(0, "C");
            Assert.That(CanUse(game, echo), Is.False);
            game.Use(0, elf, "loses 1", At(1));
            game.Use(0, echo, "Copy", GameTarget.Ability(game.State.Stack.Last().Id));
            Finish(game, "Keep", "No");
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void SplitCardsForCombatAndForTheGraveyard()
        {
            // Response and Resurgence
            var game = new TestGame(2).Main();
            var (bear, foe) = (game.Put(0, Bear), game.Put(1, Named("Foe", 5, 5)));
            game.GiveMana(0, "RR");
            var response = game.Put(0, Two("Response"), ZoneType.Hand);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == response.InstanceId), Is.False);
            game.Player(0).ManaPool.Clear();
            game.Fight(bear, At(1), foe);
            Play(game, 0, response, "RR", null, null, On(foe));
            Finish(game);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.PostcombatMain);
            bear.IsTapped = false;
            Second(game, 0, Two("Response"), "RWCCC");
            Finish(game);
            Assert.That((bear.HasKeyword(Keyword.FirstStrike), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, true)));
            game.Attack((bear, At(1)));
            Assert.That((bear.IsTapped, game.State.ActivePlayerId), Is.EqualTo((false, 0)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.State.ActivePlayerId, game.Player(1).Life), Is.EqualTo((0, 38)));

            // Life and Death
            game = new TestGame(2).Main();
            var land = game.Put(0, Forest);
            Play(game, 0, Two("Life"), "G");
            Finish(game);
            Assert.That((land.IsCreature, land.Power, land.Effective.HasType("Land")), Is.EqualTo((true, 1, true)));
            var dead = game.Put(0, Sized("{4}{G}", "Creature \u2014 Elf"), ZoneType.Graveyard);
            Second(game, 0, Two("Life"), "BC", On(dead));
            Finish(game);
            Assert.That((dead.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 35)));

            // Find and Finality
            foreach (var answer in new[] { "Yes", "No" })
            {
                game = new TestGame(2).Main();
                var (giant, small) = (game.Put(0, Named("Giant", 4, 4)), game.Put(1, Named("Small", 4, 4)));
                Second(game, 0, Two("Find"), "BGCCCC");
                Finish(game, answer);
                Assert.That((giant.Zone == ZoneType.Battlefield, small.Zone), Is.EqualTo((answer == "Yes", ZoneType.Graveyard)), answer);
                if (answer != "Yes") continue;
                Assert.That((giant.Power, giant.Toughness, Counters(giant)), Is.EqualTo((2, 2, 2)));
            }

            // Exude Toxin
            game = new TestGame(2).Main();
            var (dragon, elf) = (game.Put(0, Named("Whelp", 2, 2, "Dragon")), game.Put(1, Named("Elf", 3, 3)));
            PlayFace(game, 0, game.Put(0, Two("Scavenger Regent"), ZoneType.Hand), 1, "BBCC", null, 2);
            Finish(game);
            Assert.That((dragon.Power, elf.Power, elf.Toughness), Is.EqualTo((2, 1, 1)));

            // Replenish
            game = new TestGame(2).Main();
            var fox = game.Put(0, Two("Eiganjo Dynastorian"));
            var (one, two) = (game.Put(0, Spell("enchantment"), ZoneType.Graveyard), game.Put(0, MockDecks.Card("Rule", "{W}", "Enchantment", "This enchantment enters with two charge counters on it."), ZoneType.Graveyard));
            var alone = game.Put(0, Spell("aura"), ZoneType.Graveyard);
            game.Attack((fox, At(1)), (game.Put(0, Bear), At(1)));
            Finish(game);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Prepared(game, fox, "WCCC");
            Finish(game, "Dynastorian");
            Assert.That((one.Zone, two.Zone, two.GetCounters("charge"), alone.AttachedToId != null), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 2, true)));
        }

        [Test]
        public void CreaturesThatDrawForTheirDamage()
        {
            foreach (var name in new[] { "Subterfuge", "Hunter's Prowess", "Trash the Town" })
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                if (name[0] == 'S') Play(game, 0, Real("Subterfuge"), "UCCCC");
                else if (name[0] == 'H') Play(game, 0, Real("Hunter's Prowess"), "GCCCC", On(bear));
                else PlayModes(game, 0, Real("Trash the Town"), "GCCCC", new[] { 0, 1, 2 }, On(bear), On(bear), On(bear));
                Finish(game, "Bear");
                Assert.That((bear.Power, bear.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Trample)), Is.EqualTo(name[0] == 'S' ? (2, true, false) : name[0] == 'H' ? (5, false, true) : (4, false, true)));
                var hand = game.Player(0).Hand.Count;
                game.Fight(bear, At(1));
                game.PassAround();
                Finish(game);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(name[0] == 'H' ? 5 : 2), name);
            }

            // Dreadmaw's Ire
            var play = new TestGame(2).Main();
            var (attacker, ring, theirs) = (play.Put(0, Bear), play.Put(0, Artifact("Ring")), play.Put(1, Artifact("Crown")));
            play.Attack((attacker, At(1)));
            Play(play, 0, Real("Dreadmaw's Ire"), "R", On(attacker));
            Finish(play);
            Assert.That((attacker.Power, attacker.HasKeyword(Keyword.Trample)), Is.EqualTo((4, true)));
            play.AdvanceTo(TurnStep.EndOfCombat);
            Finish(play);
            Assert.That((ring.Zone, theirs.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void MinstrelsTurretsAndTalents()
        {
            // The Wandering Minstrel
            foreach (var towns in new[] { 4, 5 })
            {
                var game = new TestGame(2).Main();
                game.AdvanceTo(TurnStep.Upkeep, 1);
                game.Put(0, Real("The Wandering Minstrel"));
                for (var i = 0; i < towns; i++) game.Put(0, MockDecks.Card("Village", "", "Land \u2014 Town", "{T}: Add {C}."));
                game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
                Finish(game);
                Assert.That(Tokens(game, 0, "Elemental"), Is.EqualTo(towns - 4));
                if (towns == 5) Assert.That(game.Player(0).Battlefield.Single(c => c.IsToken).Effective.Colors.Count(), Is.EqualTo(5));
            }

            // Fire Nation Turret
            {
                var game = new TestGame(2).Main();
                var (turret, bear) = (game.Put(0, Real("Fire Nation Turret")), game.Put(0, Bear));
                Spend(game, turret, "Put a charge", "R");
                Assert.That((turret.GetCounters("charge"), CanUse(game, turret, "fifty")), Is.EqualTo((1, false)));
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                Finish(game, "Bear");
                Assert.That((bear.Power, bear.Toughness), Is.EqualTo((4, 2)));
                game.Attack((bear, At(1)));
                Finish(game);
                Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(2));
                Effects(game).AddCounters(turret.InstanceId, "charge", 50);
                Spend(game, turret, "fifty", "", At(1));
                Assert.That((game.State.IsGameOver, turret.GetCounters("charge")), Is.EqualTo((true, 1)));
            }

            // Edward Kenway
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Edward Kenway"));
                var ship = game.Put(0, TestCards.WithStats(MockDecks.Card("Ship", "{2}", "Artifact \u2014 Vehicle", "Crew 1"), "3", "3"));
                game.Put(0, Bear);
                var top = game.PutOnTop(1, Named("Loot", 4, 4));
                Spend(game, ship, "Crew", "", null, "Bear");
                game.Fight(ship, At(1));
                game.PassAround();
                Finish(game);
                Assert.That((top.Zone, top.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Assert.That(Tokens(game, 0, "Treasure"), Is.EqualTo(1), "The Vehicle is tapped.");
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                Play(game, 0, top, "G");
                Finish(game);
                Assert.That((top.Zone, top.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
            }

            // Gourmand's Talent
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Gourmand's Talent"));
                var (ring, theirs) = (game.Put(0, Artifact("Ring")), game.Put(1, Artifact("Crown")));
                Assert.That((ring.Effective.HasType("Food"), theirs.Effective.HasType("Food")), Is.EqualTo((true, false)));
                Spend(game, ring, "gain 3", "CC");
                Assert.That((game.Player(0).Life, ring.Zone), Is.EqualTo((43, ZoneType.Graveyard)));
                var late = game.Put(0, Artifact("Late"));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Assert.That(late.Effective.HasType("Food"), Is.False);
            }

            // Arcades, the Strategist
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Arcades, the Strategist"));
                var hand = game.Player(0).Hand.Count;
                var wall = Play(game, 0, TestCards.WithStats(MockDecks.Card("Wall", "{G}", "Creature \u2014 Wall", "Defender"), "0", "5"), "G");
                Finish(game);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
                Play(game, 0, Bear, "GC");
                Finish(game);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
                wall.SummoningSickness = false;
                game.Fight(wall, At(1));
                game.PassAround();
                Assert.That(game.Player(1).Life, Is.EqualTo(35));
            }

            // Gran-Gran
            foreach (var lessons in new[] { 2, 3 })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Gran-Gran"));
                for (var i = 0; i < lessons; i++) game.Put(0, MockDecks.Card("Teaching", "{G}", "Sorcery \u2014 Lesson", "You gain 1 life."), ZoneType.Graveyard);
                var (ring, bear) = (game.Put(0, Artifact("Ring", 2), ZoneType.Hand), game.Put(0, Bear, ZoneType.Hand));
                game.GiveMana(0, "G");
                var casts = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Select(c => c.CardId).ToList();
                Assert.That((casts.Contains(ring.InstanceId), casts.Contains(bear.InstanceId)), Is.EqualTo((lessons == 3, false)));
            }
        }

        [Test]
        public void ScarletsAndGreensAndKrakens()
        {
            // The Sensational She-Hulk
            var game = new TestGame(2).Main();
            var walters = game.Put(0, Two("Jennifer Walters"));
            Spend(game, walters, "Transform", "GWWCCC");
            Assert.That(walters.Name, Is.EqualTo("The Sensational She-Hulk"));
            var (one, two) = (game.Put(0, Named("One", 5, 5)), game.Put(0, Named("Two", 5, 5)));
            foreach (var card in new[] { one, two })
            {
                Effects(game).DealDamage(game.Put(1, Artifact("Trap")).InstanceId, On(card), 3);
                Finish(game, "P1", "Yes");
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "Only once each turn.");

            // Stormsurge Kraken
            foreach (var hasCommander in new[] { true, false })
            {
                game = new TestGame(2).Main();
                var kraken = game.Put(0, Real("Stormsurge Kraken"));
                game.Put(0, Legend("Boss"), isCommander: hasCommander);
                var guard = game.Put(1, Bear);
                var hand = game.Player(0).Hand.Count;
                game.Fight(kraken, At(1), guard);
                Finish(game, "Yes");
                Assert.That((kraken.Power, game.Player(0).Hand.Count - hand), Is.EqualTo(hasCommander ? (7, 2) : (5, 0)));
            }

            // Winged Temple of Orazca
            game = new TestGame(2).Main();
            var temple = Turned(game, 0, Two("Hadana's Climb"));
            var bear = game.Put(0, Bear);
            Spend(game, temple, "gains flying", "GUC", On(bear));
            Assert.That((bear.Power, bear.Toughness, bear.HasKeyword(Keyword.Flying), temple.IsTapped), Is.EqualTo((4, 4, true, true)));

            // Jace, Telepath Unbound
            game = new TestGame(2).Main();
            var jace = Turned(game, 0, Two("Jace, Vryn's Prodigy"));
            Effects(game).AddCounters(jace.InstanceId, "loyalty", 5);
            var foe = game.Put(1, Named("Foe", 5, 5));
            Spend(game, jace, "-2/-0", "", On(foe));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((foe.Power, foe.Toughness), Is.EqualTo((3, 5)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(foe.Power, Is.EqualTo(5));

            // Katilda's Rising Dawn
            game = new TestGame(2).Main();
            bear = game.Put(0, Bear);
            game.Put(0, Named("Ghost", 1, 1, "Spirit"));
            var katilda = game.Put(0, Two("Katilda, Dawnhart Martyr"), ZoneType.Graveyard);
            PlayFace(game, 0, katilda, 1, "WWCCC", "Disturb", null, On(bear));
            Finish(game);
            Assert.That((katilda.Name, bear.Power, bear.Toughness, bear.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Lifelink)), Is.EqualTo(("Katilda's Rising Dawn", 4, 4, true, true)));
            var vampire = game.Put(1, Named("Bat", 5, 5, "Vampire"));
            game.Fight(bear, At(1));
            Kill(game, katilda);
            Assert.That((katilda.Zone, vampire.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
        }

        [Test]
        public void AvatarKurukTakesAnotherTurn()
        {
            var game = new TestGame(2).Main();
            var kuruk = Turned(game, 0, Two("The Legend of Kuruk"));
            CastFree(game, 0);
            Finish(game);
            var spirit = game.Player(0).Battlefield.Single(c => c.IsToken);
            var guard = game.Put(1, Bear);
            for (var i = 0; i < 3; i++) game.Put(0, Artifact("Ring"));
            Spend(game, kuruk, "extra turn", new string('C', 15));
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsTapped), Is.EqualTo(5), "Three artifacts and two creatures pay for the rest.");
            game.GiveMana(0, new string('C', 20));
            Assert.That(CanUse(game, kuruk), Is.False, "Only once.");
            game.AdvanceTo(TurnStep.EndStep);
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            game.Attack((spirit, At(1)));
            game.PassAround();
            Assert.That(CanBlock(game, guard, spirit), Is.False);
        }

        [Test]
        public void AHotPursuitNeedsTwoLosers([Values(1, 2)] int losers)
        {
            var game = new TestGame().Main();
            var (foe, other) = (game.Put(1, Named("Foe", 3, 3)), game.Put(1, Named("Other", 3, 3)));
            Play(game, 0, Real("Hot Pursuit"), "RC");
            Finish(game, "Foe");
            Assert.That((foe.IsSuspected, foe.HasKeyword(Keyword.GoadedBy + "0"), foe.HasKeyword(Keyword.Menace), other.IsSuspected), Is.EqualTo((true, true, true, false)));
            for (var i = 0; i < losers; i++) game.Submit(new Concede(3 - i));
            foe.IsTapped = true;
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Finish(game);
            Assert.That((foe.ControllerId, foe.IsTapped, foe.HasKeyword(Keyword.Haste), other.ControllerId), Is.EqualTo(losers == 2 ? (0, false, true, 1) : (1, true, false, 1)));
            if (losers == 2) game.Attack((foe, At(1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(foe.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void ElementalsThatAreOnlyVisiting()
        {
            // Grief for a black card
            var game = new TestGame(2).Main();
            FillHand(game, 1, 1);
            var giant = game.Put(1, Named("Giant", 9, 9), ZoneType.Hand);
            var black = game.Put(0, MockDecks.Creature("Imp", "{B}", "Imp", 1, 1), ZoneType.Hand);
            var grief = Play(game, 0, game.Put(0, Real("Grief"), ZoneType.Hand), "", "Evoke");
            Finish(game, "Giant");
            Assert.That((giant.Zone, black.Zone, grief.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, ZoneType.Graveyard)));

            // Vibrance: what was spent decides which abilities trigger.
            foreach (var mana in new[] { "RRGGC", "RRCCC", "GGCCC" })
            {
                game = new TestGame(2).Main();
                game.Put(1, Named("Guard", 1, 1));
                Play(game, 0, game.Put(0, Real("Vibrance"), ZoneType.Hand), mana, CastSpell.Normally);
                var hand = game.Player(0).Hand.Count;
                Finish(game, "P1", "Forest");
                Assert.That((game.Player(1).Life, game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((mana.Contains("RR") ? 37 : 40, mana.Contains("GG") ? 42 : 40, mana.Contains("GG") ? 1 : 0)), mana);
            }
        }

        [Test]
        public void AurasAndRunes()
        {
            // Dragon Mantle
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            var hand = game.Player(0).Hand.Count;
            Play(game, 0, Real("Dragon Mantle"), "R", On(bear));
            Finish(game);
            Spend(game, bear, "+1/+0", "R");
            Spend(game, bear, "+1/+0", "R");
            Assert.That((bear.Power, bear.Toughness, game.Player(0).Hand.Count - hand), Is.EqualTo((4, 2, 1)));

            // Rune of Sustenance on a creature and on an Equipment
            foreach (var isEquipment in new[] { false, true })
            {
                game = new TestGame(2).Main();
                bear = game.Put(0, Bear);
                var club = Equip(game, 0, Spell("equipment"), bear);
                Play(game, 0, Real("Rune of Sustenance"), "WC", On(isEquipment ? club : bear));
                Finish(game);
                Assert.That((bear.HasKeyword(Keyword.Lifelink), club.HasKeyword(Keyword.Lifelink)), Is.EqualTo((true, false)));
                Kill(game, club);
                Assert.That(bear.HasKeyword(Keyword.Lifelink), Is.EqualTo(!isEquipment));
            }

            // Clout of the Dominus, Favor of the Overbeing
            foreach (var color in new[] { "U", "R", "G", "UR", "UG" })
            {
                foreach (var name in new[] { "Clout of the Dominus", "Favor of the Overbeing" })
                {
                    game = new TestGame(2).Main();
                    bear = game.Put(0, Colored(color));
                    Equip(game, 0, Real(name), bear);
                    var (blue, other) = (color.Contains("U"), color.Contains(name[0] == 'C' ? "R" : "G"));
                    Assert.That((bear.Power, bear.HasKeyword(Keyword.Shroud), bear.HasKeyword(Keyword.Haste), bear.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Vigilance)),
                        Is.EqualTo((2 + (blue ? 1 : 0) + (other ? 1 : 0), blue && name[0] == 'C', other && name[0] == 'C', blue && name[0] == 'F', other && name[0] == 'F')), name + " " + color);
                }
            }
        }

        [Test]
        public void YusriMayWinFiveFlips()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            for (var i = 0; i < 90 && seen.Count < 2; i++)
            {
                var game = new TestGame(2).Main();
                for (var j = 0; j < i; j++)
                {
                    game.Cast(0, Instant("Flip a coin. If you win the flip, you gain 1 life."), "G");
                    Finish(game);
                }
                var yusri = game.Put(0, Real("Yusri, Fortune's Flame"));
                var ring = game.Put(0, Artifact("Ring", 7), ZoneType.Hand);
                var (life, hand) = (game.Player(0).Life, game.Player(0).Hand.Count);
                game.Attack((yusri, At(1)));
                Finish(game, "5");
                var (won, lost) = (game.Player(0).Hand.Count - hand, (life - game.Player(0).Life) / 2);
                Assert.That(won + lost, Is.EqualTo(5));
                game.AdvanceTo(TurnStep.PostcombatMain);
                var isFree = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == ring.InstanceId);
                Assert.That(isFree, Is.EqualTo(won == 5));
                seen.Add(won == 5 ? "five" : "fewer");
                if (won < 5) continue;
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == ring.InstanceId), Is.False);
            }
            Assert.That(seen.Count, Is.EqualTo(2));
        }

        [Test]
        public void CardsThatComeBackFromTheGraveyard()
        {
            // Ringwraiths, Voidwing Hybrid, Critical Hit (elsewhere), Poxwalkers
            var game = new TestGame(2).Main();
            game.Put(0, Bear);
            var (wraiths, hybrid) = (game.Put(0, Real("Ringwraiths"), ZoneType.Graveyard), game.Put(0, Real("Voidwing Hybrid"), ZoneType.Graveyard));
            var theirs = game.Put(1, Real("Ringwraiths"), ZoneType.Graveyard);
            game.Cast(0, Sorcery("The Ring tempts you."), "G");
            Finish(game);
            Assert.That((wraiths.Zone, theirs.Zone, hybrid.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Graveyard)));
            game.Cast(0, Sorcery("Proliferate."), "G");
            Finish(game);
            Assert.That(hybrid.Zone, Is.EqualTo(ZoneType.Hand));
            var legend = game.Put(1, Legend("Hero"));
            Play(game, 0, wraiths, "BBCCCC");
            Finish(game, "Hero");
            Assert.That((legend.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 37)));

            var walkers = game.Put(0, Real("Poxwalkers"), ZoneType.Graveyard);
            CastFree(game, 0);
            Finish(game);
            Assert.That(walkers.Zone, Is.EqualTo(ZoneType.Graveyard));
            Play(game, 0, game.Put(0, MockDecks.Card("Echo", "{5}", "Sorcery", "You gain 1 life.\nFlashback {G}"), ZoneType.Graveyard), "G", "Flashback");
            Finish(game);
            Assert.That((walkers.Zone, walkers.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));

            // Haakon, Stromgald Scourge
            game = new TestGame(2).Main();
            var haakon = game.Put(0, Real("Haakon, Stromgald Scourge"), ZoneType.Graveyard);
            var (knight, elf) = (game.Put(0, Named("Squire", 1, 1, "Knight"), ZoneType.Graveyard), game.Put(0, Named("Elf", 1, 1, "Elf"), ZoneType.Graveyard));
            Play(game, 0, haakon, "BBC");
            Finish(game);
            game.GiveMana(0, "GG");
            var casts = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Select(c => c.CardId).ToList();
            Assert.That((casts.Contains(knight.InstanceId), casts.Contains(elf.InstanceId)), Is.EqualTo((true, false)));
            Kill(game, haakon);
            Assert.That((haakon.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 38)));
            var inHand = game.Put(0, Real("Haakon, Stromgald Scourge"), ZoneType.Hand);
            game.GiveMana(0, "BBC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == inHand.InstanceId), Is.False);
        }

        [Test]
        public void SpidersCasesAndSpirits()
        {
            // Ultimate Spider-Man
            var game = new TestGame(2).Main();
            var spider = game.Put(0, Two("Miles Morales"));
            Spend(game, spider, "Transform", "RGWCCC");
            Assert.That((spider.Name, spider.Effective.Colors.Count()), Is.EqualTo(("Ultimate Spider-Man", 3)));
            Spend(game, spider, "+1/+1 counter", "CC");
            Assert.That((Counters(spider), spider.HasKeyword(Keyword.Hexproof), spider.Effective.Colors.Count(c => c != ManaType.C)), Is.EqualTo((1, true, 0)));
            game.Attack((spider, At(1)));
            Finish(game);
            Assert.That(Counters(spider), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((spider.HasKeyword(Keyword.Hexproof), spider.Effective.Colors.Count(c => c != ManaType.C)), Is.EqualTo((false, 3)));

            // Case of the Stashed Skeleton
            game = new TestGame(2).Main();
            var theCase = Play(game, 0, Real("Case of the Stashed Skeleton"), "BC");
            Finish(game);
            game.GiveMana(0, "BC");
            var skeleton = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((skeleton.IsSuspected, CanUse(game, theCase)), Is.EqualTo((true, false)));
            Kill(game, skeleton);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var ring = game.PutOnTop(0, Artifact("Ring"));
            game.PutOnTop(0, Forest);
            Spend(game, theCase, "Search", "BC", null, "Ring");
            Assert.That((ring.Zone, theCase.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));

            // Voracious Tome-Skimmer, The Blue Spirit
            game = new TestGame(2).Main();
            game.Put(0, Real("Voracious Tome-Skimmer"));
            CastFree(game, 0);
            Finish(game, "Yes", "Pay");
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var hand = game.Player(0).Hand.Count;
            CastFree(game, 0);
            Finish(game, "Yes", "Pay");
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((41, 1)));

            game = new TestGame(2).Main(1);
            game.Put(0, Real("The Blue Spirit"));
            game.Attack((game.Put(1, Named("Pest", 1, 1)), At(0)));
            hand = game.Player(0).Hand.Count;
            var second = game.Put(0, Bear, ZoneType.Hand);
            Play(game, 0, Bear, "GC");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2), "The other bear and a card.");
            game.GiveMana(0, "GC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == second.InstanceId), Is.False, "Only the first one.");
            HandOver(game, 0);
            game.Cast(0, Instant("Create a 1/1 green Elf creature token."), "");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));
        }

        [Test]
        public void WerewolvesThatBreakThings()
        {
            var game = new TestGame(2).Main();
            var breaker = game.Put(0, Two("Outland Liberator"));
            game.Cast(0, Sorcery("It becomes night."), "G");
            Finish(game);
            Assert.That(breaker.Name, Is.EqualTo("Frenzied Trapbreaker"));
            var (ring, crown) = (game.Put(1, Artifact("Ring")), game.Put(1, Artifact("Crown")));
            game.Attack((breaker, At(1)));
            Finish(game, "Ring");
            Spend(game, breaker, "Destroy", "C", On(crown));
            Assert.That((ring.Zone, crown.Zone, breaker.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard)));

            // Howlpack Avenger
            game = new TestGame(2).Main();
            var avenger = game.Put(0, Two("Ill-Tempered Loner"));
            var bear = game.Put(0, Named("Large", 9, 9));
            game.Cast(0, Sorcery("It becomes night."), "G");
            Finish(game);
            Effects(game).DealDamage(game.Put(1, Artifact("Trap")).InstanceId, On(bear), 3);
            Finish(game, "P1");
            Assert.That((avenger.Name, game.Player(1).Life), Is.EqualTo(("Howlpack Avenger", 37)));
            Spend(game, avenger, "+2/+0", "RC");
            Assert.That((avenger.Power, avenger.Toughness), Is.EqualTo((6, 4)));

            // Tovolar's Packleader
            game = new TestGame(2).Main();
            var leader = game.Put(0, Two("Tovolar's Huntmaster"));
            var (wolf, foe) = (game.Put(0, Named("Wolf", 4, 4, "Wolf")), game.Put(1, Named("Foe", 4, 4)));
            game.Cast(0, Sorcery("It becomes night."), "G");
            Finish(game);
            game.GiveMana(0, "GGCC");
            game.Use(0, leader, "fights", On(wolf), On(foe));
            Finish(game);
            Assert.That((wolf.Zone, foe.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));

            // Untamed Pup
            game = new TestGame(2).Main();
            var pup = game.Put(0, Two("Hound Tamer"));
            game.Cast(0, Sorcery("It becomes night."), "G");
            Finish(game);
            bear = game.Put(0, Bear);
            Spend(game, pup, "+1/+1 counter", "GCCC", On(bear));
            Assert.That((pup.Name, Counters(bear)), Is.EqualTo(("Untamed Pup", 1)));
        }

        [Test]
        public void PlaneswalkersOnTheOtherSide()
        {
            CardInstance Walker(TestGame of, CardDefinition card, int loyalty)
            {
                var walker = Turned(of, 0, card);
                Effects(of).AddCounters(walker.InstanceId, "loyalty", loyalty - walker.GetCounters("loyalty"));
                return walker;
            }

            // Nissa, Sage Animist
            var game = new TestGame(2).Main();
            var nissa = Walker(game, Two("Nissa, Vastwood Seer"), 8);
            var (ring, land) = (game.PutOnTop(0, Artifact("Ring")), game.PutOnTop(0, Forest));
            Spend(game, nissa, "Reveal the top card", "");
            Assert.That((land.Zone, nissa.GetCounters("loyalty")), Is.EqualTo((ZoneType.Battlefield, 9)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Draw, 0);
            Effects(game).MoveCards(new[] { ring.InstanceId }, ZoneType.Library);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var top = game.PutOnTop(0, Artifact("Crown"));
            Spend(game, nissa, "Reveal the top card", "");
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Hand));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var lands = Enumerable.Range(0, 7).Select(i => game.Put(0, Forest)).ToList();
            foreach (var one in lands) one.IsTapped = true;
            game.GiveMana(0, "");
            game.Use(0, nissa, "Untap up to six", lands.Take(6).Select(On).ToArray());
            Finish(game);
            Assert.That((lands.Count(l => l.IsCreature && l.Power == 6 && l.Effective.HasType("Land") && !l.IsTapped), lands[6].IsTapped, nissa.GetCounters("loyalty")), Is.EqualTo((6, true, 3)));

            // Jace Reawakened
            game = new TestGame(2).Main();
            var jace = game.Put(0, Real("Jace Reawakened"), ZoneType.Hand);
            game.GiveMana(0, "UU");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == jace.InstanceId), Is.False, "Not in the first three turns.");
            for (var i = 0; i < 3; i++)
            {
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
            }
            Play(game, 0, jace, "UU");
            Finish(game);
            var (hand, dead) = (game.Player(0).Hand.Count, game.Player(0).Graveyard.Count);
            Spend(game, jace, "Draw a card, then", "");
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Graveyard.Count - dead, jace.GetCounters("loyalty")), Is.EqualTo((0, 1, 4)));

            // Tamiyo, Seasoned Scholar
            game = new TestGame(2).Main();
            var tamiyo = Walker(game, Two("Tamiyo, Inquisitive Student"), 5);
            var green = game.Put(0, Spell("sorcery"), ZoneType.Graveyard);
            game.Player(0).ManaPool.Clear();
            Spend(game, tamiyo, "Return target instant", "", On(green), "Blue", "{U}");
            Assert.That((green.Zone, game.Player(0).ManaPool.Total, tamiyo.GetCounters("loyalty")), Is.EqualTo((ZoneType.Hand, 1, 2)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Spend(game, tamiyo, "whenever a creature attacks", "");
            var (one1, two2) = (game.Put(1, Named("One", 3, 3)), game.Put(1, Named("Two", 3, 3)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Attack((one1, At(0)), (two2, On(tamiyo)));
            Finish(game);
            Assert.That((one1.Power, two2.Power, one1.Toughness), Is.EqualTo((2, 2, 3)));

            // Lukka, Wayward Bonder
            game = new TestGame(2).Main();
            var lukka = Walker(game, Two("Mila, Crafty Companion"), 9);
            FillHand(game, 0, 1);
            var bear = game.Put(0, Bear, ZoneType.Hand);
            Spend(game, lukka, "You may discard", "", null, "Yes", "Bear");
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 3)), "Two cards for a creature.");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Spend(game, lukka, "Return target creature card", "", On(bear));
            Assert.That((bear.Zone, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Spend(game, lukka, "emblem", "");
            Play(game, 0, Named("Giant", 7, 7), "G");
            Finish(game, "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(33));

            // Arlinn, Embraced by the Moon
            game = new TestGame(2).Main();
            var arlinn = Walker(game, Two("Arlinn Kord"), 3);
            Spend(game, arlinn, "3 damage", "", At(1));
            Assert.That((game.Player(1).Life, arlinn.Name, arlinn.GetCounters("loyalty")), Is.EqualTo((37, "Arlinn Kord", 2)));

            // Rowan's Talent
            game = new TestGame(2).Main();
            var walker = game.Put(0, Planeswalker(4, "+1: You gain 2 life."));
            Play(game, 0, Real("Rowan's Talent"), "RRCCC", On(walker));
            Finish(game);
            bear = game.Put(0, Bear);
            Spend(game, walker, "+2/+0", "", On(bear));
            Assert.That((bear.Power, bear.HasKeyword(Keyword.FirstStrike), bear.HasKeyword(Keyword.Trample), walker.GetCounters("loyalty")), Is.EqualTo((6, true, true, 5)), "The Talent copies the ability.");
        }

        [Test]
        public void GreatCelebrationsAndStations()
        {
            // Bilbo, Birthday Celebrant
            var game = new TestGame(2).Main();
            var bilbo = game.Put(0, Real("Bilbo, Birthday Celebrant"));
            game.Player(0).Life = 109;
            game.GiveMana(0, "WBGCC");
            Assert.That(CanUse(game, bilbo), Is.False);
            game.Player(0).ManaPool.Clear();
            CastFree(game, 0);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(111));
            foreach (var name in new[] { "One", "Two", "Three" }) game.PutOnTop(0, Named(name, 1, 1));
            Spend(game, bilbo, "Search", "WBGCC", null, "One", "Two", "Three");
            Assert.That((game.Player(0).Battlefield.Count(c => c.IsCreature), bilbo.Zone), Is.EqualTo((3, ZoneType.Exile)));

            // Infinite Guideline Station
            game = new TestGame(2).Main();
            var station = game.Put(0, Real("Infinite Guideline Station"));
            game.Put(0, Colored("WU"));
            Effects(game).AddCounters(station.InstanceId, "charge", 12);
            Assert.That((station.IsCreature, station.HasKeyword(Keyword.Flying)), Is.EqualTo((true, true)));
            var hand = game.Player(0).Hand.Count;
            game.Attack((station, At(1)));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2), "Itself and a bear with two colors.");

            // Necrogen Rotpriest
            game = new TestGame(2).Main();
            var priest = game.Put(0, Real("Necrogen Rotpriest"));
            var (toxic, bear) = (game.Put(0, Creature(1, 1, "Toxic 1")), game.Put(0, Bear));
            Spend(game, priest, "gains deathtouch", "BGC", On(toxic));
            Assert.That(toxic.HasKeyword(Keyword.Deathtouch), Is.True);
            game.Attack((toxic, At(1)), (bear, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Finish(game);
            Assert.That(game.Player(1).PoisonCounters, Is.EqualTo(2));

            // Selfless Samurai
            foreach (var isAlone in new[] { true, false })
            {
                game = new TestGame(2).Main();
                game.Put(0, Real("Selfless Samurai"));
                var (warrior, other) = (game.Put(0, Named("Fighter", 3, 3, "Warrior")), game.Put(0, Bear));
                if (isAlone) game.Attack((warrior, At(1)));
                else game.Attack((warrior, At(1)), (other, At(1)));
                Finish(game);
                Assert.That(warrior.HasKeyword(Keyword.Lifelink), Is.EqualTo(isAlone));
            }

            // Crystal Fragments
            game = new TestGame(2).Main();
            var fragments = game.Put(0, Two("Crystal Fragments"));
            bear = game.Put(0, Bear);
            Spend(game, fragments, "Equip", "C", On(bear));
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((3, 3)));
            var foe = game.Put(1, Named("Foe", 5, 5));
            Spend(game, fragments, "transformed", "WWCCCCC");
            Assert.That((fragments.Name, fragments.Power, bear.Power, fragments.HasKeyword(Keyword.Flying)), Is.EqualTo(("Summon: Alexander", 4, 2, true)));
            Effects(game).DealDamage(foe.InstanceId, On(bear), 5);
            Assert.That(bear.DamageMarked, Is.EqualTo(0));
            GoToChapter(game, fragments, 3);
            Assert.That((foe.IsTapped, bear.IsTapped, fragments.Zone), Is.EqualTo((true, false, ZoneType.Graveyard)));
        }

        [Test]
        public void WhoMaySearchAndWhoMayEquip()
        {
            // Leonin Arbiter: each player pays for themselves, once for the turn.
            var game = new TestGame(2).Main();
            var arbiter = game.Put(1, Real("Leonin Arbiter"));
            var search = Sorcery("Search your library for a basic land card, put it into your hand, then shuffle.");
            FillHand(game, 0, 0);
            game.Cast(0, search, "G");
            Finish(game, "Forest");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(0));
            game.GiveMana(0, "CC");
            var pay = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == arbiter.InstanceId).ToList();
            Assert.That(pay.Count, Is.EqualTo(1));
            game.Submit(pay[0]);
            Finish(game);
            for (var i = 0; i < 2; i++)
            {
                game.Cast(0, search, "G");
                Finish(game, "Forest");
            }
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
            Play(game, 1, Instant("Search your library for a basic land card, put it into your hand, then shuffle."), "G");
            var hand = game.Player(1).Hand.Count;
            Finish(game, "Forest");
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(hand), "The other player has not paid.");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            FillHand(game, 0, 0);
            game.Cast(0, search, "G");
            Finish(game, "Forest");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(0));

            // O-Naginata
            game = new TestGame(2).Main();
            var spear = game.Put(0, Real("O-Naginata"));
            var (small, large) = (game.Put(0, Bear), game.Put(0, Named("Large", 3, 3)));
            Spend(game, spear, "Equip", "CC", On(small));
            Assert.That(spear.AttachedToId, Is.Null, "It can be the target, but nothing happens.");
            Spend(game, spear, "Equip", "CC", On(large));
            Assert.That((large.Power, large.HasKeyword(Keyword.Trample), spear.AttachedToId), Is.EqualTo((6, true, (int?)large.InstanceId)));
            game.Cast(0, Instant("Target creature gets -1/-0 until end of turn."), "G", On(large));
            Finish(game);
            Assert.That(spear.AttachedToId, Is.EqualTo((int?)large.InstanceId), "Its power is still 5.");
            game.Cast(0, Instant("Target creature gets -3/-0 until end of turn."), "G", On(large));
            Finish(game);
            Assert.That((spear.AttachedToId == null, large.Power), Is.EqualTo((true, -1)));
        }

        [Test]
        public void SmallArtifactsAndLandsOfLessPlayedDecks()
        {
            // Icebreaker Kraken
            var game = new TestGame(2).Main();
            var kraken = game.Put(0, Real("Icebreaker Kraken"));
            var snow = Enumerable.Range(0, 3).Select(i => game.Put(0, MockDecks.Card("Snow Forest", "", "Basic Snow Land \u2014 Forest", ""))).ToList();
            Spend(game, kraken, "Return three snow", "");
            Assert.That((kraken.Zone, snow.All(l => l.Zone == ZoneType.Hand)), Is.EqualTo((ZoneType.Hand, true)));

            // Gerrard's Hourglass Pendant
            game = new TestGame(2).Main();
            var pendant = game.Put(1, Real("Gerrard's Hourglass Pendant"));
            game.Cast(0, Sorcery("Take an extra turn after this one."), "G");
            Finish(game);
            game.AdvanceTo(TurnStep.EndStep);
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1), "The extra turn is skipped.");
            var (bear, old) = (game.Put(1, Bear), game.Put(1, Named("Old", 1, 1), ZoneType.Graveyard));
            Kill(game, bear);
            Spend(game, pendant, "tapped all artifact", "CCCC");
            Assert.That((bear.Zone, bear.IsTapped, old.Zone, pendant.Zone), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Graveyard, ZoneType.Exile)));

            // Gold-Forge Garrison
            game = new TestGame(2).Main();
            var garrison = Turned(game, 0, Two("Golden Guardian"));
            Spend(game, garrison, "Golem", "CCCC");
            var golem = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((golem.Power, golem.Effective.HasType("Artifact"), garrison.IsTapped), Is.EqualTo((4, true, true)));

            // Henrika, Infernal Seer
            game = new TestGame(2).Main();
            var henrika = Turned(game, 0, Two("Henrika Domnathi"));
            bear = game.Put(0, Bear);
            var viper = game.Put(0, Creature(1, 1, "Deathtouch"));
            Spend(game, henrika, "+1/+0", "BBC");
            Assert.That((henrika.Power, bear.Power, viper.Power), Is.EqualTo((4, 2, 2)));

            // Cooking Campsite, Mishra's Foundry
            game = new TestGame(2).Main();
            var camp = Turned(game, 0, Two("Sidequest: Catch a Fish"));
            var ring = game.Put(0, Artifact("Ring"));
            bear = game.Put(0, Bear);
            Spend(game, camp, "+1/+1 counter", "CCC");
            Assert.That((Counters(bear), ring.Zone, camp.Zone), Is.EqualTo((1, ZoneType.Graveyard, ZoneType.Battlefield)));
            var (foundry, helper) = (game.Put(0, Real("Mishra's Foundry")), game.Put(0, Real("Mishra's Foundry")));
            Spend(game, foundry, "becomes", "CC");
            game.Attack((foundry, At(1)));
            Spend(game, helper, "+2/+2", "C", On(foundry));
            Assert.That((foundry.Power, foundry.Toughness), Is.EqualTo((4, 4)));

            // Wasteland Viper, You Are Already Dead, Sudden Strike
            game = new TestGame(2).Main();
            bear = game.Put(0, Bear);
            var foe = game.Put(1, Named("Foe", 9, 9));
            var channel = game.Put(0, Real("Wasteland Viper"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new ActivateAbility(0, channel.InstanceId, 0, new[] { On(bear) }), "");
            game.Attack((bear, At(1)));
            Spend(game, channel, "+1/+2", "G", On(bear));
            Assert.That((bear.Power, bear.Toughness, bear.HasKeyword(Keyword.Deathtouch), channel.Zone), Is.EqualTo((3, 4, true, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            var dead = game.Put(0, Real("You Are Already Dead"), ZoneType.Hand);
            game.GiveMana(0, "B");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == dead.InstanceId), Is.False);
            Effects(game).DealDamage(game.Put(0, Bear).InstanceId, On(foe), 1);
            var hand = game.Player(0).Hand.Count;
            Play(game, 0, dead, "", null, null, On(foe));
            Finish(game);
            Assert.That((foe.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 0)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            foe = game.Put(1, Named("Foe", 9, 9));
            var strike = game.Put(0, Real("Sudden Strike"), ZoneType.Hand);
            game.GiveMana(0, "WC");
            HandOver(game, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == strike.InstanceId), Is.False);
            game.Attack((foe, At(0)));
            Play(game, 0, strike, "WC", null, null, On(foe));
            Finish(game);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Graveyard));

            // Open into Wonder
            game = new TestGame(2).Main();
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            var guard = game.Put(1, Bear);
            Play(game, 0, game.Put(0, Real("Open into Wonder"), ZoneType.Hand), "UUCC", null, 2, On(one), On(two));
            Finish(game);
            hand = game.Player(0).Hand.Count;
            game.Attack((one, At(1)), (two, At(1)));
            game.PassAround();
            Assert.That(CanBlock(game, guard, one), Is.False);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2));

            // Aurelia's Fury
            game = new TestGame(3).Main();
            foe = game.Put(1, Named("Foe", 9, 9));
            Play(game, 0, game.Put(0, Real("Aurelia's Fury"), ZoneType.Hand), "RWCC", null, 2, On(foe), At(2));
            Finish(game);
            Assert.That((foe.IsTapped, foe.DamageMarked, game.Player(2).Life), Is.EqualTo((true, 1, 39)));
            Assert.That((Castable(game, 1), Castable(game, 2)), Is.EqualTo(("instant", "")));
        }

        [Test]
        public void MoreArtifactsAndLandsOfLessPlayedDecks()
        {
            void Race(TestGame of)
            {
                of.Notice();
                Assert.That(of.Player(0).Speed, Is.EqualTo(1));
                of.Player(0).Speed = 4;
                of.Put(0, Forest);
            }

            // Starting Column, Aether Syphon, Burnout Bashtronaut, Perilous Snare, Nesting Bot, Kickoff Celebrations, Gas Guzzler, Zahur
            var game = new TestGame(3).Main();
            var column = game.Put(0, Real("Starting Column"));
            Assert.That(CanUse(game, column, "Draw two"), Is.False);
            var syphon = game.Put(0, Real("Aether Syphon"));
            var (goblin, bot) = (game.Put(0, Real("Burnout Bashtronaut")), game.Put(0, Real("Nesting Bot")));
            var snare = game.Put(0, Real("Perilous Snare"));
            var (party, guzzler) = (game.Put(0, Real("Kickoff Celebrations")), game.Put(0, Real("Gas Guzzler")));
            game.Put(0, Real("Zahur, Glory's Past"));
            game.GiveMana(0, "B");
            Assert.That((goblin.HasKeyword(Keyword.DoubleStrike), bot.Power, CanUse(game, snare), CanUse(game, party), CanUse(game, guzzler)), Is.EqualTo((false, 1, false, false, false)));
            Race(game);
            Assert.That((goblin.HasKeyword(Keyword.DoubleStrike), bot.Power), Is.EqualTo((true, 2)));
            var (hand, libraries) = (game.Player(0).Hand.Count, game.State.Players.Select(p => p.Library.Count).ToList());
            Spend(game, column, "Draw two", "");
            Assert.That((game.Player(0).Hand.Count - hand, column.Zone), Is.EqualTo((1, ZoneType.Graveyard)));
            Assert.That(string.Join(",", game.State.Players.Select(p => libraries[p.PlayerId] - p.Library.Count)), Is.EqualTo("2,4,4"), "Each card that you draw mills two.");
            Spend(game, snare, "+1/+1 counter", "", On(goblin));
            Assert.That(Counters(goblin), Is.EqualTo(1));
            var late = game.Put(0, Bear);
            Spend(game, party, "gain haste", "");
            Assert.That((late.HasKeyword(Keyword.Haste), party.Zone), Is.EqualTo((true, ZoneType.Graveyard)));
            hand = game.Player(0).Hand.Count;
            Spend(game, guzzler, "Draw a card", "", null, "Bear");
            Assert.That((game.Player(0).Hand.Count - hand, late.Zone, Tokens(game, 0, "Zombie")), Is.EqualTo((1, ZoneType.Graveyard, 1)));
            Assert.That(game.Player(0).Battlefield.Single(c => c.IsToken).IsTapped, Is.True);

            // Footfall Crater, Tarmogoyf Nest
            game = new TestGame(2).Main();
            var land = game.Put(0, Forest);
            var bear = game.Put(0, Bear);
            Equip(game, 0, Real("Footfall Crater"), land);
            Equip(game, 0, Real("Tarmogoyf Nest"), land);
            Spend(game, land, "haste", "", On(bear));
            Assert.That((bear.HasKeyword(Keyword.Haste), bear.HasKeyword(Keyword.Trample)), Is.EqualTo((true, true)));
            land.IsTapped = false;
            game.Put(0, Forest, ZoneType.Graveyard);
            game.Put(1, Spell("instant"), ZoneType.Graveyard);
            Spend(game, land, "Tarmogoyf", "GC");
            var goyf = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((goyf.Name, goyf.Power, goyf.Toughness), Is.EqualTo(("Tarmogoyf", 2, 3)));

            // Chalice of Death, Eriette's Tempting Apple, Pyrite Spellbomb
            game = new TestGame(2).Main();
            var chalice = Turned(game, 0, Two("Chalice of Life"));
            Spend(game, chalice, "loses 5", "", At(1));
            var apple = game.Put(0, Real("Eriette's Tempting Apple"));
            Spend(game, apple, "loses 3", "CC", At(1));
            Assert.That((game.Player(1).Life, apple.Zone), Is.EqualTo((32, ZoneType.Graveyard)));
            hand = game.Player(0).Hand.Count;
            Spend(game, game.Put(0, Real("Pyrite Spellbomb")), "Draw a card", "C");
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));

            // Guild Summit, Ice-Fang Coatl, Arcum's Astrolabe
            game = new TestGame(2).Main();
            game.Put(0, Real("Guild Summit"));
            hand = game.Player(0).Hand.Count;
            game.Submit(new PlayLand(0, game.Put(0, MockDecks.Card("Arch", "", "Land \u2014 Gate", "{T}: Add {C}."), ZoneType.Hand).InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(1));
            var coatl = game.Put(0, Real("Ice-Fang Coatl"));
            for (var i = 0; i < 2; i++) game.Put(0, MockDecks.Card("Snow Forest", "", "Basic Snow Land \u2014 Forest", ""));
            Assert.That(coatl.HasKeyword(Keyword.Deathtouch), Is.False);
            var snowLand = game.Put(0, MockDecks.Card("Snow Forest", "", "Basic Snow Land \u2014 Forest", ""));
            Assert.That(coatl.HasKeyword(Keyword.Deathtouch), Is.True);
            hand = game.Player(0).Hand.Count;
            var astrolabe = game.Put(0, Real("Arcum's Astrolabe"), ZoneType.Hand);
            game.GiveMana(0, "C");
            game.AssertRejected(new CastSpell(0, astrolabe.InstanceId), "mana");
            game.Submit(new TapForMana(0, snowLand.InstanceId));
            game.Submit(new CastSpell(0, astrolabe.InstanceId));
            Finish(game);
            Assert.That((astrolabe.Zone, game.Player(0).ManaPool.Total, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Battlefield, 1, 1)), "Only snow mana pays for it.");

            // Essence Anchor
            game = new TestGame(2).Main();
            var anchor = game.Put(0, Real("Essence Anchor"));
            Assert.That(CanUse(game, anchor), Is.False);
            Effects(game).MoveCards(new[] { game.Put(0, Bear, ZoneType.Graveyard).InstanceId }, ZoneType.Hand);
            Spend(game, anchor, "Zombie", "");
            Assert.That(Tokens(game, 0, "Zombie Druid"), Is.EqualTo(1));

            // Etched Oracle, Conqueror's Foothold, Wizard's Rockets, Edgewall Inn
            game = new TestGame(2).Main();
            var oracle = Play(game, 0, Real("Etched Oracle"), "WUBR");
            Finish(game);
            Assert.That(Counters(oracle), Is.EqualTo(4));
            Effects(game).AddCounters(oracle.InstanceId, CounterType.PlusOnePlusOne, 1);
            hand = game.Player(1).Hand.Count;
            Spend(game, oracle, "draws three", "C", At(1));
            Assert.That((Counters(oracle), game.Player(1).Hand.Count - hand), Is.EqualTo((1, 3)));
            var foothold = Turned(game, 0, Two("Conqueror's Galleon"));
            hand = game.Player(0).Hand.Count;
            Spend(game, foothold, "then discard", "CC");
            foothold.IsTapped = false;
            Spend(game, foothold, "Draw a card.", "CCCC");
            foothold.IsTapped = false;
            var ring = game.Put(0, Artifact("Ring"), ZoneType.Graveyard);
            Spend(game, foothold, "Return target card", "CCCCCC", On(ring));
            Assert.That((game.Player(0).Hand.Count - hand, ring.Zone), Is.EqualTo((2, ZoneType.Hand)));
            var rockets = game.Put(0, Real("Wizard's Rockets"));
            game.Player(0).ManaPool.Clear();
            game.GiveMana(0, "CC");
            hand = game.Player(0).Hand.Count;
            var tap = LegalActionGenerator.GetLegalActions(game.State, 0).Where(a => (a as TapForMana)?.CardId == rockets.InstanceId || (a as ActivateAbility)?.CardId == rockets.InstanceId).ToList();
            Assert.That(tap.Count, Is.GreaterThan(0));
            game.Submit(tap.Last());
            Answer(game, "{R}", "Red");
            Finish(game, "{R}", "Red");
            Assert.That((rockets.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 1)));
            var inn = game.Put(0, Real("Edgewall Inn"));
            var (knight, plain) = (game.Put(0, Two("Smitten Swordmaster"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
            game.Player(0).ManaPool.Clear();
            game.GiveMana(0, "CCC");
            var index = inn.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Adventure"));
            game.AssertRejected(new ActivateAbility(0, inn.InstanceId, index, new[] { On(plain) }), "");
            Spend(game, inn, "Adventure", "", On(knight));
            Assert.That((knight.Zone, inn.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
        }

        [Test]
        public void HeroesOnTheirOtherSide()
        {
            // Ghost-Spider
            var game = new TestGame(2).Main();
            var spider = game.Put(0, Two("Gwen Stacy"));
            Spend(game, spider, "Transform", "URWCC");
            game.GiveMana(0, "");
            Assert.That((spider.Name, CanUse(game, spider)), Is.EqualTo(("Ghost-Spider", false)));
            Effects(game).AddCounters(spider.InstanceId, CounterType.PlusOnePlusOne, 2);
            var top = game.PutOnTop(0, Forest);
            Spend(game, spider, "Exile the top card", "");
            Assert.That((top.Zone, Counters(spider)), Is.EqualTo((ZoneType.Exile, 0)));
            game.Submit(new PlayLand(0, top.InstanceId));
            Finish(game);
            Assert.That((top.Zone, Counters(spider)), Is.EqualTo((ZoneType.Battlefield, 1)));

            // The Incredible Hulk
            game = new TestGame(2).Main();
            var hulk = Turned(game, 0, Two("Bruce Banner"));
            var guards = new[] { game.Put(1, Named("One", 1, 9)), game.Put(1, Named("Two", 1, 9)) };
            Effects(game).DealDamage(guards[0].InstanceId, On(hulk), 1);
            Finish(game);
            Assert.That((Counters(hulk), game.State.Step), Is.EqualTo((1, TurnStep.PrecombatMain)));
            game.Fight(hulk, At(1), guards[0]);
            for (var i = 0; i < 10 && game.State.Step != TurnStep.CombatDamage; i++) game.PassAround();
            Finish(game);
            Assert.That((Counters(hulk), hulk.IsTapped), Is.EqualTo((2, false)));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            game.Fight(hulk, At(1));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.LessThan(40));

            // Cecil, Redeemed Paladin
            game = new TestGame(2).Main();
            var cecil = game.Put(0, Two("Cecil, Dark Knight"));
            game.Player(0).Life = 23;
            Effects(game).DealDamage(cecil.InstanceId, At(1), 2);
            Finish(game);
            Assert.That((cecil.Name, game.Player(0).Life), Is.EqualTo(("Cecil, Dark Knight", 21)));
            cecil.IsTapped = true;
            Effects(game).DealDamage(cecil.InstanceId, At(1), 2);
            Finish(game);
            Assert.That((cecil.Name, cecil.IsTapped), Is.EqualTo(("Cecil, Redeemed Paladin", false)));
            var (bear, home) = (game.Put(0, Bear), game.Put(0, Named("Home", 1, 1)));
            game.Attack((cecil, At(1)), (bear, At(1)));
            Finish(game);
            Assert.That((bear.HasKeyword(Keyword.Indestructible), cecil.HasKeyword(Keyword.Indestructible), home.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, false, false)));

            // Angelic Enforcer
            game = new TestGame(2).Main();
            var angel = game.Put(0, Two("Enduring Angel"));
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, At(0), 50);
            game.Notice();
            Assert.That((angel.Name, game.Player(0).Life, game.State.IsGameOver, angel.Power, angel.Toughness), Is.EqualTo(("Angelic Enforcer", 3, false, 3, 3)));
            game.Attack((angel, At(1)));
            Finish(game);
            Assert.That((game.Player(0).Life, angel.Power), Is.EqualTo((6, 6)));
            Effects(game).DealDamage(game.Put(1, Bear).InstanceId, At(0), 50);
            game.Notice();
            Assert.That(game.State.IsGameOver, Is.True, "It has no other side any more.");
        }

        [Test]
        public void AttackersOfLessPlayedDecks()
        {
            // Angelic Sell-Sword, Wingmate Roc
            foreach (var isStrong in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var angel = game.Put(0, Real("Angelic Sell-Sword"));
                if (isStrong) Effects(game).AddCounters(angel.InstanceId, CounterType.PlusOnePlusOne, 2);
                var hand = game.Player(0).Hand.Count;
                if (isStrong) game.Attack((angel, At(1)));
                Finish(game);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(isStrong ? 1 : 0));
                game.AdvanceTo(TurnStep.PostcombatMain);
                var roc = Play(game, 0, Real("Wingmate Roc"), "WWCCC");
                Finish(game);
                Assert.That((Tokens(game, 0, "Bird"), Tokens(game, 0, "Mercenary")), Is.EqualTo((isStrong ? 1 : 0, 1)), "Raid");
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                var life = game.Player(0).Life;
                game.Attack((angel, At(1)), (roc, At(1)));
                Finish(game);
                Assert.That(game.Player(0).Life - life, Is.EqualTo(2));
            }

            // Ares, God of War
            {
                var game = new TestGame(2).Main();
                var (ares, bear, home) = (game.Put(0, Real("Ares, God of War")), game.Put(0, Bear), game.Put(0, Named("Home", 1, 1)));
                game.AssertRejected(new DeclareAttackers(0), "");
                game.Attack((ares, At(1)), (bear, At(1)));
                Kill(game, bear, home);
                Assert.That((bear.Zone, home.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
            }

            // Totentanz, Swarm Piper
            {
                var game = new TestGame(2).Main();
                var piper = game.Put(0, Real("Totentanz, Swarm Piper"));
                Kill(game, game.Put(0, Bear));
                var rat = game.Player(0).Battlefield.Single(c => c.IsToken);
                rat.SummoningSickness = false;
                game.GiveMana(0, "BC");
                game.AssertRejected(new ActivateAbility(0, piper.InstanceId, 0, new[] { On(rat) }), "");
                game.Attack((rat, At(1)));
                Spend(game, piper, "deathtouch", "BC", On(rat));
                Assert.That(rat.HasKeyword(Keyword.Deathtouch), Is.True);
            }

            // Hot Soup, Thermopod
            {
                var game = new TestGame(2).Main();
                var (bear, guard) = (game.Put(0, Named("Large", 9, 9)), game.Put(1, Bear));
                Equip(game, 0, Real("Hot Soup"), bear);
                game.Attack((bear, At(1)));
                game.PassAround();
                Assert.That(CanBlock(game, guard, bear), Is.False);
                Effects(game).DealDamage(guard.InstanceId, On(bear), 1);
                Finish(game);
                Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
                game.AdvanceTo(TurnStep.PostcombatMain);
                var slug = game.Put(0, Real("Thermopod"));
                var snow = game.Put(0, MockDecks.Card("Snow Mountain", "", "Basic Snow Land \u2014 Mountain", ""));
                game.GiveMana(0, "R");
                game.AssertRejected(new ActivateAbility(0, slug.InstanceId, slug.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("haste")), new GameTarget[0]), "");
                game.Submit(new TapForMana(0, snow.InstanceId));
                Spend(game, slug, "haste", "");
                Assert.That(slug.HasKeyword(Keyword.Haste), Is.True);
            }
        }

        [Test]
        public void SliversWolvesAndGiftsThatStay()
        {
            // Pulmonic Sliver
            foreach (var answer in new[] { "on top", "Let it go" })
            {
                var game = new TestGame(2).Main();
                var (sliver, theirs) = (game.Put(0, Real("Pulmonic Sliver")), game.Put(1, Named("Crawler", 1, 1, "Sliver")));
                Assert.That(theirs.HasKeyword(Keyword.Flying), Is.True);
                Effects(game).Destroy(new[] { theirs.InstanceId });
                Finish(game, answer);
                Assert.That((theirs.Zone, game.Player(1).Library[0] == theirs), Is.EqualTo(answer == "on top" ? (ZoneType.Library, true) : (ZoneType.Graveyard, false)));
                var token = Effects(game).CreateTokens(0, MockDecks.Creature("Grub", "", "Sliver", 1, 1), 1, false).First();
                Effects(game).Destroy(new[] { token });
                Finish(game, answer);
                Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(0));
            }

            // Immerwolf
            {
                var game = new TestGame(2).Main();
                var wolf = game.Put(0, Two("Duskwatch Recruiter"));
                var immerwolf = game.Put(0, Real("Immerwolf"));
                game.AdvanceTo(TurnStep.Upkeep, 1);
                Finish(game);
                Assert.That((wolf.Name, wolf.Power), Is.EqualTo(("Krallenhorde Howler", 4)), "A Human can transform.");
                for (var i = 0; i < 2; i++) CastFree(game, 1);
                Finish(game);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game);
                Assert.That(wolf.Name, Is.EqualTo("Krallenhorde Howler"), "A werewolf that is no Human cannot.");
                Kill(game, immerwolf);
                for (var i = 0; i < 2; i++) CastFree(game, 0);
                Finish(game);
                game.AdvanceTo(TurnStep.Upkeep, 1);
                Finish(game);
                Assert.That(wolf.Name, Is.EqualTo("Duskwatch Recruiter"));
            }

            // Demonic Gifts
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(1, Bear);
                Take(game, 0, bear);
                Play(game, 0, Real("Demonic Gifts"), "BC", On(bear));
                Finish(game);
                Assert.That(bear.Power, Is.EqualTo(4));
                Kill(game, bear);
                Assert.That((bear.Zone, bear.ControllerId, bear.Power), Is.EqualTo((ZoneType.Battlefield, 1, 2)));
                Kill(game, bear);
                Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard), "Only that creature has the ability, not the one that came back.");
            }

            // Mister Gutsy, Guru Pathik, Teapot Slinger
            {
                var game = new TestGame(3).Main();
                var (gutsy, guru, bear) = (game.Put(0, Real("Mister Gutsy")), game.Put(0, Real("Guru Pathik")), game.Put(0, Bear));
                Play(game, 0, Spell("equipment"), "C");
                Finish(game);
                Play(game, 0, Spell("aura"), "G", On(bear));
                Finish(game);
                Play(game, 0, Artifact("Ring"), "C");
                Finish(game);
                Assert.That(Counters(gutsy), Is.EqualTo(2));
                Play(game, 0, MockDecks.Card("Altar", "{G}", "Enchantment \u2014 Shrine", ""), "G");
                Finish(game, "Bear");
                Assert.That((Counters(bear), Counters(guru)), Is.EqualTo((1, 0)));
                Kill(game, gutsy);
                Assert.That(Tokens(game, 0, "Junk"), Is.EqualTo(2));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                game.Put(0, Real("Teapot Slinger"));
                Play(game, 0, Artifact("Ring", 3), "CCC");
                Finish(game);
                Assert.That(game.Player(1).Life, Is.EqualTo(40));
                Play(game, 0, Artifact("Ring", 2), "CC");
                Finish(game);
                Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo("40,38,38"));
            }
        }

        [Test]
        public void ElvesZombiesAndAssassins()
        {
            // Thranduil, the Elvenking
            var game = new TestGame(2).Main();
            var king = game.Put(0, Real("Thranduil, the Elvenking"));
            FillHand(game, 0, 0);
            Play(game, 0, TestCards.WithStats(MockDecks.Card("Prince", "{G}", "Legendary Creature \u2014 Elf", ""), "1", "1"), "G");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((1, 1)));
            game.Put(0, Creature(1, 1, "{G}: You gain 5 life.", "Elf"), ZoneType.Graveyard);
            Spend(game, king, "gain 5", "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(45));

            // Jason Bright, Glowing Prophet
            game = new TestGame(2).Main();
            var jason = game.Put(0, Real("Jason Bright, Glowing Prophet"));
            var (ghoul, bear) = (game.Put(0, Named("Ghoul", 2, 2, "Zombie")), game.Put(0, Bear));
            Effects(game).AddCounters(ghoul.InstanceId, CounterType.PlusOnePlusOne, 1);
            var hand = game.Player(0).Hand.Count;
            Spend(game, jason, "+1/+1 counter", "CC", On(bear), "Ghoul");
            Assert.That((Counters(bear), bear.HasKeyword(Keyword.Flying), ghoul.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((1, true, ZoneType.Graveyard, 1)));

            // Bonecache Overseer
            game = new TestGame(2).Main();
            var overseer = game.Put(0, Real("Bonecache Overseer"));
            var dead = Enumerable.Range(0, 3).Select(i => game.Put(0, Bear, ZoneType.Graveyard)).ToList();
            Effects(game).MoveCards(dead.Take(2).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            Assert.That(CanUse(game, overseer), Is.False);
            Effects(game).MoveCards(new[] { dead[2].InstanceId }, ZoneType.Exile);
            hand = game.Player(0).Hand.Count;
            Spend(game, overseer, "Draw a card", "");
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((1, 39)));
            game = new TestGame(2).Main();
            overseer = game.Put(0, Real("Bonecache Overseer"));
            game.Cast(0, Sorcery("Create a Food token."), "G");
            Finish(game);
            Assert.That(CanUse(game, overseer), Is.False);
            Spend(game, game.Player(0).Battlefield.Single(c => c.IsToken), "gain 3", "CC");
            Assert.That(CanUse(game, overseer), Is.True);

            // Termination Facilitator, Gruesome Slaughter
            game = new TestGame(2).Main();
            var killer = game.Put(0, Real("Termination Facilitator"));
            var (foe, other) = (game.Put(1, Named("Foe", 9, 9)), game.Put(1, Named("Other", 9, 9)));
            Spend(game, killer, "bounty", "", On(foe));
            Play(game, 0, Real("Gruesome Slaughter"), "CCCCCC");
            Finish(game);
            var golem = game.Put(0, TestCards.WithStats(MockDecks.Card("Golem", "{2}", "Artifact Creature \u2014 Golem", ""), "2", "2"));
            Assert.That((CanUse(game, golem), CanUse(game, killer)), Is.EqualTo((false, false)), "Only the creatures that were there.");
            game = new TestGame(2).Main();
            killer = game.Put(0, Real("Termination Facilitator"));
            (foe, other) = (game.Put(1, Named("Foe", 9, 9)), game.Put(1, Named("Other", 9, 9)));
            var golems = Enumerable.Range(0, 2).Select(i => game.Put(0, TestCards.WithStats(MockDecks.Card("Golem", "{2}", "Artifact Creature \u2014 Golem", ""), "2", "2"))).ToList();
            Spend(game, killer, "bounty", "", On(foe));
            Play(game, 0, Real("Gruesome Slaughter"), "CCCCCC");
            Finish(game);
            Spend(game, golems[0], "damage equal", "", On(foe));
            Spend(game, golems[1], "damage equal", "", On(other));
            Assert.That((foe.Zone, other.Zone, other.DamageMarked), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 2)));

            // Gluttonous Guest, April O'Neil, Writhing Chrysalis, Way of the Paradox
            game = new TestGame(2).Main();
            Play(game, 0, Real("Gluttonous Guest"), "BCC");
            Finish(game);
            Spend(game, game.Player(0).Battlefield.Single(c => c.IsToken), "Draw a card", "C");
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.Put(0, Real("April O'Neil, Live on the Scene"));
            foreach (var type in new[] { "Mutant", "Ninja", "Turtle", "Elf" })
            {
                Play(game, 0, Named("Friend", 1, 1, type), "G");
                Finish(game);
            }
            Assert.That(Tokens(game, 0, "Clue"), Is.EqualTo(3));
            game = new TestGame(2).Main();
            var chrysalis = Play(game, 0, Real("Writhing Chrysalis"), "RGCC");
            Finish(game);
            var spawn = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((spawn.Count, chrysalis.Effective.Colors.Count(c => c != ManaType.C)), Is.EqualTo((2, 0)));
            game.Submit(new TapForMana(0, spawn[0].InstanceId));
            Finish(game);
            Assert.That((Counters(chrysalis), game.Player(0).ManaPool.Total), Is.EqualTo((1, 1)));

            game = new TestGame(2).Main();
            var way = Play(game, 0, Real("Way of the Paradox"), "GCC");
            Finish(game);
            var walker = game.Put(0, Planeswalker(3, "+1: You gain 2 life."));
            Spend(game, walker, "gain 2", "");
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            for (var i = 0; i < 2; i++) game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
        }

        [Test]
        public void SpellsOfLessPlayedDecks()
        {
            // Necrologia
            var game = new TestGame(2).Main();
            var necrologia = game.Put(0, Real("Necrologia"), ZoneType.Hand);
            game.GiveMana(0, "BBCCC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == necrologia.InstanceId), Is.False);
            game.AdvanceTo(TurnStep.EndStep);
            var hand = game.Player(0).Hand.Count;
            Play(game, 0, necrologia, "BBCCC", null, 4);
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((36, 3)));

            // Alchemist's Retrieval
            game = new TestGame(2).Main();
            var (own, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            var retrieval = game.Put(0, Real("Alchemist's Retrieval"), ZoneType.Hand);
            game.GiveMana(0, "U");
            game.AssertRejected(new CastSpell(0, retrieval.InstanceId, 0, new[] { On(theirs) }), "");
            game.Submit(new CastSpell(0, retrieval.InstanceId, 0, new[] { On(own) }));
            Finish(game);
            retrieval = game.Put(0, Real("Alchemist's Retrieval"), ZoneType.Hand);
            PlayFace(game, 0, retrieval, retrieval.PlayableFaces.Last(), "UC", null, null, On(theirs));
            Finish(game);
            Assert.That((own.Zone, theirs.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));

            // Errant, Street Artist copies a copy.
            game = new TestGame(2).Main();
            var errant = game.Put(0, Real("Errant, Street Artist"));
            var spell = Play(game, 0, Instant("You gain 3 life."), "G");
            game.GiveMana(0, "UC");
            Assert.That(CanUse(game, errant), Is.False);
            game.Cast(0, Instant("Copy target instant or sorcery spell you control. You may choose new targets for the copy."), "G", On(spell));
            game.PassAround();
            var copy = game.State.Stack.Last();
            game.GiveMana(0, "UC");
            var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == errant.InstanceId);
            game.Submit(action);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(49), "The spell, its copy and a copy of the copy.");

            // Critical Hit
            var returned = false;
            for (var i = 0; i < 60 && !returned; i++)
            {
                game = new TestGame(2).Main();
                for (var j = 0; j < i; j++)
                {
                    game.Cast(0, Instant("Flip a coin. If you win the flip, you gain 1 life."), "G");
                    Finish(game);
                }
                var hit = game.Put(0, Real("Critical Hit"), ZoneType.Graveyard);
                game.Cast(0, Sorcery("Roll a d20. You gain life equal to the result."), "G");
                var life = game.Player(0).Life;
                Finish(game);
                var roll = game.Player(0).Life - life;
                Assert.That(hit.Zone, Is.EqualTo(roll == 20 ? ZoneType.Hand : ZoneType.Graveyard), roll.ToString());
                returned = roll == 20;
            }
            Assert.That(returned, Is.True);

            // Mawloc exiles what dies in the fight.
            game = new TestGame(2).Main();
            var foe = game.Put(1, Named("Foe", 1, 3));
            Play(game, 0, game.Put(0, Real("Mawloc"), ZoneType.Hand), "RGCC", null, 2);
            Finish(game, "Foe");
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void AValeyardVotesTwice()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("The Valeyard"));
            var vote = Sorcery("Each player votes for grace or condemnation. If grace gets more votes, you gain 5 life. If condemnation gets more votes or the vote is tied, you lose 5 life.");
            game.Cast(0, vote, "G");
            while (game.State.PendingChoice == null && game.State.Stack.Count > 0) game.PassAround();
            var votes = 0;
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++)
            {
                var isOwn = game.State.DecisionPlayerId == 0;
                if (isOwn) votes++;
                game.Choose(game.Options.FindIndex(o => o.IndexOf(isOwn ? "grace" : votes < 3 && game.State.DecisionPlayerId == 1 ? "condemnation" : "grace", System.StringComparison.OrdinalIgnoreCase) >= 0));
            }
            Assert.That((votes, game.Player(0).Life), Is.EqualTo((2, 45)));
        }

        // ---------------------------------------------------------------- Parts of abilities that never did anything: places 5,500 to 10,500

        [Test]
        public void SpellsWithATableOfResults()
        {
            foreach (var roll in new[] { 9, 10, 20 })
            {
                // Myrkul's Edict
                var game = new TestGame(3).Main();
                var foes = new[] { game.Put(1, Named("Small", 1, 1)), game.Put(1, Named("Large", 5, 5)), game.Put(2, Named("Small", 1, 1)), game.Put(2, Named("Large", 5, 5)) };
                game.LoadDice(20, roll);
                Play(game, 0, Real("Myrkul's Edict"), "BC");
                Finish(game, "P2", "Small");
                Assert.That(string.Join(",", foes.Select(f => f.Zone == ZoneType.Battlefield ? "here" : "gone")), Is.EqualTo(roll == 9 ? "here,here,gone,here" : roll == 10 ? "gone,here,gone,here" : "here,gone,here,gone"), "Edict " + roll);

                // Cone of Cold
                game = new TestGame(2).Main();
                var (own, foe) = (game.Put(0, Bear), game.Put(1, Bear));
                game.LoadDice(20, roll);
                Play(game, 0, Real("Cone of Cold"), "UCCC");
                Finish(game);
                var fresh = game.Put(1, Named("Fresh", 1, 1), ZoneType.Hand);
                Assert.That((own.IsTapped, foe.IsTapped), Is.EqualTo((false, true)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Play(game, 1, fresh, "G");
                Finish(game);
                Assert.That((foe.IsTapped, fresh.IsTapped), Is.EqualTo((roll >= 10, roll == 20)), "Cone " + roll);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                var late = Play(game, 1, Named("Late", 1, 1), "G");
                Finish(game);
                Assert.That((foe.IsTapped, late.IsTapped), Is.EqualTo((false, false)));

                // Thunderwave
                game = new TestGame(2).Main();
                (own, foe) = (game.Put(0, Named("Own", 9, 9)), game.Put(1, Named("Foe", 9, 9)));
                game.LoadDice(20, roll);
                Play(game, 0, Real("Thunderwave"), "RRCC");
                Finish(game, "Own", "Yes");
                Assert.That((own.DamageMarked, foe.DamageMarked), Is.EqualTo(roll == 9 ? (3, 3) : roll == 10 ? (0, 3) : (0, 6)), "Thunderwave " + roll);

                // Contact Other Plane
                game = new TestGame(2).Main();
                foreach (var name in new[] { "D", "C", "B", "A" }) game.PutOnTop(0, Artifact(name));
                EmptyHand(game, 0);
                foreach (var name in new[] { "D", "C", "B", "A" }) game.PutOnTop(0, Artifact(name));
                game.LoadDice(20, roll);
                Play(game, 0, Real("Contact Other Plane"), "UCCC");
                Finish(game, "Bottom", "bottom");
                Assert.That((game.Player(0).Hand.Count, game.Player(0).Hand.Any(c => c.Name == "A")), Is.EqualTo((roll == 20 ? 3 : 2, roll == 9)), "Contact " + roll);

                // Recruitment Drive
                game = new TestGame(2).Main();
                game.LoadDice(20, roll);
                Play(game, 0, Real("Recruitment Drive"), "WCC");
                Finish(game);
                Assert.That((Tokens(game, 0, "Soldier"), Tokens(game, 0, "Knight")), Is.EqualTo(roll == 9 ? (2, 0) : (0, roll == 10 ? 2 : 3)), "Drive " + roll);

                // Farideh's Fireball
                game = new TestGame(3).Main();
                foe = game.Put(1, Named("Foe", 9, 9));
                game.LoadDice(20, roll);
                Play(game, 0, Real("Farideh's Fireball"), "RRCCC", On(foe));
                Finish(game);
                Assert.That((foe.DamageMarked, string.Join(",", game.State.Players.Select(p => p.Life))), Is.EqualTo((5, roll == 9 ? "38,38,38" : "40,38,38")), "Fireball " + roll);

                // Earth-Cult Elemental
                game = new TestGame(3).Main();
                foreach (var player in new[] { 0, 1, 2 }) for (var i = 0; i < 3; i++) game.Put(player, Forest);
                game.LoadDice(20, roll);
                Play(game, 0, Real("Earth-Cult Elemental"), "RRCCCC");
                Finish(game, "Forest");
                Assert.That(string.Join(",", game.State.Players.Select(p => p.Battlefield.Count(c => c.Name == "Forest"))), Is.EqualTo(roll == 9 ? "2,2,2" : roll == 10 ? "3,2,2" : "3,1,1"), "Elemental " + roll);
            }
        }

        [Test]
        public void ResultsWithSomethingAdded()
        {
            foreach (var roll in new[] { 13, 14 })
            {
                // Revivify: one creature died this turn.
                var game = new TestGame(2).Main();
                game.Put(0, Named("Old", 1, 1), ZoneType.Graveyard);
                var bear = game.Put(0, Bear);
                Kill(game, bear);
                game.LoadDice(20, roll);
                Play(game, 0, Real("Revivify"), "WCC");
                Finish(game);
                Assert.That((bear.Zone, InZone(game, "Old", ZoneType.Graveyard).Count), Is.EqualTo((roll == 13 ? ZoneType.Hand : ZoneType.Battlefield, 1)), "Revivify " + roll);

                // Danse Macabre: the toughness of 1 counts.
                game = new TestGame(3).Main();
                var (own, foe, other) = (game.Put(0, Named("Own", 1, 1)), game.Put(1, Named("Foe", 3, 3)), game.Put(2, Named("Other", 3, 3)));
                game.LoadDice(20, roll);
                Play(game, 0, Real("Danse Macabre"), "BBCCC");
                Finish(game, "Foe", "Other");
                Assert.That((own.Zone, foe.Zone, foe.ControllerId, other.Zone, other.ControllerId), Is.EqualTo(roll == 13 ? (ZoneType.Graveyard, ZoneType.Battlefield, 0, ZoneType.Graveyard, 2) : (ZoneType.Graveyard, ZoneType.Battlefield, 0, ZoneType.Battlefield, 0)), "Macabre " + roll);

                // Gale's Redirection: the mana value of 1 counts.
                game = new TestGame(2).Main();
                var spell = Play(game, 1, WithFlash("Ring"), "G");
                game.LoadDice(20, roll);
                Play(game, 0, Real("Gale's Redirection"), "UUCCC", On(spell));
                Finish(game);
                Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
                game.Player(0).ManaPool.Clear();
                bool CanCast() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(c => c.CardId == spell.InstanceId);
                Assert.That(CanCast(), Is.EqualTo(roll == 14), "Redirection " + roll);
                game.GiveMana(0, "R");
                Assert.That(CanCast(), Is.True, "Mana of any color.");

                // Diviner's Portent: one card in the hand counts.
                game = new TestGame(2).Main();
                FillHand(game, 0, 1);
                foreach (var name in new[] { "C", "B", "A" }) game.PutOnTop(0, Artifact(name));
                game.LoadDice(20, roll);
                Play(game, 0, game.Put(0, Real("Diviner's Portent"), ZoneType.Hand), "UUUCC", null, 2);
                Finish(game, "Bottom", "bottom");
                Assert.That((game.Player(0).Hand.Count, game.Player(0).Hand.Any(c => c.Name == "A")), Is.EqualTo((3, roll == 13)), "Portent " + roll);
            }
        }

        [Test]
        public void CreaturesThatRollDice()
        {
            foreach (var roll in new[] { 9, 10, 20 })
            {
                // Chaos Channeler
                var game = new TestGame(3).Main();
                var channeler = game.Put(0, Real("Chaos Channeler"));
                game.LoadDice(20, roll);
                game.Attack((channeler, At(1)));
                Finish(game);
                game.AdvanceTo(TurnStep.PostcombatMain);
                var count = roll == 9 ? 1 : roll == 10 ? 2 : 3;
                Assert.That((game.Player(0).Exile.Count, LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Count(l => game.State.GetCard(l.CardId).Zone == ZoneType.Exile)), Is.EqualTo((count, count)), "Channeler " + roll);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 2);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Count(l => game.State.GetCard(l.CardId).Zone == ZoneType.Exile), Is.EqualTo(0), "Only this turn.");

                // Iron Mastiff
                game = new TestGame(3).Main();
                var mastiff = game.Put(0, Real("Iron Mastiff"));
                game.LoadDice(20, roll);
                game.Attack((mastiff, At(1)));
                Finish(game);
                Assert.That(string.Join(",", game.State.Players.Select(p => p.Life)), Is.EqualTo(roll == 9 ? "36,40,40" : roll == 10 ? "40,36,40" : "40,36,36"), "Mastiff " + roll);

                // Lightfoot Rogue
                game = new TestGame(2).Main();
                var rogue = game.Put(0, Real("Lightfoot Rogue"));
                game.LoadDice(20, roll);
                game.Attack((rogue, At(1)));
                Finish(game);
                Assert.That((rogue.Power, rogue.HasKeyword(Keyword.Deathtouch), rogue.HasKeyword(Keyword.FirstStrike)), Is.EqualTo((roll == 9 ? 2 : roll == 10 ? 3 : 5, true, roll == 20)), "Rogue " + roll);
            }
            foreach (var roll in new[] { 3, 4, 5, 6 })
            {
                var game = new TestGame(2).Main();
                var house = game.Put(0, Real("Mr. House, President and CEO"));
                game.GiveMana(0, "CCCC");
                game.Use(0, house, "Roll a six-sided");
                game.LoadDice(6, roll);
                Finish(game);
                Assert.That((Tokens(game, 0, "Robot"), Tokens(game, 0, "Treasure")), Is.EqualTo((roll >= 4 ? 1 : 0, roll == 6 ? 1 : 0)), roll.ToString());
            }

            // Two dice for two players, and only the highest counts.
            var both = new TestGame(3).Main();
            var (dog, bear) = (both.Put(0, Real("Iron Mastiff")), both.Put(0, Bear));
            both.Attack((dog, At(1)), (bear, At(2)));
            Finish(both);
            Assert.That(both.State.History.Count(e => e.Type == TriggerType.RollsDie), Is.EqualTo(1), "The other roll never happened.");
        }

        [Test]
        public void CounterspellsWithTwoOutcomes()
        {
            var bird = Sized("{U}", "Creature \u2014 Bird");
            string Paid(string name, string mana, int price, int[] modes = null, System.Action<TestGame> prepare = null)
            {
                string With(int left) => Answered(Real(name), mana, Spell("sorcery"), new string('C', left), modes, prepare);
                return name + ": " + With(price - 1) + " " + With(price);
            }
            var results = new[]
            {
                Paid("Quandrix Charm", "GU", 2, new[] { 0 }), Paid("Don't Make a Sound", "UC", 2), Paid("Divert Disaster", "UC", 2), Paid("Confounding Riddle", "UCC", 4, new[] { 1 }), Paid("Temur Charm", "GUR", 3, new[] { 1 }),
                Paid("Dispelling Exhale", "UC", 2), Paid("Confusticate and Bebother", "UCC", 4, new[] { 0 }), Paid("Supreme Will", "UCC", 3, new[] { 0 }), Paid("Metallic Rebuke", "UCC", 3),
                Paid("Circular Logic", "UCC", 2, null, g => { for (var i = 0; i < 2; i++) g.Put(1, Forest, ZoneType.Graveyard); }),
                "lair: " + Answered(Real("You Find the Villains' Lair"), "UUC", bird, "CCCC", new[] { 0 }), "refusal: " + Answered(Real("Artistic Refusal"), "UUCCCC", bird, "CCCC", new[] { 0 }),
                "gyre: " + Answered(Real("Spellgyre"), "UUCC", bird, "CCCC", new[] { 0 }), "rebuff: " + Answered(Real("Urza's Rebuff"), "UUC", bird, "CCCC", new[] { 0 }), "twist: " + Answered(Real("Twist Reality"), "UUC", bird, "CCCC", new[] { 0 }),
                "get out, creature: " + Answered(Real("Get Out"), "UU", bird, "", new[] { 0 }), "get out, artifact: " + Answered(Real("Get Out"), "UU", Sized("{2}"), "", new[] { 0 }), "get out, enchantment: " + Answered(Real("Get Out"), "UU", Spell("enchantment"), "", new[] { 0 }),
                "obscura, sorcery: " + Answered(Real("Obscura Charm"), "WUB", Spell("sorcery"), "", new[] { 1 }), "obscura, creature: " + Answered(Real("Obscura Charm"), "WUB", bird, "", new[] { 1 }),
                "dimir, sorcery: " + Answered(Real("Dimir Charm"), "UB", Spell("sorcery"), "", new[] { 0 }), "dimir, instant: " + Answered(Real("Dimir Charm"), "UB", Spell("instant"), "", new[] { 0 }),
            };
            Assert.That(string.Join("\n", results), Is.EqualTo(string.Join("\n",
                "Quandrix Charm: countered resolved", "Don't Make a Sound: countered resolved", "Divert Disaster: countered resolved", "Confounding Riddle: countered resolved", "Temur Charm: countered resolved",
                "Dispelling Exhale: countered resolved", "Confusticate and Bebother: countered resolved", "Supreme Will: countered resolved", "Metallic Rebuke: countered resolved", "Circular Logic: countered resolved",
                "lair: countered", "refusal: countered", "gyre: countered", "rebuff: countered", "twist: countered", "get out, creature: countered", "get out, artifact: illegal", "get out, enchantment: countered",
                "obscura, sorcery: countered", "obscura, creature: illegal", "dimir, sorcery: countered", "dimir, instant: illegal")));
        }

        [Test]
        public void WhatThesePricesAreAbout()
        {
            // Condescend and Spectral Denial with X, and Dispelling Exhale with a Dragon
            foreach (var (name, mana, isFree) in new[] { ("Condescend", "UCCC", false), ("Spectral Denial", "UCCC", false), ("Spectral Denial", "UC", true), ("Dispelling Exhale", "UC", false) })
            {
                foreach (var left in new[] { 2, 3, 4 })
                {
                    var game = new TestGame(2).Main();
                    if (isFree) for (var i = 0; i < 2; i++) game.Put(1, Named("Giant", 4, 4));
                    if (name[0] == 'D') game.Put(1, Named("Whelp", 1, 1, "Dragon"));
                    var spell = Play(game, 0, Artifact("Ring"), "C");
                    game.GiveMana(0, new string('C', left));
                    var card = game.Put(1, Real(name), ZoneType.Hand);
                    game.GiveMana(1, mana);
                    HandOver(game, 1);
                    game.Submit(new CastSpell(1, card.InstanceId, 0, new[] { On(spell) }, x: name[0] == 'D' ? (int?)null : 3));
                    Answer(game, "behold", "Behold", "Whelp");
                    Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(0), name);
                    Finish(game, "Pay", "Yes");
                    Assert.That(spell.Zone, Is.EqualTo(left >= (name[0] == 'D' ? 4 : 3) ? ZoneType.Battlefield : ZoneType.Graveyard), name + " " + left);
                }
            }

            // What happens to those who pay
            foreach (var name in new[] { "Don't Make a Sound", "Divert Disaster" })
            {
                foreach (var left in new[] { 0, 2 })
                {
                    var game = new TestGame(2).Main();
                    for (var i = 0; i < 2; i++) game.PutOnTop(1, Forest);
                    var spell = Play(game, 0, Artifact("Ring"), "C");
                    game.GiveMana(0, new string('C', left));
                    Play(game, 1, Real(name), "UC", On(spell));
                    Finish(game, "Pay", "Yes", "Graveyard", "graveyard");
                    Assert.That((game.Player(1).Graveyard.Count, Tokens(game, 1, "Lander")), Is.EqualTo((left == 2 && name[0] == 'D' && name[1] == 'o' ? 3 : 1, left == 2 && name[1] == 'i' ? 1 : 0)), name + " " + left);
                }
            }

            // No More Lies exiles, Frilled Mystic may, Obscura Charm returns
            var play = new TestGame(2).Main();
            var ring = Play(play, 0, Artifact("Ring"), "C");
            play.GiveMana(0, "CC");
            Play(play, 1, Real("No More Lies"), "WU", On(ring));
            Finish(play);
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Exile));
            foreach (var answer in new[] { "Yes", "No" })
            {
                play = new TestGame(2).Main();
                ring = Play(play, 0, Artifact("Ring"), "C");
                Play(play, 1, Real("Frilled Mystic"), "GGUU");
                Finish(play, answer);
                Assert.That(ring.Zone, Is.EqualTo(answer == "Yes" ? ZoneType.Graveyard : ZoneType.Battlefield));
            }
            play = new TestGame(2).Main();
            var gold = play.Put(0, Colored("WU"), ZoneType.Graveyard);
            PlayModes(play, 0, Real("Obscura Charm"), "WUB", new[] { 0 }, On(gold));
            Finish(play);
            Assert.That((gold.Zone, gold.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));

            // Frost Titan
            foreach (var left in new[] { 1, 2 })
            {
                foreach (var isAbility in new[] { false, true })
                {
                    play = new TestGame(2).Main();
                    var titan = play.Put(1, Real("Frost Titan"));
                    if (isAbility)
                    {
                        play.GiveMana(0, new string('C', left));
                        play.Use(0, play.Put(0, MockDecks.Card("Wand", "{1}", "Artifact", "{0}: Target creature gets -1/-1 until end of turn.")), "-1/-1", On(titan));
                    }
                    else Play(play, 0, Instant("Target creature gets -1/-1 until end of turn."), "G" + new string('C', left), On(titan));
                    Finish(play, "Pay", "Yes");
                    Assert.That(titan.Power, Is.EqualTo(left == 2 ? 5 : 6), left + " " + isAbility);
                }
            }
        }

        [Test]
        public void DiscardTwoUnlessYouDiscardACreature()
        {
            foreach (var (definition, mana) in new[] { (Real("Winternight Stories"), "UCC"), (Real("Thirst for Identity"), "UCC") })
            {
                foreach (var (hasCreature, answer) in new[] { (false, "creature"), (true, "creature"), (true, "Don't") })
                {
                    var game = new TestGame(2).Main();
                    EmptyHand(game, 0);
                    var bear = hasCreature ? game.Put(0, Bear, ZoneType.Hand) : null;
                    Play(game, 0, definition, mana);
                    Finish(game, answer, "Forest");
                    var isEnough = hasCreature && answer == "creature";
                    Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count, bear?.Zone), Is.EqualTo((isEnough ? 3 : hasCreature ? 2 : 1, isEnough ? 2 : 3, !hasCreature ? (ZoneType?)null : isEnough ? ZoneType.Graveyard : ZoneType.Hand)), $"{definition.Name} {hasCreature} {answer}");
                }
            }
        }

        [Test]
        public void ArtifactsThatCount()
        {
            // Aether Vial
            foreach (var answer in new[] { "Yes", "No" })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var vial = game.Put(0, Real("Aether Vial"));
                var (bear, giant) = (game.Put(0, Bear, ZoneType.Hand), game.Put(0, Named("Giant", 5, 5), ZoneType.Hand));
                for (var i = 0; i < 2; i++)
                {
                    game.AdvanceTo(TurnStep.Upkeep, 1);
                    game.AdvanceTo(TurnStep.Upkeep, 0);
                    Finish(game, "Yes");
                }
                Assert.That(vial.GetCounters("charge"), Is.EqualTo(2));
                game.Use(0, vial, "from your hand onto");
                game.ResolveStack();
                Assert.That(game.Options.Any(o => o.Contains("Giant")), Is.False);
                Finish(game, answer);
                Assert.That((bear.Zone, giant.Zone), Is.EqualTo((answer == "Yes" ? ZoneType.Battlefield : ZoneType.Hand, ZoneType.Hand)));
            }

            // Hourglass of the Lost
            foreach (var x in new[] { 1, 2 })
            {
                var game = new TestGame(2).Main();
                var glass = game.Put(0, Real("Hourglass of the Lost"));
                for (var i = 0; i < 2; i++)
                {
                    Assert.That(ManaFrom(game, glass), Is.EqualTo("W"));
                    Effects(game).SetTapped(glass.InstanceId, false);
                }
                var cards = new[] { Artifact("One"), Artifact("Other", 1), Bear, Forest, Sorcery("Draw a card.", "{1}"), Artifact("Two", 2) }.Select(c => game.Put(0, c, ZoneType.Graveyard)).ToList();
                var foe = game.Put(1, Artifact("Foe"), ZoneType.Graveyard);
                Assert.That(glass.GetCounters("time"), Is.EqualTo(2));
                game.Submit(new ActivateAbility(0, glass.InstanceId, glass.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Return")), x: x));
                Finish(game);
                Assert.That((string.Join(",", cards.Select(c => c.Zone == ZoneType.Battlefield ? 1 : 0)), glass.Zone, foe.Zone), Is.EqualTo((x == 1 ? "1,1,0,0,0,0" : "0,0,1,0,0,1", ZoneType.Exile, ZoneType.Graveyard)));
            }

            // The Celestus
            var play = new TestGame(2).Main();
            var celestus = Play(play, 0, Real("The Celestus"), "CCC");
            Finish(play);
            Assert.That((play.State.IsNight.Value, play.Player(0).Life), Is.EqualTo((false, 40)), "It becomes day, but no night has ended.");
            EmptyHand(play, 0);
            Spend(play, celestus, "becomes night", "CCC", null, "Yes");
            Assert.That((play.State.IsNight.Value, play.Player(0).Life, play.Player(0).Graveyard.Count), Is.EqualTo((true, 41, 1)));
            Effects(play).SetTapped(celestus.InstanceId, false);
            Spend(play, celestus, "becomes night", "CCC", null, "No");
            Assert.That((play.State.IsNight.Value, play.Player(0).Life, play.Player(0).Graveyard.Count), Is.EqualTo((false, 42, 1)));

            // Exploding Barrel
            play = new TestGame(2).Main();
            var (barrel, target) = (play.Put(0, Real("Exploding Barrel")), play.Put(1, Named("Hydra", 9, 21)));
            for (var i = 0; i < 3; i++)
            {
                Assert.That(ManaFrom(play, barrel, "Red", "{R}").Length, Is.EqualTo(1));
                Effects(play).SetTapped(barrel.InstanceId, false);
            }
            Assert.That(barrel.GetCounters("pressure"), Is.EqualTo(3));
            play.Player(0).ManaPool.Clear();
            play.GiveMana(0, "CCCC");
            Assert.That(CanUse(play, barrel, "20 damage"), Is.False);
            play.Player(0).ManaPool.Clear();
            Spend(play, barrel, "20 damage", "CCCCC", On(target));
            Assert.That((target.DamageMarked, barrel.Zone), Is.EqualTo((20, ZoneType.Graveyard)));
            play.AdvanceTo(TurnStep.PostcombatMain);

            // Puppet Strings
            foreach (var isTapped in new[] { false, true })
            {
                play = new TestGame(2).Main();
                var (strings, foe) = (play.Put(0, Real("Puppet Strings")), play.Put(1, Bear));
                foe.IsTapped = isTapped;
                Spend(play, strings, "tap", "CC", On(foe), isTapped ? "Untap" : "Tap");
                Assert.That((foe.IsTapped, strings.IsTapped), Is.EqualTo((!isTapped, true)));
            }
        }

        [Test]
        public void EarthbentLandsFightAndComeBack()
        {
            // Earth Rumble
            foreach (var fighter in new[] { "Bear", "Forest" })
            {
                var game = new TestGame(2).Main();
                var (land, bear, foe) = (game.Put(0, Forest), game.Put(0, Bear), game.Put(1, Named("Foe", 2, 2)));
                Play(game, 0, game.Put(0, Real("Earth Rumble"), ZoneType.Hand), "GCCC", null, null, On(land));
                Finish(game, fighter);
                Assert.That((foe.Zone, bear.Zone, land.Zone, land.IsTapped, Counters(land)), Is.EqualTo((ZoneType.Graveyard, fighter == "Bear" ? ZoneType.Graveyard : ZoneType.Battlefield, ZoneType.Battlefield, fighter == "Forest", fighter == "Forest" ? 0 : 2)), fighter);
            }

            // The third chapter, a mode, and up to as many as there are Lessons
            foreach (var name in new[] { "The Cave of Two Lovers", "Sandbenders' Storm", "Bumi, King of Three Trials" })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var land = game.Put(0, Forest);
                CardInstance bumi = null;
                if (name[0] == 'T') GoToChapter(game, game.Put(0, Real(name)), 3, "Forest");
                else if (name[0] == 'S')
                {
                    PlayModes(game, 0, Real(name), "WCCC", new[] { 1 }, On(land));
                    Finish(game);
                }
                else
                {
                    for (var i = 0; i < 2; i++) game.Put(0, MockDecks.Card("Lesson", "{1}", "Sorcery \u2014 Lesson", "Draw a card."), ZoneType.Graveyard);
                    bumi = Play(game, 0, Real(name), "GCCCCC");
                    game.ResolveStack();
                    var asked = 0;
                    for (; game.State.PendingChoice?.Type == ChoiceType.Mode && asked < 5; asked++)
                    {
                        var wanted = game.Options.FindIndex(o => o.Contains("Earthbend"));
                        game.Choose(wanted >= 0 ? wanted : game.Options.FindIndex(o => o.Contains("+1/+1")) is int other && other >= 0 ? other : 0);
                    }
                    Finish(game, "Forest");
                }
                Assert.That((land.Power, Counters(land), land.HasKeyword(Keyword.Haste), land.Effective.HasType("Land"), bumi == null ? (int?)null : Counters(bumi)), Is.EqualTo((3, 3, true, true, bumi == null ? (int?)null : 3)), name);
                Kill(game, land);
                Assert.That((land.Zone, land.IsTapped, land.IsCreature), Is.EqualTo((ZoneType.Battlefield, true, false)), name);
            }
        }

        [Test]
        public void LandsThatCostSomething()
        {
            foreach (var name in new[] { "Rupture Spire", "Transguild Promenade", "Archway Commons" })
            {
                foreach (var (mana, answer) in new[] { ("", "Yes"), ("C", "Yes"), ("C", "No") })
                {
                    var game = new TestGame(2).Main();
                    game.GiveMana(0, mana);
                    var land = game.Put(0, Real(name), ZoneType.Hand);
                    game.Submit(new PlayLand(0, land.InstanceId));
                    Assert.That(land.IsTapped, Is.True);
                    game.ResolveStack();
                    if (game.State.PendingChoice != null) Finish(game, answer, answer == "Yes" ? "Pay" : "Sacrifice", answer == "Yes" ? "pay" : "Don't");
                    Assert.That(land.Zone, Is.EqualTo(mana == "C" && answer == "Yes" ? ZoneType.Battlefield : ZoneType.Graveyard), name + mana + answer);
                }
            }

            foreach (var own in new[] { "", "Forest", "Lair" })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var other = own == "" ? null : game.Put(0, own == "Forest" ? Forest : MockDecks.Card("Cave", "", "Land \u2014 Lair", "{T}: Add {C}."));
                var cavern = game.Put(0, Real("Dromar's Cavern"), ZoneType.Hand);
                game.Submit(new PlayLand(0, cavern.InstanceId));
                Finish(game, "Forest");
                Assert.That((cavern.Zone, other?.Zone), Is.EqualTo(own == "Forest" ? (ZoneType.Battlefield, (ZoneType?)ZoneType.Hand) : (ZoneType.Graveyard, own == "" ? (ZoneType?)null : ZoneType.Battlefield)), own);
            }

            // Reality Acid: without it, the permanent is gone, but who sacrifices it is who controls it then.
            foreach (var isTaken in new[] { false, true })
            {
                var game = new TestGame(3).Main();
                var (rock, twin) = (game.Put(1, Artifact("Rock")), game.Put(2, Artifact("Rock")));
                var acid = Play(game, 0, Real("Reality Acid"), "UCC", On(rock));
                Finish(game);
                Assert.That(acid.GetCounters("time"), Is.EqualTo(3));
                if (isTaken) Take(game, 2, rock);
                for (var i = 0; i < 3; i++)
                {
                    Assert.That(rock.Zone, Is.EqualTo(ZoneType.Battlefield));
                    game.AdvanceTo(TurnStep.Upkeep, 1);
                    game.AdvanceTo(TurnStep.Draw, 0);
                }
                Finish(game);
                Assert.That((acid.Zone, rock.Zone, twin.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void AurasAndCopiesThatDoMore()
        {
            // Breath of Fury
            foreach (var hasFriend in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var (bear, breath) = (game.Put(0, Bear), game.Put(0, Real("Breath of Fury")));
                Effects(game).Attach(breath.InstanceId, bear.InstanceId);
                var (friend, tapped) = hasFriend ? (game.Put(0, Named("Friend", 1, 1)), game.Put(0, Named("Tapped", 1, 1))) : (null, null);
                if (hasFriend) tapped.IsTapped = true;
                game.Fight(bear, At(1));
                game.PassAround();
                Finish(game, "Friend");
                Assert.That((bear.Zone, breath.Zone), Is.EqualTo((ZoneType.Graveyard, hasFriend ? ZoneType.Battlefield : ZoneType.Graveyard)));
                if (hasFriend) Assert.That((breath.AttachedToId, tapped.IsTapped), Is.EqualTo(((int?)friend.InstanceId, false)));
                game.AdvanceTo(hasFriend ? TurnStep.DeclareAttackers : TurnStep.PostcombatMain);
                Assert.That((game.State.TurnNumber, game.State.ActivePlayerId), Is.EqualTo((1, 0)));
                if (!hasFriend) continue;
                game.Submit(new DeclareAttackers(0, new AttackDeclaration(friend.InstanceId, At(1)), new AttackDeclaration(tapped.InstanceId, At(1))));
                Assert.That(IsAttacking(game, tapped), Is.True, "Once more.");
            }

            // Wall of Stolen Identity
            var play = new TestGame(2).Main();
            var giant = play.Put(1, Named("Giant", 5, 5));
            var wall = Play(play, 0, Real("Wall of Stolen Identity"), "UCCC");
            Finish(play, "Giant", "Yes");
            Assert.That((wall.Name, wall.Power, wall.Effective.HasType("Wall"), wall.Effective.HasType("Beast"), wall.HasKeyword(Keyword.Defender), giant.IsTapped, wall.IsTapped), Is.EqualTo(("Giant", 5, true, true, true, true, false)));
            play.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(giant.IsTapped, Is.True);
            Kill(play, wall);
            play.AdvanceTo(TurnStep.PrecombatMain, 0);
            play.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(giant.IsTapped, Is.False);

            // Superior Spider-Man
            play = new TestGame(2).Main();
            var bird = play.Put(1, MockDecks.Card("Hawk", "{U}", "Creature \u2014 Bird", "Flying"), ZoneType.Graveyard);
            var spider = Play(play, 0, Real("Superior Spider-Man"), "UBCC");
            Finish(play, "Hawk", "Yes");
            Assert.That((spider.Name, spider.Power, spider.Toughness, spider.HasKeyword(Keyword.Flying), spider.Effective.HasType("Bird"), spider.Effective.HasType("Hero"), spider.Effective.HasType("Legendary"), bird.Zone),
                Is.EqualTo(("Superior Spider-Man", 4, 4, true, true, true, false, ZoneType.Exile)));

            // Theoretical Duplication
            play = new TestGame(2).Main();
            Play(play, 0, Real("Theoretical Duplication"), "UCC");
            Finish(play);
            Play(play, 1, TestCards.WithStats(MockDecks.Card("Hawk", "{U}", "Creature \u2014 Bird", "Flash"), "1", "1"), "U");
            Finish(play);
            Effects(play).CreateTokens(1, Named("Goblin", 1, 1), 1, false);
            Finish(play);
            Play(play, 0, Named("Mine", 1, 1), "G");
            Finish(play);
            Assert.That((Tokens(play, 0), Tokens(play, 0, "Hawk"), Tokens(play, 1)), Is.EqualTo((1, 1, 1)));
            play.AdvanceTo(TurnStep.PrecombatMain, 1);
            Play(play, 1, Named("Late", 1, 1), "G");
            Finish(play);
            Assert.That(Tokens(play, 0), Is.EqualTo(1));
        }

        [Test]
        public void AttackersThatBringSomething()
        {
            // Mastermind Plum
            foreach (var isArtifact in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var (plum, card) = (game.Put(0, Real("Mastermind Plum")), game.Put(1, isArtifact ? Artifact("Ring") : Bear, ZoneType.Graveyard));
                game.Attack((plum, At(1)));
                Finish(game, isArtifact ? "Ring" : "Bear");
                Assert.That((card.Zone, Tokens(game, 0, "Treasure")), Is.EqualTo((ZoneType.Exile, isArtifact ? 1 : 0)));
            }

            // Jin Sakai
            foreach (var mode in new[] { "Standoff", "Ghost" })
            {
                var game = new TestGame(3).Main();
                game.Put(0, Real("Jin Sakai, Ghost of Tsushima"));
                var (bear, wolf, foe) = (game.Put(0, Bear), game.Put(0, Named("Wolf", 2, 2)), game.Put(1, Bear));
                game.Attack((bear, At(1)));
                Finish(game, mode);
                Assert.That((bear.HasKeyword(Keyword.DoubleStrike), CanBlock(game, foe, bear)), Is.EqualTo((mode == "Standoff", mode == "Standoff")), mode);
                game = new TestGame(3).Main();
                game.Put(0, Real("Jin Sakai, Ghost of Tsushima"));
                (bear, wolf) = (game.Put(0, Bear), game.Put(0, Named("Wolf", 2, 2)));
                game.Attack((bear, At(1)), (wolf, At(1)));
                Assert.That(game.State.Stack.Count, Is.EqualTo(0), "Neither is alone.");
            }

            // Craig Boone
            foreach (var answer in new[] { "Yes", "No" })
            {
                var game = new TestGame(2).Main();
                var (boone, bear, foe) = (game.Put(0, Real("Craig Boone, Novac Guard")), game.Put(0, Bear), game.Put(1, Named("Foe", 2, 2)));
                boone.AddCounters("quest", 1);
                game.Attack((boone, At(1)), (bear, At(1)));
                Finish(game, "Foe", answer);
                Assert.That((boone.GetCounters("quest"), foe.Zone, game.Player(1).Life, game.Player(0).Life), Is.EqualTo((3, answer == "Yes" ? ZoneType.Battlefield : ZoneType.Graveyard, answer == "Yes" ? 37 : 40, 43)), answer);
            }

            // Liberty Prime
            foreach (var energy in new[] { 1, 2 })
            {
                foreach (var isBlocking in new[] { false, true })
                {
                    var game = new TestGame(2).Main();
                    var prime = game.Put(isBlocking ? 1 : 0, Real("Liberty Prime, Recharged"));
                    Effects(game).AddPlayerCounters(prime.ControllerId, CounterType.Energy, energy);
                    if (isBlocking) game.Fight(game.Put(0, Bear), At(1), prime);
                    else game.Attack((prime, At(1)));
                    Finish(game, "Yes", "Pay", "pay");
                    Assert.That((prime.Zone, game.Player(prime.ControllerId).GetCounters(CounterType.Energy)), Is.EqualTo((energy == 2 ? ZoneType.Battlefield : ZoneType.Graveyard, energy == 2 ? 0 : 1)));
                }
            }

            // Kessig Naturalist // Lord of the Ulvenwald
            foreach (var isLord in new[] { false, true })
            {
                var game = new TestGame(2).Main();
                var wolf = game.Put(0, Two("Kessig Naturalist"));
                var other = game.Put(0, Named("Wolf", 2, 2, "Wolf"));
                if (isLord) game.Cast(0, Sorcery("It becomes night."), "G");
                Finish(game);
                game.Attack((wolf, At(1)));
                Finish(game, "{G}", "Green", "G");
                game.AdvanceTo(TurnStep.PostcombatMain);
                Assert.That((wolf.Name, other.Power, game.Player(0).ManaPool.Total, game.Player(0).ManaPool[ManaType.G]), Is.EqualTo((isLord ? "Lord of the Ulvenwald" : "Kessig Naturalist", isLord ? 3 : 2, 1, 1)));
                game.AdvanceTo(TurnStep.Upkeep, 1);
                Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
            }

            // Coveted Falcon: what is yours comes back
            var play = new TestGame(2).Main();
            var (falcon, mine, theirs) = (play.Put(0, Real("Coveted Falcon")), play.Put(0, Bear), play.Put(1, Named("Foe", 2, 2)));
            Take(play, 1, mine);
            Assert.That(mine.ControllerId, Is.EqualTo(1));
            play.Attack((falcon, At(1)));
            Finish(play);
            Assert.That((mine.ControllerId, theirs.ControllerId), Is.EqualTo((0, 1)));
            // Turned face up, it gives permanents away, and draws a card for each.
            play = new TestGame(3).Main();
            EmptyHand(play, 0);
            falcon = play.Put(0, Real("Coveted Falcon"));
            var gifts = new[] { play.Put(0, Bear), play.Put(0, Artifact("Ring")), play.Put(0, Artifact("Kept")) };
            Effects(play).TurnFaceDown(falcon.InstanceId);
            Spend(play, falcon, "disguise cost", "UC", null, "P2", "Bear", "Ring", "No target");
            Assert.That((string.Join(",", gifts.Select(c => c.ControllerId)), play.Player(0).Hand.Count, falcon.IsFaceDown), Is.EqualTo(("2,2,0", 2, false)));
        }

        [Test]
        public void WhatHappensInCombatOrToCreaturesThatDie()
        {
            // Azorius Charm and Raze the Effigy
            var game = new TestGame(2).Main();
            var (own, foe) = (game.Put(0, Named("Own", 3, 3)), game.Put(1, Named("Foe", 1, 9)));
            game.Fight(own, At(1), foe);
            PlayModes(game, 0, Real("Raze the Effigy"), "R", new[] { 1 }, On(own));
            Finish(game);
            Assert.That((own.Power, own.Toughness), Is.EqualTo((5, 5)));
            PlayModes(game, 0, Real("Azorius Charm"), "WU", new[] { 2 }, On(foe));
            Finish(game);
            Assert.That(game.Player(1).Library.Last() == foe || game.Player(1).Library.First() == foe, Is.True);
            Play(game, 1, Instant("Draw a card."), "G");
            Finish(game);
            Assert.That(foe.Zone, Is.EqualTo(ZoneType.Hand), "It was on top.");

            // Noxious Assault: each creature that blocks counts, for its own controller.
            game = new TestGame(3).Main();
            var (one, two) = (game.Put(0, Named("One", 2, 2)), game.Put(0, Named("Two", 2, 2)));
            var (first, second, third) = (game.Put(1, Bear), game.Put(1, Bear), game.Put(2, Bear));
            Play(game, 0, Real("Noxious Assault"), "GGCCC");
            Finish(game);
            Assert.That((one.Power, first.Power), Is.EqualTo((4, 2)));
            game.Attack((one, At(1)), (two, At(2)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(first.InstanceId, one.InstanceId), new BlockDeclaration(second.InstanceId, one.InstanceId)));
            if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(2, new BlockDeclaration(third.InstanceId, two.InstanceId)));
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Select(p => p.PoisonCounters)), Is.EqualTo("0,2,1"));

            // Special Move: counters on a creature in combat, and then it throws itself
            game = new TestGame(2).Main();
            (own, foe) = (game.Put(0, Bear), game.Put(1, Named("Foe", 9, 9)));
            var ring = game.Put(1, Artifact("Ring"));
            game.Attack((own, At(1)));
            PlayModes(game, 0, Real("Special Move"), "RCC", new[] { 1, 2 }, On(own), On(own), On(foe));
            Finish(game);
            Assert.That((own.Zone, foe.DamageMarked, ring.Zone), Is.EqualTo((ZoneType.Graveyard, 4, ZoneType.Battlefield)));

            // Vincent's Limit Break
            foreach (var (mode, mana, power) in new[] { (0, "BC", 3), (1, "BCC", 5), (2, "BCCCC", 7) })
            {
                game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                Take(game, 1, bear);
                PlayModes(game, 1, Real("Vincent's Limit Break"), mana, new[] { mode }, On(bear));
                Finish(game);
                Assert.That((bear.Power, bear.Toughness, bear.ControllerId), Is.EqualTo((power, 2, 1)));
                Kill(game, bear);
                Assert.That((bear.Zone, bear.IsTapped, bear.ControllerId, bear.Power), Is.EqualTo((ZoneType.Battlefield, true, 0, 2)));
            }

            // Pia's Revolution
            foreach (var answer in new[] { "Yes", "No" })
            {
                game = new TestGame(2).Main();
                game.Put(0, Real("Pia's Revolution"));
                ring = game.Put(0, Artifact("Ring"));
                Effects(game).CreateTokens(0, Artifact("Token"), 1, false);
                Effects(game).Destroy(game.Player(0).Battlefield.Where(c => c.Effective.HasType("Artifact")).Select(c => c.InstanceId).ToList());
                Finish(game, answer, "P1");
                Assert.That((ring.Zone, game.Player(1).Life), Is.EqualTo(answer == "Yes" ? (ZoneType.Graveyard, 37) : (ZoneType.Hand, 40)), answer);
            }

            // Valentin, Dean of the Vein
            foreach (var mana in new[] { "", "CC" })
            {
                game = new TestGame(2).Main();
                game.Put(0, Two("Valentin, Dean of the Vein"));
                (own, foe) = (game.Put(0, Named("Own", 1, 1)), game.Put(1, Bear));
                game.GiveMana(0, mana);
                Kill(game, own);
                Assert.That((own.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, mana.Length)));
                Effects(game).Destroy(new[] { foe.InstanceId });
                Finish(game, "Yes", "Pay");
                Assert.That((foe.Zone, Tokens(game, 0, "Pest")), Is.EqualTo((ZoneType.Exile, mana.Length / 2)));
                if (mana == "") continue;
                Kill(game, game.Named(0, "Pest").Single());
                Assert.That(game.Player(0).Life, Is.EqualTo(41));
            }

            // Red Hulk
            game = new TestGame(2).Main();
            var (hulk, victim) = (game.Put(0, Real("Red Hulk")), game.Put(1, Named("Foe", 9, 9)));
            hulk.AddCounters(CounterType.PlusOnePlusOne, 1);
            Effects(game).DealDamage(victim.InstanceId, On(hulk), 1);
            Finish(game, "Foe");
            Assert.That((Counters(hulk), victim.DamageMarked), Is.EqualTo((2, 2)));
        }

        [Test]
        public void PermanentsThatKeepGoing()
        {
            // Zimone, Mystery Unraveler
            var game = new TestGame(2).Main();
            game.Put(0, Real("Zimone, Mystery Unraveler"));
            foreach (var card in new[] { Named("C", 3, 3), Named("B", 3, 3), Named("A", 5, 5) }) game.PutOnTop(0, card);
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            Finish(game, "A");
            var hidden = game.Player(0).Battlefield.Single(c => c.IsFaceDown);
            Assert.That((hidden.Power, InZone(game, "B", ZoneType.Graveyard).Count), Is.EqualTo((2, 1)), "It manifests dread.");
            Play(game, 0, Sorcery("Put a land card from your hand onto the battlefield."), "G");
            Finish(game, "Forest", "Turn", "Yes");
            Assert.That((game.Player(0).Battlefield.Count(c => c.IsFaceDown), hidden.Name, hidden.Power), Is.EqualTo((0, "A", 5)));

            // Court of Bounty
            foreach (var isMonarch in new[] { true, false })
            {
                game = new TestGame(2).Main();
                game.Put(0, Real("Court of Bounty"));
                Effects(game).BecomeMonarch(isMonarch ? 0 : 1);
                EmptyHand(game, 0);
                var (bear, forest) = (game.Put(0, Bear, ZoneType.Hand), game.Put(0, Forest, ZoneType.Hand));
                game.AdvanceTo(TurnStep.EndStep, 1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game, "Bear", "Forest", "Yes");
                Assert.That((bear.Zone, forest.Zone, game.Player(0).LandsPlayedThisTurn), Is.EqualTo((isMonarch ? ZoneType.Battlefield : ZoneType.Hand, isMonarch ? ZoneType.Hand : ZoneType.Battlefield, 0)));
            }

            // Ajani, Sleeper Agent
            foreach (var (card, answer, zone) in new[] { (Bear, "", ZoneType.Hand), (Planeswalker(3), "", ZoneType.Hand), (Artifact("Ring"), "Yes", ZoneType.Library), (Artifact("Ring"), "No", ZoneType.Library) })
            {
                game = new TestGame(2).Main();
                var top = game.PutOnTop(0, card);
                game.Use(0, game.Put(0, Real("Ajani, Sleeper Agent")), "Reveal the top");
                Finish(game, answer, answer == "Yes" ? "bottom" : "Leave", answer == "Yes" ? "Bottom" : "top");
                Assert.That(top.Zone, Is.EqualTo(zone));
                if (zone == ZoneType.Hand) continue;
                Play(game, 0, Instant("Draw a card."), "G");
                Finish(game);
                Assert.That(top.Zone, Is.EqualTo(answer == "Yes" ? ZoneType.Library : ZoneType.Hand));
            }

            // Saheeli, Filigree Master
            foreach (var hasArtifact in new[] { true, false })
            {
                game = new TestGame(2).Main();
                var (saheeli, ring) = (game.Put(0, Real("Saheeli, Filigree Master")), hasArtifact ? game.Put(0, Artifact("Ring")) : null);
                var hand = game.Player(0).Hand.Count;
                game.Use(0, saheeli, "Scry 1");
                Finish(game, "Yes", "Ring");
                Assert.That((game.Player(0).Hand.Count - hand, ring?.IsTapped), Is.EqualTo((hasArtifact ? 1 : 0, hasArtifact ? true : (bool?)null)));
            }

            // T-45 Power Armor
            foreach (var counter in new[] { "menace", "trample", "lifelink" })
            {
                game = new TestGame(2).Main();
                var (bear, armor) = (game.Put(0, Bear), Play(game, 0, Real("T-45 Power Armor"), "CC"));
                Finish(game);
                Spend(game, armor, "Equip", "CCC", On(bear));
                bear.IsTapped = true;
                Assert.That((bear.Power, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((5, 2)));
                game.AdvanceTo(TurnStep.Upkeep, 1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Assert.That(bear.IsTapped, Is.True, "It does not untap in the untap step.");
                Finish(game, "Yes", "Pay", counter, char.ToUpperInvariant(counter[0]) + counter.Substring(1));
                Assert.That((bear.IsTapped, bear.GetCounters(counter), game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((false, 1, 1)));
            }

            // Fae Offering
            foreach (var spells in new[] { 1, 2, 3 })
            {
                game = new TestGame(2).Main();
                game.Put(0, Real("Fae Offering"));
                if (spells != 2) Play(game, 0, Bear, "GC");
                Finish(game);
                if (spells != 1) Play(game, 0, Artifact("Ring"), "C");
                Finish(game);
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Assert.That((Tokens(game, 0, "Clue"), Tokens(game, 0, "Food"), Tokens(game, 0, "Treasure")), Is.EqualTo(spells == 3 ? (1, 1, 1) : (0, 0, 0)));
            }

            // Tomb of Horrors Adventurer
            foreach (var isDone in new[] { false, true })
            {
                game = new TestGame(2).Main();
                game.Put(0, Real("Tomb of Horrors Adventurer"));
                if (isDone) game.Player(0).CompletedDungeons.Add("Undercity");
                for (var i = 0; i < 3; i++)
                {
                    Play(game, 0, Instant("You gain 1 life."), "G");
                    Finish(game);
                    Assert.That(game.Player(0).Life, Is.EqualTo(i == 0 ? 41 : 42 + (isDone ? 2 : 1) + i - 1), "Only the second spell.");
                }
            }
        }

        [Test]
        public void ChoicesOfHylda()
        {
            foreach (var mode in new[] { "Elemental", "counter", "Scry" })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var (hylda, foe, tapped) = (game.Put(0, Real("Hylda of the Icy Crown")), game.Put(1, Bear), game.Put(1, Bear));
                tapped.IsTapped = true;
                game.GiveMana(0, "CC");
                Play(game, 0, Sorcery("Tap all creatures your opponents control."), "G");
                Finish(game, "Yes", "Pay", mode);
                Assert.That((foe.IsTapped, hylda.Power, Tokens(game, 0, "Elemental"), game.Player(0).Hand.Count, game.Player(0).ManaPool.Total), Is.EqualTo((true, mode == "counter" ? 4 : 3, mode == "Elemental" ? 1 : 0, mode == "Scry" ? 1 : 0, 1)), mode);
            }
        }

        [Test]
        public void WhatTheTopCardBecomes()
        {
            // Parcelbeast and the N'Yami-Class Mother Ship
            foreach (var (top, answer, zone) in new[] { (Forest, "onto the battlefield", ZoneType.Battlefield), (Forest, "into your hand", ZoneType.Hand), (Bear, "onto the battlefield", ZoneType.Hand) })
            {
                var game = new TestGame(2).Main();
                var card = game.PutOnTop(0, top);
                Spend(game, game.Put(0, Real("Parcelbeast")), "Look at the top", "C", null, answer);
                Assert.That(card.Zone, Is.EqualTo(zone));
            }
            foreach (var (top, answer, zone) in new[] { (Bear, "onto the battlefield", ZoneType.Battlefield), (Bear, "into your hand", ZoneType.Hand), (Sorcery("Draw a card."), "onto the battlefield", ZoneType.Hand) })
            {
                var game = new TestGame(2).Main();
                var card = game.PutOnTop(0, top);
                var (ship, pilot) = (game.Put(0, Real("N'Yami-Class Mother Ship")), game.Put(0, Named("Pilot", 3, 3)));
                game.Use(0, ship, "Crew");
                Finish(game, "Pilot");
                game.Fight(ship, At(1));
                game.PassAround();
                Finish(game, answer);
                Assert.That((game.Player(1).Life, card.Zone), Is.EqualTo((35, zone)));
            }

            // Ice Magic: the owner decides, also when somebody else controls the creature.
            foreach (var (mode, mana) in new[] { (0, "UC"), (1, "UCCC"), (2, "UUCCCCCC") })
            {
                foreach (var answer in new[] { "top", "bottom" })
                {
                    if (mode != 1 && answer == "top") continue;
                    var game = new TestGame(3).Main();
                    var bear = game.Put(1, Bear);
                    Take(game, 2, bear);
                    PlayModes(game, 0, Real("Ice Magic"), mana, new[] { mode }, On(bear));
                    game.ResolveStack();
                    if (mode == 1) Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
                    Finish(game, answer);
                    var library = game.Player(1).Library;
                    Assert.That((bear.Zone, bear.OwnerId), Is.EqualTo((mode == 0 ? ZoneType.Hand : ZoneType.Library, 1)));
                    if (mode != 1) continue;
                    Play(game, 1, Instant("Draw a card."), "G");
                    Finish(game);
                    Assert.That(bear.Zone, Is.EqualTo(answer == "top" ? ZoneType.Hand : ZoneType.Library));
                }
            }

            // Fire Prophecy
            foreach (var answer in new[] { "Bear", "none" })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var (foe, bear) = (game.Put(1, Bear), game.Put(0, Bear, ZoneType.Hand));
                Play(game, 0, Real("Fire Prophecy"), "RC", On(foe));
                Finish(game, answer == "Bear" ? "Yes" : "No", answer, "Bear");
                Assert.That((foe.Zone, bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, answer == "Bear" ? ZoneType.Library : ZoneType.Hand, 1)));
            }

            // Song of Eärendil and Love Song of Night and Day
            var play = new TestGame(3).Main();
            var hands = play.State.Players.Select(p => p.Hand.Count).ToList();
            play.Put(0, Bear);
            GoToChapter(play, play.Put(0, Real("Song of Eärendil")), 3, "Leave", "top");
            Assert.That((play.Player(0).Hand.Count - hands[0], Tokens(play, 0, "Treasure"), Tokens(play, 0, "Bird")), Is.EqualTo((2, 1, 1)));
            Assert.That((play.Named(0, "Bear").Single().HasKeyword(Keyword.Flying), play.Named(0, "Bear").Single().GetCounters("flying"), play.Named(0, "Bird").Single().GetCounters("flying")), Is.EqualTo((true, 1, 0)));
            play = new TestGame(3).Main();
            play.Put(0, Bear);
            GoToChapter(play, play.Put(0, Real("Love Song of Night and Day")), 3, "P2", "Bear");
            Assert.That((string.Join(",", play.State.Players.Select((p, i) => p.Hand.Count - hands[i])), Tokens(play, 0, "Bird"), Counters(play.Named(0, "Bear").Single())), Is.EqualTo(("2,0,2", 1, 1)));
        }

        [Test]
        public void GamblesAndSmallThreats()
        {
            // Goblin Archaeologist and Mogg Assassin, with both sides of the coin
            var seen = new System.Collections.Generic.HashSet<string>();
            for (var i = 0; seen.Count < 4 && i < 40; i++)
            {
                var game = new TestGame(2).Main();
                for (var n = 0; n < i; n++) game.State.Random.Next(2);
                var (goblin, ring) = (game.Put(0, Real("Goblin Archaeologist")), game.Put(1, Artifact("Ring")));
                Spend(game, goblin, "Flip a coin", "R", On(ring));
                var isWon = ring.Zone == ZoneType.Graveyard;
                Assert.That((goblin.Zone, goblin.IsTapped), Is.EqualTo((isWon ? ZoneType.Battlefield : ZoneType.Graveyard, false)));
                seen.Add("goblin " + isWon);

                game = new TestGame(2).Main();
                for (var n = 0; n < i; n++) game.State.Random.Next(2);
                var (assassin, foe, bear) = (game.Put(0, Real("Mogg Assassin")), game.Put(1, Named("Foe", 3, 3)), game.Put(0, Bear));
                game.Submit(new ActivateAbility(0, assassin.InstanceId, 0));
                game.Choose(ChoiceType.Target, "Foe", 0);
                game.Choose(ChoiceType.Target, "Bear", 1);
                Finish(game);
                Assert.That((foe.Zone == ZoneType.Graveyard) != (bear.Zone == ZoneType.Graveyard), Is.True);
                seen.Add("mogg " + (foe.Zone == ZoneType.Graveyard));
            }
            Assert.That(seen.Count, Is.EqualTo(4));

            // Dwarven Scorcher
            foreach (var answer in new[] { "Yes", "No" })
            {
                var game = new TestGame(2).Main();
                var (dwarf, foe) = (game.Put(0, Real("Dwarven Scorcher")), game.Put(1, Named("Foe", 1, 1)));
                game.Use(0, dwarf, "Sacrifice", On(foe));
                game.ResolveStack();
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
                Finish(game, answer);
                Assert.That((dwarf.Zone, foe.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, answer == "Yes" ? ZoneType.Battlefield : ZoneType.Graveyard, answer == "Yes" ? 38 : 40)));
            }

            // Piru, the Volatile
            foreach (var mana in new[] { "", "RWB" })
            {
                var game = new TestGame(2).Main();
                var (piru, bear, legend) = (game.Put(0, Real("Piru, the Volatile")), game.Put(0, Bear), game.Put(1, Legend("Rosa")));
                game.AdvanceTo(TurnStep.EndStep, 1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.GiveMana(0, mana);
                Finish(game, "Yes", "Pay");
                Assert.That((piru.Zone, bear.Zone, legend.Zone, game.Player(0).Life), Is.EqualTo(mana == "" ? (ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield, 47) : (ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield, 40)));
            }

            // Wingcrafter
            var pair = new TestGame(2).Main();
            var wolf = pair.Put(0, Bear);
            var crafter = Play(pair, 0, Real("Wingcrafter"), "U");
            Finish(pair, "Bear", "Yes");
            Assert.That((wolf.HasKeyword(Keyword.Flying), crafter.HasKeyword(Keyword.Flying)), Is.EqualTo((true, true)));
            Take(pair, 1, wolf);
            Assert.That((wolf.HasKeyword(Keyword.Flying), crafter.HasKeyword(Keyword.Flying)), Is.EqualTo((false, false)));
            var late = Play(pair, 0, Named("Late", 1, 1), "G");
            Finish(pair, "Late", "Yes", "Wingcrafter");
            Assert.That((late.HasKeyword(Keyword.Flying), crafter.HasKeyword(Keyword.Flying)), Is.EqualTo((true, true)));
        }

        [Test]
        public void SomebodyElsesCreatureForATurn()
        {
            var wrong = new System.Collections.Generic.List<string>();
            foreach (var (definition, mana, keyword) in new[]
            {
                (Real("Firbolg Flutist"), "RRCCCC", null), (Real("Loki's Scepter"), "RCC", null), (Two("Song-Mad Treachery"), "RRCCC", null), (Real("Involuntary Employment"), "RCCC", null), (Real("Furnace Reins"), "RCC", null),
                (Real("Claim the Firstborn"), "R", null), (Real("Kari Zev's Expertise"), "RRC", null), (Real("Zidane, Tantalus Thief"), "RWCCC", Keyword.Lifelink), (Real("Bloody Betrayal"), "RCC", null), (Real("Vengeful Possession"), "RCC", null),
                (Real("Twisted Fealty"), "RCC", null), (Real("Geyadrone Dihada"), "", null), (Real("Act of Aggression"), "RRCCC", null), (Real("Swooping Pteranodon"), "RWCCC", Keyword.Flying), (Real("Angrath, the Flame-Chained"), "", null),
            })
            {
                var game = new TestGame(3).Main();
                EmptyHand(game, 0);
                var foe = game.Put(1, MockDecks.Creature("Foe", "{1}{G}", "Beast", 4, 9));
                foe.IsTapped = true;
                foe.SummoningSickness = true;
                var isWalker = definition.TypeLine.Contains("Planeswalker");
                var isSpell = definition.TypeLine.Contains("Sorcery") || definition.TypeLine.Contains("Instant");
                if (isWalker)
                {
                    var walker = game.Put(0, definition);
                    game.Use(0, walker, "Gain control of target creature", On(foe));
                }
                else if (definition.Name == "Twisted Fealty") Play(game, 0, definition, mana, On(foe), On(foe));
                else Play(game, 0, definition, mana, isSpell ? new[] { On(foe) } : System.Array.Empty<GameTarget>());
                Finish(game, "Foe", "Yes", "Discard");
                void Check(string what, bool isRight)
                {
                    if (!isRight) wrong.Add(definition.Name + ": " + what);
                }
                Check("control", foe.ControllerId == 0);
                Check("untapped", !foe.IsTapped);
                Check("haste", foe.HasKeyword(Keyword.Haste));
                if (keyword != null) Check(keyword, foe.HasKeyword(keyword));
                Check("Villain", foe.Effective.HasType("Villain") == (definition.Name == "Loki's Scepter"));
                Check("Role", foe.Power == (definition.Name == "Twisted Fealty" ? 5 : 4));
                Check("corruption", foe.GetCounters("corruption") == (definition.Name == "Geyadrone Dihada" ? 1 : 0));
                Check("tokens", Tokens(game, 0) == (new[] { "Involuntary Employment", "Bloody Betrayal", "Twisted Fealty" }.Contains(definition.Name) ? 1 : 0));
                game.Attack((foe, At(2)));
                Finish(game, "Yes");
                game.AdvanceTo(TurnStep.PostcombatMain);
                Check("damage", game.Player(2).Life == 40 - foe.Power);
                Check("myriad", game.Player(1).Life == (definition.Name == "Firbolg Flutist" ? 36 : 40));
                if (definition.Name == "Furnace Reins") Check("treasure", Tokens(game, 0, "Treasure") == 1);
                game.Put(1, Forest);
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game, "Forest", "Yes");
                if (definition.Name == "Swooping Pteranodon") Check("damage by a land", foe.DamageMarked == 3);
                game.AdvanceTo(TurnStep.Upkeep, 1);
                Check("back", definition.Name.StartsWith("Angrath") ? foe.Zone == ZoneType.Graveyard : foe.ControllerId == 1 && foe.Zone == ZoneType.Battlefield);
            }
            Assert.That(string.Join("\n", wrong), Is.Empty);
        }

        [Test]
        public void ThingsThatUntapThings()
        {
            var wrong = new System.Collections.Generic.List<string>();
            void Check(string name, System.Func<TestGame, CardInstance, CardInstance, CardInstance> act, int player = 0, System.Func<CardDefinition> what = null, string zone = "field", params string[] answers)
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var card = zone == "field" ? game.Put(0, name == "Howlpack Piper" ? Two(name) : Real(name)) : null;
                var target = game.Put(player, (what ?? (() => Named("Target", 2, 2)))());
                target.IsTapped = true;
                if (card != null) card.IsTapped = true;
                var checkedCard = act(game, card, target);
                Finish(game, answers.Concat(new[] { "Target", "Yes" }).ToArray());
                if (checkedCard.IsTapped) wrong.Add(name);
            }

            Check("Grimgrin, Corpse-Born", (g, card, target) => { g.Use(0, card, "Sacrifice another"); return card; });
            Check("High Alert", (g, card, target) => { Spend(g, card, "Untap", "WUCC", On(target)); return target; }, 1);
            Check("Sage of the Maze", (g, card, target) => { target.IsTapped = false; g.Use(0, card, "Tap an untapped Gate"); return card; }, 0, () => MockDecks.Card("Target", "", "Land \u2014 Gate", "{T}: Add {C}."));
            Check("Kindlespark Duo", (g, card, target) => { Play(g, 0, Artifact("Ring"), "C"); return card; });
            Check("Samut, Voice of Dissent", (g, card, target) => { card.IsTapped = false; Spend(g, card, "Untap another", "W", On(target)); return target; }, 1);
            Check("Myr Galvanizer", (g, card, target) => { card.IsTapped = false; Spend(g, card, "Untap each", "C"); return target; }, 0, () => Named("Target", 1, 1, "Myr"));
            Check("Urtet, Remnant of Memnarch", (g, card, target) => { g.AdvanceTo(TurnStep.BeginningOfCombat); return target; }, 0, () => Named("Target", 1, 1, "Myr"));
            Check("Howlpack Piper", (g, card, target) => { card.IsTapped = false; g.Put(0, Named("Wolf", 2, 2, "Wolf"), ZoneType.Hand); Spend(g, card, "from your hand", "GC", null, "Yes", "Wolf"); return card; });
            Check("Refocus", (g, card, target) => { Play(g, 0, Real("Refocus"), "UC", On(target)); return target; }, 1, null, "hand");
            Check("Elven Raft-Steerer", (g, card, target) => { g.Submit(new PlayLand(0, g.Put(0, Forest, ZoneType.Hand).InstanceId)); return target; }, 0, null, "field", "Untap");
            Check("Mirran Spy", (g, card, target) => { Play(g, 0, Artifact("Ring"), "C"); return target; }, 1);
            Check("Corridor Monitor", (g, card, target) => { Play(g, 0, Real("Corridor Monitor"), "UC"); return target; }, 0, () => Artifact("Target"), "hand");
            Check("Hyrax Tower Scout", (g, card, target) => { Play(g, 0, Real("Hyrax Tower Scout"), "GCC"); return target; }, 1, null, "hand");
            Check("Kiora, Master of the Depths", (g, card, target) => { g.Use(0, card, "Untap up to one", On(target), GameTarget.None); return target; }, 1);
            Check("Lightning-Rig Crew", (g, card, target) => { Play(g, 0, Named("Mate", 1, 1, "Pirate"), "G"); return card; });
            Check("Gelectrode", (g, card, target) => { Play(g, 0, Instant("You gain 1 life."), "G"); return card; });
            Check("Nissa, Worldwaker", (g, card, target) => { g.Use(0, card, "Untap up to four", On(target), GameTarget.None, GameTarget.None, GameTarget.None); return target; }, 1, () => Forest);
            Check("Koth of the Hammer", (g, card, target) => { g.Use(0, card, "Untap target Mountain", On(target)); return target; }, 0, () => MockDecks.BasicLand('R'));
            Check("Ethersworn Adjudicator", (g, card, target) => { Spend(g, card, "Untap", "UCC"); return card; });
            Check("Blisterspit Gremlin", (g, card, target) => { Play(g, 0, Artifact("Ring"), "C"); return card; });
            Assert.That(string.Join("\n", wrong), Is.Empty);

            // What comes with it
            var game = new TestGame(2).Main();
            var linnorm = game.Put(1, Bear);
            linnorm.IsTapped = true;
            Second(game, 0, Two("Dread Linnorm"), "GCCC", On(linnorm));
            Finish(game);
            Assert.That((linnorm.IsTapped, Counters(linnorm), linnorm.HasKeyword(Keyword.Hexproof)), Is.EqualTo((false, 2, true)));

            game = new TestGame(2).Main();
            var (attacker, home) = (game.Put(0, Bear), game.Put(0, Named("Home", 1, 1)));
            home.IsTapped = true;
            game.Attack((attacker, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Play(game, 0, Real("Fury of the Horde"), "RRCCCCC");
            Finish(game);
            Assert.That((attacker.IsTapped, home.IsTapped), Is.EqualTo((false, true)));
            game.Attack((attacker, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.State.TurnNumber, game.Player(1).Life), Is.EqualTo((1, 36)));
        }

        [Test]
        public void EquipmentMovesToAnotherCreature()
        {
            var wrong = new System.Collections.Generic.List<string>();
            foreach (var (name, mana) in new[]
            {
                ("Assassin Gauntlet", "CC"), ("Cliffhaven Kitesail", "CC"), ("Hidden Blade", "CC"), ("Hunter's Bow", "C"), ("Biorganic Carapace", "CC"), ("Sting, Bilbo's Sword", "CCC"), ("Vibranium Strike Gauntlets", "CCC"),
                ("Lothlórien Blade", "CCCCC"), ("Hand of Vecna", "CC"), ("Twin Blades", "CC"), ("Skyclave Pick-Axe", "GCC"),
            })
            {
                var game = new TestGame(2).Main();
                var (one, two, foe) = (game.Put(0, Named("One", 1, 1)), game.Put(0, Named("Two", 1, 1)), game.Put(1, Named("Foe", 1, 1)));
                var card = Equip(game, 0, Real(name), one);
                game.GiveMana(0, mana.Substring(1));
                var index = card.Effective.Activated.ToList().FindLastIndex(a => a.Text.StartsWith("Equip {"));
                if (LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId && a.AbilityIndex == index)) wrong.Add(name + " is too cheap");
                game.GiveMana(0, mana.Substring(0, 1));
                if (Commander.Core.Effects.Targeting.GetError(card.Effective.Activated[index].Modes[0].Targets[0], On(foe), new Commander.Core.Effects.EffectContext(game.State, card, 0)) == null) wrong.Add(name + " fits a foe");
                game.Submit(new ActivateAbility(0, card.InstanceId, index, new[] { On(two) }));
                Finish(game);
                if (card.AttachedToId != two.InstanceId || game.Player(0).ManaPool.Total > 0) wrong.Add(name);
            }
            Assert.That(string.Join("\n", wrong), Is.Empty);

            // For an Elf the blade costs less.
            var play = new TestGame(2).Main();
            var (elf, blade) = (play.Put(0, Named("Elf", 1, 1, "Elf")), play.Put(0, Real("Lothlórien Blade")));
            play.GiveMana(0, "CC");
            play.Submit(new ActivateAbility(0, blade.InstanceId, blade.Effective.Activated.ToList().FindIndex(a => a.Text.StartsWith("Equip Elf")), new[] { On(elf) }));
            Finish(play);
            Assert.That(blade.AttachedToId, Is.EqualTo((int?)elf.InstanceId));
        }

        [Test]
        public void OnlyIfItWasTheRightKindOfCard()
        {
            // Lord Windgrace
            foreach (var isLand in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                game.Put(0, isLand ? Forest : Bear, ZoneType.Hand);
                game.Use(0, game.Put(0, Real("Lord Windgrace")), "Discard a card");
                Finish(game);
                Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((isLand ? 2 : 1, 1)));
            }

            // Liliana, Untouched by Death
            foreach (var zombies in new[] { 0, 1, 2 })
            {
                var game = new TestGame(3).Main();
                for (var i = 0; i < 3; i++) game.PutOnTop(0, i < zombies ? Named("Ghoul", 2, 2, "Zombie") : Bear);
                game.Use(0, game.Put(0, Real("Liliana, Untouched by Death")), "Mill three");
                Finish(game);
                Assert.That((game.Player(0).Graveyard.Count, string.Join(",", game.State.Players.Select(p => p.Life))), Is.EqualTo((3, zombies == 0 ? "40,40,40" : "42,38,38")));
            }

            // Shredder's Technique
            foreach (var (what, life) in new[] { (Bear, 40), (Artifact("Ring"), 0), (MockDecks.Card("Charm", "{G}", "Enchantment", ""), 38), (TestCards.WithStats(MockDecks.Card("Nymph", "{G}", "Enchantment Creature \u2014 Nymph", ""), "2", "2"), 38) })
            {
                var game = new TestGame(2).Main();
                var target = game.Put(1, what);
                if (life == 0)
                {
                    game.GiveMana(0, "BCC");
                    game.AssertRejected(new CastSpell(0, game.Put(0, Real("Shredder's Technique"), ZoneType.Hand).InstanceId, targets: new[] { On(target) }), "");
                    continue;
                }
                Play(game, 0, Real("Shredder's Technique"), "BCC", On(target));
                Finish(game);
                Assert.That((target.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, life)), what.Name);
            }

            // Elven Farsight and Cemetery Recruitment
            foreach (var isRight in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                game.PutOnTop(0, isRight ? Bear : Artifact("Ring"));
                Play(game, 0, Real("Elven Farsight"), "G");
                Finish(game, "Leave", "top", "Yes");
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(isRight ? 1 : 0));

                game = new TestGame(2).Main();
                EmptyHand(game, 0);
                Play(game, 0, Real("Cemetery Recruitment"), "BC", On(game.Put(0, isRight ? Named("Ghoul", 2, 2, "Zombie") : Bear, ZoneType.Graveyard)));
                Finish(game);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(isRight ? 2 : 1));
            }

            // Scrying Sheets
            foreach (var isSnow in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var top = game.PutOnTop(0, isSnow ? MockDecks.Card("Snow Forest", "", "Basic Snow Land \u2014 Forest", "") : Forest);
                var (sheets, snow) = (game.Put(0, Real("Scrying Sheets")), game.Put(0, MockDecks.Card("Snow Forest", "", "Basic Snow Land \u2014 Forest", "")));
                game.GiveMana(0, "C");
                game.Submit(new TapForMana(0, snow.InstanceId));
                game.Use(0, sheets, "Look at the top");
                Finish(game, "Yes", "Take", "hand");
                Assert.That(top.Zone, Is.EqualTo(isSnow ? ZoneType.Hand : ZoneType.Library));
            }

            // Rings: only a creature of their color grows.
            foreach (var (name, color) in new[] { ("Ring of Evos Isle", "U"), ("Ring of Kalonia", "G"), ("Ring of Xathrid", "B") })
            {
                foreach (var isRight in new[] { true, false })
                {
                    var game = new TestGame(2).Main();
                    var bear = game.Put(0, Colored(isRight ? "R" + color : "RW"));
                    var ring = Equip(game, 0, Real(name), bear);
                    game.AdvanceTo(TurnStep.Upkeep, 1);
                    game.AdvanceTo(TurnStep.Draw, 0);
                    Assert.That(Counters(bear), Is.EqualTo(isRight ? 1 : 0), name);
                    if (name.EndsWith("Kalonia")) Assert.That(bear.HasKeyword(Keyword.Trample), Is.True);
                    else Spend(game, ring, name.EndsWith("Isle") ? "hexproof" : "Regenerate", "CC");
                    if (name.EndsWith("Isle")) Assert.That(bear.HasKeyword(Keyword.Hexproof), Is.True);
                    if (!name.EndsWith("Xathrid")) continue;
                    Kill(game, bear);
                    Assert.That((bear.Zone, bear.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
                }
            }
        }

        [Test]
        public void OnlyWithThatMuch()
        {
            // Zero Point Ballad
            foreach (var x in new[] { 5, 6 })
            {
                var game = new TestGame(2).Main();
                var cards = new[] { game.Put(0, Named("Five", 5, 5)), game.Put(1, Named("Six", 6, 6)), game.Put(1, Named("Seven", 7, 7)) };
                var old = game.Put(1, Named("Old", 1, 1), ZoneType.Graveyard);
                Play(game, 0, game.Put(0, Real("Zero Point Ballad"), ZoneType.Hand), "B" + new string('C', x), null, x);
                game.ResolveStack();
                if (x == 6) Assert.That(game.Options.Count(o => o.Contains("Old")), Is.EqualTo(0));
                Finish(game, "Six");
                Assert.That((cards[0].Zone, cards[1].Zone, cards[1].ControllerId, cards[2].Zone, old.Zone, game.Player(0).Life),
                    Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, x == 6 ? 0 : 1, ZoneType.Battlefield, ZoneType.Graveyard, 40 - x)));
            }

            // Kinetic Ooze
            foreach (var x in new[] { 4, 5, 10 })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var (one, two, foe, ring, large) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Bear), game.Put(1, Artifact("Ring", 4)), game.Put(1, Artifact("Large", 5)));
                foreach (var card in new[] { one, two, foe }) card.AddCounters(CounterType.PlusOnePlusOne, 2);
                var ooze = Play(game, 0, game.Put(0, Real("Kinetic Ooze"), ZoneType.Hand), "G" + new string('C', x), null, x);
                game.ResolveStack();
                game.Choose(ChoiceType.Target, "Ring");
                for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, i < 2 ? game.Options.FindIndex(o => o.Contains("Bear (P0)")) : game.Options.FindIndex(o => o.Contains("No target"))));
                Finish(game);
                Assert.That((Counters(ooze), ring.Zone, large.Zone, game.Player(0).Hand.Count, Counters(one), Counters(two), Counters(foe)),
                    Is.EqualTo((x, ZoneType.Graveyard, ZoneType.Battlefield, x >= 5 ? 1 : 0, x == 10 ? 4 : 2, x == 10 ? 4 : 2, 2)), x.ToString());
            }

            // Blot Out the Sky
            foreach (var x in new[] { 5, 6 })
            {
                var game = new TestGame(2).Main();
                var (ring, bear, land) = (game.Put(1, Artifact("Ring")), game.Put(1, TestCards.WithStats(MockDecks.Card("Golem", "{1}", "Artifact Creature \u2014 Golem", ""), "1", "1")), game.Put(1, Forest));
                Play(game, 0, game.Put(0, Real("Blot Out the Sky"), ZoneType.Hand), "WB" + new string('C', x), null, x);
                Finish(game);
                Assert.That((Tokens(game, 0, "Inkling"), game.Named(0, "Inkling").All(c => c.IsTapped), ring.Zone, bear.Zone, land.Zone), Is.EqualTo((x, true, x == 6 ? ZoneType.Graveyard : ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield)));
            }

            // Lost Isle Calling
            foreach (var counters in new[] { 6, 7 })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var isle = game.Put(0, Real("Lost Isle Calling"));
                Play(game, 0, Sorcery("Scry 1."), "G");
                Finish(game);
                Assert.That(isle.GetCounters("verse"), Is.EqualTo(1));
                isle.AddCounters("verse", counters - 1);
                Spend(game, isle, "Draw a card for each", "UUCCCC");
                Assert.That((game.Player(0).Hand.Count, isle.Zone), Is.EqualTo((counters, ZoneType.Exile)));
                var turn = game.State.TurnNumber;
                while (game.State.TurnNumber == turn) game.AdvanceTo(TurnStep.Upkeep);
                Assert.That(game.State.ActivePlayerId, Is.EqualTo(counters == 7 ? 0 : 1));
            }

            // Dark Leo & Shredder
            foreach (var ninjas in new[] { 2, 3 })
            {
                var game = new TestGame(2).Main();
                var leo = game.Put(0, Real("Dark Leo & Shredder"));
                for (var i = 0; i < ninjas; i++) game.Put(0, Named("Helper", 1, 1, "Ninja"));
                game.Player(1).Life = 22;
                game.Fight(leo, At(1));
                game.PassAround();
                Finish(game);
                Assert.That((Tokens(game, 0, "Ninja"), game.Player(1).Life), Is.EqualTo((1, ninjas == 3 ? 10 : 21)), "21 life: half of it, rounded up, is 11.");
            }

            // Atemsis, All-Seeing
            foreach (var different in new[] { 5, 6 })
            {
                var game = new TestGame(3).Main();
                EmptyHand(game, 0);
                for (var i = 0; i < 6; i++) game.Put(0, i == 0 ? Forest : Artifact("Card", System.Math.Min(i, different - 1)), ZoneType.Hand);
                game.Fight(game.Put(0, Real("Atemsis, All-Seeing")), At(1));
                game.PassAround();
                Finish(game, "Yes");
                Assert.That((game.Player(1).HasLost, game.Player(2).HasLost), Is.EqualTo((different == 6, false)));
            }

            // Doctor Doom, Unrivaled
            foreach (var cards in new[] { 1, 2 })
            {
                var game = new TestGame(2).Main();
                Effects(game).MoveCards(game.Player(0).Library.Skip(cards).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
                game.Use(0, game.Put(0, Real("Doctor Doom, Unrivaled")), "You draw a card");
                Finish(game);
                Assert.That((game.State.IsGameOver, game.Player(1).HasLost, game.Player(0).Life), Is.EqualTo((cards == 1, cards == 1, 39)));
            }
        }

        [Test]
        public void OnlyWithSuchCreatures()
        {
            // Splitskin Doll
            foreach (var power in new[] { 0, 2, 3 })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                if (power > 0) game.Put(0, Named("Friend", power, 3));
                Play(game, 0, Real("Splitskin Doll"), "WC");
                Finish(game);
                Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo(power == 2 ? (1, 0) : (0, 1)));
            }

            // Sunset Revelry
            foreach (var isBehind in new[] { true, false })
            {
                var game = new TestGame(3).Main();
                EmptyHand(game, 0);
                if (isBehind)
                {
                    game.Player(1).Life = 41;
                    game.Put(2, Bear);
                }
                else
                {
                    EmptyHand(game, 1);
                    EmptyHand(game, 2);
                }
                Play(game, 0, Real("Sunset Revelry"), "WC");
                Finish(game);
                Assert.That((game.Player(0).Life, Tokens(game, 0, "Human"), game.Player(0).Hand.Count), Is.EqualTo(isBehind ? (44, 2, 1) : (40, 0, 0)));
            }

            // Wedding Invitation
            foreach (var type in new[] { "Vampire", "Bear" })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var (guest, foe) = (game.Put(0, Named("Guest", 2, 2, type)), game.Put(1, Bear));
                var card = Play(game, 0, Real("Wedding Invitation"), "CC");
                Finish(game);
                card.SummoningSickness = false;
                game.Use(0, card, "can't be blocked", On(guest));
                Finish(game);
                game.Attack((guest, At(1)));
                Assert.That((game.Player(0).Hand.Count, guest.HasKeyword(Keyword.Lifelink), CanBlock(game, foe, guest)), Is.EqualTo((1, type == "Vampire", false)));
            }

            // Rilsa Rael, Kingpin
            foreach (var isDone in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Rilsa Rael, Kingpin"));
                var bear = game.Put(0, Bear);
                if (isDone) game.Player(0).CompletedDungeons.Add("Undercity");
                game.Attack((bear, At(1)));
                Finish(game, "Bear");
                Assert.That((bear.Power, bear.HasKeyword(Keyword.Deathtouch), bear.HasKeyword(Keyword.FirstStrike), bear.HasKeyword(Keyword.Menace)), Is.EqualTo((isDone ? 7 : 2, true, isDone, isDone)));
            }

            // Bane's Contingency
            foreach (var isCommander in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var legend = game.Put(0, Legend("Rosa"), ZoneType.Battlefield, isCommander);
                var spell = Play(game, 1, Instant("Destroy target creature."), "G", On(legend));
                Play(game, 0, Real("Bane's Contingency"), "UUC", On(spell));
                Finish(game);
                Assert.That((spell.Zone, legend.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, isCommander ? 1 : 0)));
            }

            // Forsworn Paladin
            foreach (var isTreasure in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var (paladin, bear) = (game.Put(0, Real("Forsworn Paladin")), game.Put(0, Bear));
                Spend(game, paladin, "Create a Treasure", "BC");
                Assert.That((Tokens(game, 0, "Treasure"), game.Player(0).Life), Is.EqualTo((1, 39)));
                game.GiveMana(0, isTreasure ? "CC" : "BCC");
                if (isTreasure)
                {
                    var treasure = game.Named(0, "Treasure").Single();
                    game.Submit(new TapForMana(0, treasure.InstanceId, 2));
                    Assert.That(game.Player(0).ManaPool[ManaType.B], Is.EqualTo(1));
                }
                game.Use(0, paladin, "+2/+0", On(bear));
                Finish(game);
                Assert.That((bear.Power, bear.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((4, isTreasure)));
            }

            // Beifong's Bounty Hunters
            var play = new TestGame(2).Main();
            play.Put(0, Real("Beifong's Bounty Hunters"));
            var (land, dying) = (play.Put(0, Forest), play.Put(0, Named("Hero", 3, 1)));
            dying.AddCounters(CounterType.PlusOnePlusOne, 2);
            Kill(play, dying);
            Assert.That((Counters(land), land.IsCreature), Is.EqualTo((5, true)));
            Kill(play, land);
            Assert.That((land.Zone, land.IsCreature, Tokens(play, 0)), Is.EqualTo((ZoneType.Battlefield, false, 0)), "A land that dies as a creature is a land card.");

            // In Search of Greatness
            foreach (var hasFit in new[] { true, false })
            {
                play = new TestGame(2).Main();
                play.Put(0, Real("In Search of Greatness"));
                play.Put(0, Artifact("Three", 3));
                EmptyHand(play, 0);
                var (four, five) = (play.Put(0, Artifact("Four", hasFit ? 4 : 2), ZoneType.Hand), play.Put(0, Artifact("Five", 5), ZoneType.Hand));
                play.AdvanceTo(TurnStep.EndStep, 1);
                play.AdvanceTo(TurnStep.Upkeep, 0);
                play.ResolveStack();
                var asksForScry = play.State.PendingChoice.Prompt.ToLowerInvariant().Contains("scry") || play.Options.Any(o => o.Contains("top"));
                Finish(play, "Yes", "Cast", "Four");
                Assert.That((asksForScry, four.Zone, five.Zone), Is.EqualTo((!hasFit, hasFit ? ZoneType.Battlefield : ZoneType.Hand, ZoneType.Hand)));
            }
        }
        /// <summary>Whether player 0 may cast this card now, from wherever it is.</summary>
        private static bool CanCast(TestGame game, CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);

        [Test]
        public void CardsThatWaitInExile()
        {
            // River Song's Diary
            foreach (var cards in new[] { 3, 4 })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("River Song's Diary"));
                var spells = Enumerable.Range(0, cards).Select(i => Play(game, i % 2, Instant("You gain 5 life."), "G")).ToList();
                Finish(game);
                Assert.That(spells.All(c => c.Zone == ZoneType.Exile), Is.True);
                game.AdvanceTo(TurnStep.EndStep, 1);
                var life = game.Player(0).Life;
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game, "Yes", "Cast");
                Assert.That((game.Player(0).Life - life, spells.Count(c => c.Zone == ZoneType.Exile), spells.Count(c => c.Zone == ZoneType.Graveyard)), Is.EqualTo(cards == 4 ? (5, 3, 1) : (0, 3, 0)), "It is not cast from a hand, so it does not go back there.");
                game.AdvanceTo(TurnStep.EndStep, 1);
                life = game.Player(0).Life;
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Assert.That((game.State.Stack.Count, game.State.PendingChoice == null, game.Player(0).Life), Is.EqualTo((0, true, life)));
            }

            // Goliath Daydreamer
            {
                var game = new TestGame(2).Main();
                var giant = game.Put(0, Real("Goliath Daydreamer"));
                var (own, foes) = (Play(game, 0, Instant("You gain 5 life."), "G"), Play(game, 1, Instant("You gain 5 life."), "G"));
                Finish(game);
                Assert.That((own.Zone, own.GetCounters("dream"), foes.Zone), Is.EqualTo((ZoneType.Exile, 1, ZoneType.Graveyard)));
                game.Attack((giant, At(1)));
                Finish(game, "Yes", "Cast");
                Assert.That((own.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 50)), "Cast from exile it goes into the graveyard.");
            }

            // Forger's Foundry
            {
                var game = new TestGame(2).Main();
                var foundry = game.Put(0, Real("Forger's Foundry"));
                var spells = new[] { Instant("You gain 5 life.", "{U}"), Sorcery("You gain 5 life.", "{2}{U}"), Instant("You gain 5 life.", "{3}{U}") }.Select(c => game.Put(0, c, ZoneType.Hand)).ToList();
                foreach (var spell in spells)
                {
                    Effects(game).SetTapped(foundry.InstanceId, false);
                    game.Submit(new TapForMana(0, foundry.InstanceId));
                    game.GiveMana(0, "CCC".Substring(0, spells.IndexOf(spell) == 0 ? 0 : spells.IndexOf(spell) + 1));
                    game.Submit(new CastSpell(0, spell.InstanceId));
                    Finish(game, "Yes", "exile");
                }
                Assert.That(string.Join(",", spells.Select(s => s.Zone)), Is.EqualTo("Exile,Exile,Graveyard"));
                var life = game.Player(0).Life;
                Effects(game).SetTapped(foundry.InstanceId, false);
                Spend(game, foundry, "any number of spells", "UUCCC", null, "Cast", "Yes");
                Assert.That((game.Player(0).Life - life, spells.Count(s => s.Zone == ZoneType.Graveyard)), Is.EqualTo((10, 3)));
            }

            // Cruelclaw's Heist
            foreach (var isGift in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 1);
                var (land, wolf) = (game.Put(1, Forest, ZoneType.Hand), game.Put(1, Named("Wolf", 2, 2), ZoneType.Hand));
                game.Put(1, Bear, ZoneType.Hand);
                game.GiveMana(0, "BB");
                var heist = game.Put(0, Real("Cruelclaw's Heist"), ZoneType.Hand);
                game.Submit(new CastSpell(0, heist.InstanceId, targets: new[] { At(1) }, option: isGift ? "Gift a card" : CastSpell.Normally));
                game.ResolveStack();
                Assert.That(game.Options.Any(o => o.Contains("Forest")), Is.False);
                Finish(game, "Wolf");
                Assert.That((wolf.Zone, land.Zone, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Exile, ZoneType.Hand, isGift ? 3 : 2)));
                Effects(game).MoveCards(game.Player(0).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Library);
                game.GiveMana(0, "B");
                Assert.That(CanCast(game, wolf), Is.EqualTo(isGift));
                if (!isGift) continue;
                game.Submit(new CastSpell(0, wolf.InstanceId));
                Finish(game);
                Assert.That((wolf.Zone, wolf.ControllerId, wolf.OwnerId), Is.EqualTo((ZoneType.Battlefield, 0, 1)));
            }

            // Djeru and Hazoret
            foreach (var cards in new[] { 1, 2 })
            {
                var game = new TestGame(2).Main();
                FillHand(game, 0, cards);
                var legend = game.PutOnTop(0, Legend("Rosa"));
                for (var i = 0; i < 5; i++) game.PutOnTop(0, i == 0 ? Bear : Forest);
                var gods = game.Put(0, Real("Djeru and Hazoret"));
                Assert.That((gods.HasKeyword(Keyword.Vigilance), gods.HasKeyword(Keyword.Haste)), Is.EqualTo((cards == 1, cards == 1)));
                game.Attack((gods, At(1)));
                game.ResolveStack();
                Assert.That(game.Options.Any(o => o.Contains("Bear")), Is.False);
                Finish(game, "Rosa");
                Assert.That((legend.Zone, gods.IsTapped), Is.EqualTo((ZoneType.Exile, cards == 2)));
                game.AdvanceTo(TurnStep.PostcombatMain);
                game.Submit(new CastSpell(0, legend.InstanceId));
                Finish(game);
                Assert.That(legend.Zone, Is.EqualTo(ZoneType.Battlefield));
            }

            // Electrosiphon and Galvanic Discharge
            {
                var game = new TestGame(2).Main();
                var (spell, bear) = (Play(game, 1, Instant("You gain 5 life.", "{3}{G}"), "GCCC"), game.Put(1, Named("Large", 5, 5)));
                Play(game, 0, Real("Electrosiphon"), "UUR", On(spell));
                Finish(game);
                Assert.That((spell.Zone, game.Player(1).Life, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((ZoneType.Graveyard, 40, 4)));
                Play(game, 0, Real("Galvanic Discharge"), "R", On(bear));
                Finish(game, "5");
                Assert.That((bear.Zone, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((ZoneType.Graveyard, 2)));
            }

            // Aether Refinery
            {
                var game = new TestGame(2).Main();
                var refinery = game.Put(0, Real("Aether Refinery"));
                Effects(game).AddPlayerCounters(0, CounterType.Energy, 2);
                game.Use(0, refinery, "You get");
                game.ResolveStack();
                Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(6), "2 energy twice, and then 1.");
                Finish(game, "4");
                Assert.That((game.Player(0).GetCounters(CounterType.Energy), string.Join(",", game.Player(0).Battlefield.Where(c => c.IsToken).Select(c => c.Name + c.Power + c.Toughness))), Is.EqualTo((2, "Aetherborn44")));
            }
        }

        [Test]
        public void HandsThatSomebodyLooksAt()
        {
            // Thought-Knot Seer
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 1);
                var (land, wolf, bear) = (game.Put(1, Forest, ZoneType.Hand), game.Put(1, Named("Wolf", 2, 2), ZoneType.Hand), game.Put(1, Bear, ZoneType.Hand));
                var seer = Play(game, 0, Real("Thought-Knot Seer"), "CCCC");
                game.ResolveStack();
                Assert.That(game.Options.Any(o => o.Contains("Forest")), Is.False);
                Finish(game, "Wolf");
                Assert.That((wolf.Zone, bear.Zone, land.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Hand, ZoneType.Hand)));
                Kill(game, seer);
                Assert.That((game.Player(1).Hand.Count, wolf.Zone), Is.EqualTo((3, ZoneType.Exile)));
            }

            // Pilfer, Inquisition of Kozilek and Pelakka Predation
            foreach (var (name, face, mana, wanted) in new[] { ("Pilfer", 0, "BC", "Two,Three,Four"), ("Inquisition of Kozilek", 0, "B", "Two,Three"), ("Pelakka Predation", 0, "BCC", "Three,Four") })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 1);
                game.Put(1, Forest, ZoneType.Hand);
                var cards = new[] { ("Two", 2), ("Three", 3), ("Four", 4) }.Select(c => game.Put(1, Artifact(c.Item1, c.Item2), ZoneType.Hand)).ToList();
                Play(game, 0, name.StartsWith("Pelakka") ? Two(name) : Real(name), mana, At(1));
                game.ResolveStack();
                Assert.That(string.Join(",", cards.Select(c => c.Name).Where(n => game.Options.Any(o => o.Contains(n)))), Is.EqualTo(wanted), name);
                Assert.That((game.Options.Any(o => o.Contains("Forest")), game.State.DecisionPlayerId), Is.EqualTo((false, 0)));
                Finish(game, "Three");
                Assert.That(string.Join(",", cards.Select(c => c.Zone)), Is.EqualTo("Hand,Graveyard,Hand"), name);
            }

            // Karn Liberated
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 1);
                var (one, two) = (game.Put(1, Bear, ZoneType.Hand), game.Put(1, Named("Wolf", 2, 2), ZoneType.Hand));
                var ring = game.Put(1, Artifact("Ring"));
                var karn = game.Put(0, Real("Karn Liberated"));
                game.Use(0, karn, "exiles a card", At(1));
                game.ResolveStack();
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
                Finish(game, "Wolf");
                Assert.That((two.Zone, one.Zone, karn.GetCounters(CounterType.Loyalty)), Is.EqualTo((ZoneType.Exile, ZoneType.Hand, 10)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                game.Use(0, karn, "Exile target permanent", On(ring));
                Finish(game);
                Assert.That((ring.Zone, karn.GetCounters(CounterType.Loyalty)), Is.EqualTo((ZoneType.Exile, 7)));
            }
        }

        [Test]
        public void SagasTokensAndNight()
        {
            // The Weatherseed Treaty: chapter by chapter, or the last one at once.
            {
                var game = new TestGame(2).Main();
                var plains = game.PutOnTop(0, MockDecks.BasicLand('W'));
                var bear = game.Put(0, Bear);
                game.Put(0, Forest);
                var saga = Play(game, 0, Real("The Weatherseed Treaty"), "GCC");
                Finish(game, "1", "Plains");
                Assert.That((plains.Zone, plains.IsTapped, Tokens(game, 0)), Is.EqualTo((ZoneType.Battlefield, true, 0)));
                GoToChapter(game, saga, 2, "Plains");
                Assert.That(Tokens(game, 0, "Saproling"), Is.EqualTo(1));
                GoToChapter(game, saga, 3, "Bear");
                Assert.That((bear.Power, bear.HasKeyword(Keyword.Trample), saga.Zone), Is.EqualTo((4, true, ZoneType.Graveyard)));

                game = new TestGame(2).Main();
                bear = game.Put(0, Bear);
                game.Put(0, Forest);
                saga = Play(game, 0, Real("The Weatherseed Treaty"), "GCC");
                Finish(game, "3", "Bear");
                Assert.That((bear.Power, Tokens(game, 0), saga.Zone), Is.EqualTo((3, 0, ZoneType.Graveyard)));
            }

            // Chandra, Flamecaller
            {
                var game = new TestGame(2).Main();
                var chandra = game.Put(0, Real("Chandra, Flamecaller"));
                game.Use(0, chandra, "Create two 3/1");
                Finish(game);
                Assert.That((Tokens(game, 0, "Elemental"), game.Named(0, "Elemental").All(c => c.HasKeyword(Keyword.Haste)), chandra.GetCounters(CounterType.Loyalty)), Is.EqualTo((2, true, 5)));
                game.AdvanceTo(TurnStep.EndStep, 0);
                Finish(game);
                Assert.That(Tokens(game, 0), Is.EqualTo(0));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                FillHand(game, 0, 3);
                game.Use(0, chandra, "Discard all");
                Finish(game);
                Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((4, 3)));
            }

            // Tovolar, Dire Overlord
            foreach (var wolves in new[] { 1, 2 })
            {
                var game = new TestGame(2).Main();
                var tovolar = game.Put(0, Two("Tovolar, Dire Overlord"));
                for (var i = 0; i < wolves; i++) game.Put(0, Named("Pup" + i, 2, 2, "Wolf"));
                Effects(game).SetNight(false);
                CastFree(game, 0);
                game.AdvanceTo(TurnStep.EndStep, 1);
                CastFree(game, 1);
                Finish(game);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game, "All", "Yes", "Tovolar");
                Assert.That((game.State.IsNight.Value, tovolar.Name), Is.EqualTo((wolves == 2, wolves == 2 ? "Tovolar, the Midnight Scourge" : "Tovolar, Dire Overlord")));
                EmptyHand(game, 0);
                game.Fight(game.Named(0, "Pup0").Single(), At(1));
                game.PassAround();
                Finish(game);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2), "One for the turn, and one for the Wolf.");
            }

            // Glissa, Herald of Predation
            {
                var game = new TestGame(2).Main();
                var glissa = game.Put(0, Real("Glissa, Herald of Predation"));
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                Finish(game, "Incubate");
                Assert.That((game.Named(0, "Incubator").Count, game.Named(0, "Incubator").All(c => Counters(c) == 2 && !c.IsCreature)), Is.EqualTo((2, true)));
                game.AdvanceTo(TurnStep.EndStep, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                Finish(game, "Transform");
                var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
                Assert.That((tokens.Count, tokens.All(c => c.IsCreature && c.Power == 2 && c.Effective.HasType("Phyrexian"))), Is.EqualTo((2, true)));
                game.AdvanceTo(TurnStep.EndStep, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                Finish(game, "first strike");
                Assert.That(tokens.Append(glissa).All(c => c.HasKeyword(Keyword.FirstStrike) && c.HasKeyword(Keyword.Deathtouch)), Is.True);
            }

            // Tri-Sentinel, Act of Vengeance
            {
                var game = new TestGame(3).Main();
                var (one, two, other) = (game.Put(1, Named("One", 3, 3)), game.Put(2, Named("Two", 3, 3)), game.Put(2, Named("Other", 3, 3)));
                var robot = game.Put(0, Real("Tri-Sentinel, Act of Vengeance"), ZoneType.Graveyard);
                game.GiveMana(0, "CCCCCCC");
                game.Use(0, robot, "Unearth");
                Finish(game, "One", "Two");
                Assert.That((one.Zone, two.Zone, other.Zone, robot.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
                game.AdvanceTo(TurnStep.EndStep, 0);
                Finish(game);
                Assert.That(robot.Zone, Is.EqualTo(ZoneType.Exile));
            }
        }

        [Test]
        public void ThingsFromTheGraveyardAndTheTop()
        {
            // What Must Be Done
            foreach (var isCreature in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var card = game.Put(0, isCreature ? Legend("Rosa") : Artifact("Ring"), ZoneType.Graveyard);
                var bear = game.Put(0, Bear, ZoneType.Graveyard);
                game.GiveMana(0, "WWCCC");
                var spell = game.Put(0, Real("What Must Be Done"), ZoneType.Hand);
                game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: new[] { On(bear) }, modes: new[] { 1 }), "");
                PlayModes(game, 0, Real("What Must Be Done"), "", new[] { 1 }, On(card));
                Finish(game);
                Assert.That((card.Zone, Counters(card)), Is.EqualTo((ZoneType.Battlefield, isCreature ? 2 : 0)));
                game.GiveMana(0, "WWCCC");
                PlayModes(game, 0, Real("What Must Be Done"), "", new[] { 0 });
                Finish(game);
                Assert.That(card.Zone, Is.EqualTo(ZoneType.Graveyard));
            }

            // Jhoira's Timebug
            foreach (var answer in new[] { "Remove one", "Add one", "" })
            {
                var game = new TestGame(2).Main();
                var bug = game.Put(0, Real("Jhoira's Timebug"));
                var egg = game.Put(0, Artifact("Egg"));
                if (answer.Length > 0) egg.AddCounters("time", 2);
                game.Use(0, bug, "Choose target", On(egg));
                game.ResolveStack();
                Assert.That(game.State.PendingChoice == null, Is.EqualTo(answer.Length == 0));
                if (answer.Length > 0) Finish(game, answer, "Yes");
                Assert.That(egg.GetCounters("time"), Is.EqualTo(answer == "Remove one" ? 1 : answer == "Add one" ? 3 : 0));
            }

            // The Grim Captain's Locker
            {
                var game = new TestGame(2).Main();
                var locker = game.Put(0, Real("The Grim Captain's Locker"));
                var (wolf, ring) = (game.Put(0, Named("Wolf", 2, 2), ZoneType.Graveyard), game.Put(0, Artifact("Ring"), ZoneType.Graveyard));
                for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Graveyard);
                game.Use(0, locker, "Escape");
                Finish(game);
                var late = game.Put(0, Named("Late", 2, 2), ZoneType.Graveyard);
                game.GiveMana(0, "BCCC");
                Assert.That((CanCast(game, wolf), CanCast(game, ring), CanCast(game, late)), Is.EqualTo((true, false, false)));
                game.Submit(new CastSpell(0, wolf.InstanceId, option: "Escape"));
                Finish(game);
                Assert.That((wolf.Zone, game.Player(0).Graveyard.Count, game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Battlefield, 1, 4)));
            }

            // Feather, the Redeemed
            {
                var game = new TestGame(2).Main();
                var feather = game.Put(0, Real("Feather, the Redeemed"));
                var spell = Play(game, 0, Instant("Target creature gets +1/+1 until end of turn."), "G", On(feather));
                var other = Play(game, 0, Instant("Target creature gets +1/+1 until end of turn."), "G", On(game.Put(1, Bear)));
                Finish(game);
                Assert.That((spell.Zone, other.Zone, feather.Power), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 4)));
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Assert.That((spell.Zone, other.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
            }

            // Mirri's Guile, Soothsaying and Trickery Charm: the top cards in another order
            foreach (var name in new[] { "Mirri's Guile", "Soothsaying", "Trickery Charm" })
            {
                var game = new TestGame(2).Main();
                foreach (var top in new[] { "Four", "Three", "Two", "One" }) game.PutOnTop(0, Artifact(top));
                if (name == "Mirri's Guile")
                {
                    game.Put(0, Real(name));
                    game.AdvanceTo(TurnStep.EndStep, 1);
                    game.AdvanceTo(TurnStep.Upkeep, 0);
                    game.ResolveStack();
                    if (game.Options.Contains("Yes")) game.Choose(game.Options.IndexOf("Yes"));
                }
                else if (name == "Soothsaying")
                {
                    game.GiveMana(0, "CCC");
                    var card = game.Put(0, Real(name));
                    var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == card.InstanceId);
                    game.Submit(new ActivateAbility(0, card.InstanceId, 1, x: 3));
                    game.ResolveStack();
                    Assert.That(action, Is.Not.Null);
                }
                else
                {
                    PlayModes(game, 0, Real(name), "U", new[] { 2 });
                    game.ResolveStack();
                }
                var order = new[] { "Three", "One", "Two", "Four" };
                Assert.That(game.State.PendingChoice, Is.Not.Null, name);
                for (var i = 0; i < 10 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, order.Select(o => game.Options.FindIndex(a => a.Contains(o))).Where(o => o >= 0).DefaultIfEmpty(0).First()));
                Assert.That(string.Join(",", game.Player(0).Library.Take(3).Select(c => c.Name)), Is.EqualTo("Three,One,Two"), name);
            }

            // Trickery Charm: any creature type
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                PlayModes(game, 0, Real("Trickery Charm"), "U", new[] { 1 }, On(bear));
                game.ResolveStack();
                Finish(game, "Dragon");
                Assert.That((bear.Effective.HasType("Dragon"), bear.Effective.HasType("Bear")), Is.EqualTo((true, false)));
                PlayModes(game, 0, Real("Trickery Charm"), "U", new[] { 0 }, On(bear));
                Finish(game);
                Assert.That(bear.HasKeyword(Keyword.Flying), Is.True);
            }
        }
        [Test]
        public void LandsSagasAndCoins()
        {
            // Solid Ground
            {
                var game = new TestGame(2).Main();
                var land = game.Put(0, Forest);
                Play(game, 0, Real("Solid Ground"), "GCCC");
                Finish(game, "Forest");
                Assert.That((Counters(land), land.Power, land.IsCreature, land.HasKeyword(Keyword.Haste)), Is.EqualTo((4, 4, true, true)), "The enchantment is there already.");
                Kill(game, land);
                Assert.That((land.Zone, land.IsTapped, land.IsCreature, Counters(land)), Is.EqualTo((ZoneType.Battlefield, true, false, 0)));
                var (own, foe) = (game.Put(0, Bear), game.Put(1, Bear));
                foreach (var card in new[] { own, foe }) Effects(game).AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, 2);
                Assert.That((Counters(own), Counters(foe)), Is.EqualTo((3, 2)));
            }

            // Cracked Earth Technique
            {
                var game = new TestGame(2).Main();
                var (one, two) = (game.Put(0, Forest), game.Put(0, MockDecks.BasicLand('W')));
                Play(game, 0, Real("Cracked Earth Technique"), "GCCCC");
                game.ResolveStack();
                game.Choose(ChoiceType.Target, "Forest");
                Finish(game, "Plains");
                Assert.That((Counters(one), Counters(two), game.Player(0).Life), Is.EqualTo((3, 3, 43)));
                Kill(game, one, two);
                Assert.That((one.Zone, two.Zone, one.IsTapped && two.IsTapped, one.IsCreature || two.IsCreature), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, true, false)));
            }

            // Earthshape
            {
                var game = new TestGame(2).Main();
                var (land, small, large, foe) = (game.Put(0, Forest), game.Put(0, Named("Small", 3, 3)), game.Put(0, Named("Large", 4, 4)), game.Put(1, Named("Foe", 1, 1)));
                Play(game, 0, Real("Earthshape"), "WCC");
                Finish(game, "Forest");
                Assert.That(string.Join(",", new[] { land, small, large, foe }.Select(c => c.HasKeyword(Keyword.Hexproof) && c.HasKeyword(Keyword.Indestructible))), Is.EqualTo("True,True,False,False"));
                game.GiveMana(1, "G");
                HandOver(game, 1);
                game.AssertRejected(new CastSpell(1, game.Put(1, Instant("Target player loses 1 life."), ZoneType.Hand).InstanceId, targets: new[] { At(0) }), "");
                Kill(game, land);
                Assert.That((land.Zone, land.IsTapped), Is.EqualTo((ZoneType.Battlefield, false)), "It is indestructible.");
                Effects(game).MoveCards(new[] { land.InstanceId }, ZoneType.Exile);
                Finish(game);
                Assert.That((land.Zone, land.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)), "Also when it is exiled.");
            }

            // Clash of the Eikons
            {
                var game = new TestGame(2).Main();
                var (own, foe) = (game.Put(0, Named("Large", 4, 4)), game.Put(1, Bear));
                var saga = game.Put(0, MockDecks.Card("Tale", "{G}", "Enchantment \u2014 Saga", "I, II, III \u2014 You gain 1 life."));
                saga.AddCounters("lore", 1);
                PlayModes(game, 0, Real("Clash of the Eikons"), "G", new[] { 0, 1, 2 }, On(own), On(foe), On(saga), On(saga));
                Finish(game);
                Assert.That((own.DamageMarked, foe.Zone, saga.GetCounters("lore"), game.Player(0).Life), Is.EqualTo((2, ZoneType.Graveyard, 1, 41)), "Chapter I happens once more.");
                PlayModes(game, 0, Real("Clash of the Eikons"), "G", new[] { 1 }, On(saga));
                Finish(game);
                Assert.That((saga.GetCounters("lore"), game.Player(0).Life), Is.EqualTo((0, 41)));
            }

            // Smash to Dust
            {
                var game = new TestGame(3).Main();
                var (ring, wall, elf, own, other) = (game.Put(1, Artifact("Ring")), game.Put(1, TestCards.WithStats(MockDecks.Card("Wall", "{G}", "Creature \u2014 Wall", "Defender"), "0", "5")), game.Put(1, Named("Elf", 1, 1)), game.Put(0, Named("Elf", 1, 1)), game.Put(2, Named("Elf", 1, 1)));
                game.GiveMana(0, "RC");
                game.AssertRejected(new CastSpell(0, game.Put(0, Real("Smash to Dust"), ZoneType.Hand).InstanceId, targets: new[] { On(elf) }, modes: new[] { 1 }), "");
                PlayModes(game, 0, Real("Smash to Dust"), "", new[] { 1 }, On(wall));
                Finish(game);
                PlayModes(game, 0, Real("Smash to Dust"), "RC", new[] { 0 }, On(ring));
                Finish(game);
                PlayModes(game, 0, Real("Smash to Dust"), "RC", new[] { 2 });
                Finish(game);
                Assert.That(string.Join(",", new[] { ring, wall, elf, own, other }.Select(c => c.Zone)), Is.EqualTo("Graveyard,Graveyard,Graveyard,Battlefield,Graveyard"));
            }

            // Fractured Powerstone: there is no planar deck, so the die does nothing, but it can be rolled.
            {
                var game = new TestGame(2).Main();
                var stone = game.Put(0, Real("Fractured Powerstone"));
                game.Use(0, stone, "planar die");
                Finish(game);
                Assert.That((stone.IsTapped, game.State.Stack.Count), Is.EqualTo((true, 0)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Assert.That(CanUse(game, stone), Is.False, "Only as a sorcery.");
            }

            // Path of the Pyromancer
            {
                var game = new TestGame(2).Main();
                FillHand(game, 0, 3);
                Play(game, 0, Real("Path of the Pyromancer"), "RCCCC");
                Finish(game);
                Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count, game.Player(0).ManaPool[ManaType.R]), Is.EqualTo((4, 4, 3)));
            }

            // Ral Zarek
            {
                var game = new TestGame(2).Main();
                var ral = game.Put(0, Real("Ral Zarek"));
                var (foe, own) = (game.Put(1, Bear), game.Put(0, Bear));
                Effects(game).SetTapped(own.InstanceId, true);
                game.Use(0, ral, "Tap target permanent", On(foe), On(own));
                Finish(game);
                Assert.That((foe.IsTapped, own.IsTapped), Is.EqualTo((true, false)));
                ral.AddCounters(CounterType.Loyalty, 5);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                game.LoadDice(2, 1, 2, 1, 1, 2);
                game.Use(0, ral, "Flip five coins");
                Finish(game);
                var own1 = 0;
                for (var i = 0; i < 4; i++)
                {
                    game.AdvanceTo(TurnStep.EndStep);
                    var turn = game.State.TurnNumber;
                    while (game.State.TurnNumber == turn) game.AdvanceTo(TurnStep.Upkeep);
                    if (game.State.ActivePlayerId == 0) own1++;
                    else break;
                }
                Assert.That((ral.GetCounters(CounterType.Loyalty), own1 == 2 || own1 == 3), Is.EqualTo((3, true)), "Two or three of these five are heads.");
            }

            // Sage of Hours
            foreach (var counters in new[] { 4, 5, 11 })
            {
                var game = new TestGame(2).Main();
                var sage = game.Put(0, Real("Sage of Hours"));
                Play(game, 0, Instant("Target creature gains flying until end of turn."), "G", On(sage));
                Finish(game);
                Assert.That(Counters(sage), Is.EqualTo(1));
                sage.AddCounters(CounterType.PlusOnePlusOne, counters - 1);
                game.Use(0, sage, "Remove all");
                Finish(game);
                Assert.That(Counters(sage), Is.EqualTo(0));
                var extra = 0;
                for (var i = 0; i < 4; i++)
                {
                    var turn = game.State.TurnNumber;
                    while (game.State.TurnNumber == turn) game.AdvanceTo(TurnStep.Upkeep);
                    if (game.State.ActivePlayerId != 0) break;
                    extra++;
                }
                Assert.That(extra, Is.EqualTo(counters / 5));
            }
        }
        /// <summary>Which of these names are among the answers.</summary>
        private static string Offered(TestGame game, params string[] names) => game.State.PendingChoice == null ? "nothing" : string.Join(",", names.Where(n => game.Options.Any(o => o.Contains(n))));

        [Test]
        public void SearchesForSpecialCards()
        {
            var library = new[]
            {
                Named("Peter", 1, 1, "Spider Hero"), Named("Hero", 1, 1, "Hero"), Named("Web", 1, 1, "Spider"), TestCards.WithStats(MockDecks.Card("Wall", "{G}", "Creature \u2014 Wall", "Defender"), "0", "4"),
                Artifact("Five", 5), Artifact("Six", 6), MockDecks.Card("Tower", "", "Artifact Land", "{T}: Add {C}."), Instant("You gain 5 life."), WithFlash("Quick"), Named("Two", 2, 2), MockDecks.Creature("Three", "{2}{G}", "Bear", 3, 3)
            };
            foreach (var (name, mana, expected) in new[]
            {
                ("Shield-Wall Sentinel", "CCCC", "Wall"), ("Treasure Mage", "UCC", "Six"), ("Mystical Teachings", "UCCC", "Instant,Quick"), ("Radioactive Spider", "G", "Peter"), ("Sojourner's Companion", "CC", "Tower"), ("Prime Speaker Vannifar", "", "Three")
            })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                foreach (var definition in library) game.PutOnTop(0, definition);
                var card = game.Put(0, Real(name), name == "Radioactive Spider" || name == "Prime Speaker Vannifar" ? ZoneType.Battlefield : ZoneType.Hand);
                if (name == "Radioactive Spider") game.GiveMana(0, "CC");
                else game.GiveMana(0, mana);
                if (name == "Radioactive Spider") game.Use(0, card, "Search");
                else if (name == "Prime Speaker Vannifar")
                {
                    game.Put(0, MockDecks.Creature("Fodder", "{1}{G}", "Rat", 1, 1));
                    game.Use(0, card, "Search");
                }
                else if (name == "Sojourner's Companion") game.Use(0, card, "landcycling");
                else game.Submit(new CastSpell(0, card.InstanceId));
                for (var i = 0; i < 10 && Offered(game, library.Select(c => c.Name.Split(':')[0]).ToArray()).Length == 0 || game.State.PendingChoice == null; i++)
                {
                    if (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.IndexOf("Yes")));
                    else game.ResolveStack();
                }
                Assert.That(Offered(game, library.Select(c => c.Name.Split(':')[0]).ToArray()), Is.EqualTo(expected), name);
                var first = expected.Split(',')[0];
                Finish(game, first);
                Assert.That((name == "Prime Speaker Vannifar" ? game.Player(0).Battlefield : game.Player(0).Hand).Any(c => c.Name.StartsWith(first)), Is.True, name);
            }
        }

        [Test]
        public void CardsAmongTheTopOnes()
        {
            // Tony Stark, Kolvori, Reality Heist and Ashe
            foreach (var (card, text, mana, count, expected, most) in new[]
            {
                (Two("Tony Stark"), "Look at the top four", "C", 4, "Ring,Gem", 1), (Two("Kolvori, God of Kinship"), "Look at the top six", "GC", 6, "Rosa", 1),
                (Real("Reality Heist"), "", "UUCCCCC", 7, "Ring,Gem", 2), (Real("Ashe, Princess of Dalmasca"), "", "", 5, "Ring,Gem", 1)
            })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var last = game.PutOnTop(0, Artifact("Deep"));
                for (var i = 0; i < count - 4; i++) game.PutOnTop(0, Forest);
                foreach (var definition in new[] { Legend("Rosa"), Bear, Artifact("Ring"), Artifact("Gem") }) game.PutOnTop(0, definition);
                if (card.Name.StartsWith("Ashe")) game.Attack((game.Put(0, card), At(1)));
                else if (text.Length == 0) Play(game, 0, card, mana);
                else
                {
                    var permanent = game.Put(0, card);
                    game.GiveMana(0, mana);
                    game.Use(0, permanent, text);
                }
                game.ResolveStack();
                Assert.That(Offered(game, "Rosa", "Bear", "Ring", "Gem", "Deep"), Is.EqualTo(expected), card.Name);
                for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => expected.Split(',').Any(o.Contains))));
                Finish(game);
                Assert.That((game.Player(0).Hand.Count, game.Player(0).Hand.All(c => expected.Contains(c.Name)), last.Zone), Is.EqualTo((most, true, ZoneType.Library)), card.Name);
                Assert.That(string.Join(",", game.Player(0).Library.Skip(game.Player(0).Library.Count - (count - most)).Select(c => c.Name).Where(n => n != "Forest").OrderBy(n => n)), Is.EqualTo(card.Name.StartsWith("Kolvori") ? "Bear,Gem,Ring" : most == 2 ? "Bear,Rosa" : game.Player(0).Hand[0].Name == "Ring" ? "Bear,Gem,Rosa" : "Bear,Ring,Rosa"), card.Name);
            }

            // Deploy the Gatewatch
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                foreach (var name in new[] { "Deep", "Jaya", "Bear", "Nissa", "Ring", "Gideon", "Wolf", "Elf" }) game.PutOnTop(0, name == "Jaya" || name == "Nissa" || name == "Gideon" || name == "Deep" ? Walker(name) : Named(name, 1, 1));
                Play(game, 0, Real("Deploy the Gatewatch"), "WWCCCC");
                game.ResolveStack();
                Assert.That(Offered(game, "Deep", "Jaya", "Bear", "Nissa", "Ring", "Gideon", "Wolf", "Elf"), Is.EqualTo("Jaya,Nissa,Gideon"));
                for (var i = 0; i < 3 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Jaya") || o.Contains("Gideon"))));
                Finish(game);
                Assert.That(string.Join(",", game.Player(0).Battlefield.Select(c => c.Name + c.GetCounters(CounterType.Loyalty)).OrderBy(n => n)), Is.EqualTo("Gideon3,Jaya3"));
            }

            // Niv-Mizzet Reborn
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                foreach (var colors in new[] { "WUB", "W", "UB", "WU", "WU", "RG", "GB", "", "RW", "G" }) game.PutOnTop(0, MockDecks.Creature("Card" + colors, colors.Length == 0 ? "{2}" : string.Concat(colors.Select(c => "{" + c + "}")), "Bear", 2, 2));
                Play(game, 0, Real("Niv-Mizzet Reborn"), "WUBRG");
                Finish(game);
                Assert.That(string.Join(",", game.Player(0).Hand.Select(c => c.Name).OrderBy(n => n)), Is.EqualTo("CardGB,CardRG,CardRW,CardUB,CardWU"), "One for each pair that is there, and only cards of exactly two colors.");
            }

            // Archghoul of Thraben
            foreach (var (isZombie, answer, zone) in new[] { (true, "into your hand", ZoneType.Hand), (false, "into your graveyard", ZoneType.Graveyard), (false, "Leave", ZoneType.Library) })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Archghoul of Thraben"));
                var ghoul = game.Put(0, Named("Ghoul", 2, 2, "Zombie"));
                var top = game.PutOnTop(0, isZombie ? Named("Zed", 2, 2, "Zombie") : Bear);
                Effects(game).Destroy(new[] { ghoul.InstanceId });
                Finish(game, answer);
                Assert.That(top.Zone, Is.EqualTo(zone));
            }
        }

        /// <summary>A planeswalker that costs {G}{G} and has 3 loyalty.</summary>
        private static CardDefinition Walker(string name) => MockDecks.Card(name, "{G}{G}", "Legendary Planeswalker \u2014 " + name, "+1: You gain 1 life.", loyalty: 3);

        /// <summary>Whether player 0 can cast or use this card with the mana of what they control.</summary>
        private static bool Affords(TestGame game, CardInstance card) =>
            LegalActionGenerator.GetPlays(game.State, 0).Any(a => (a is CastSpell spell && spell.CardId == card.InstanceId) || (a is ActivateAbility ability && ability.CardId == card.InstanceId));

        [Test]
        public void ManaForSpecialSpells()
        {
            string Casts(CardDefinition land, params CardDefinition[] cards)
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                game.Put(0, land);
                return string.Join(",", cards.Where(c => Affords(game, game.Put(0, c, ZoneType.Hand))).Select(c => c.Name));
            }
            string Uses(CardDefinition land, params string[] subtypes)
            {
                var game = new TestGame(2).Main();
                game.Put(0, land);
                return string.Join(",", subtypes.Where(s => Affords(game, game.Put(0, TestCards.WithStats(MockDecks.Card(s, "{G}", "Creature \u2014 " + s, "{G}: You gain 1 life."), "1", "1")))));
            }
            Assert.That(Casts(Real("Gallifrey Council Chamber"), Named("Doctor", 1, 1, "Time Lord Doctor"), Named("Cyber", 1, 1, "Alien"), Bear), Is.EqualTo("Doctor,Cyber"));
            Assert.That(Uses(Real("Gallifrey Council Chamber"), "Time Lord", "Alien", "Bear"), Is.EqualTo("Time Lord,Alien"));
            Assert.That(Casts(Real("The Seedcore"), Named("Germ", 1, 1, "Phyrexian"), MockDecks.Card("Oil", "{G}", "Enchantment \u2014 Phyrexian", ""), Bear), Is.EqualTo("Germ"));
            Assert.That(Casts(Real("Villainous Hideout"), Named("Doom", 1, 1, "Villain"), Bear), Is.EqualTo("Doom"));
            Assert.That(Uses(Real("Villainous Hideout"), "Villain", "Bear"), Is.EqualTo("Villain"));

            // Sarkhan, Fireblood
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var (dragon, bear) = (game.Put(0, MockDecks.Creature("Wyrm", "{R}{G}", "Dragon", 4, 4), ZoneType.Hand), game.Put(0, Bear, ZoneType.Hand));
                var sarkhan = game.Put(0, Real("Sarkhan, Fireblood"));
                game.Use(0, sarkhan, "Add two mana");
                game.ResolveStack();
                for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("{R}{G}") || o.Contains("{G}{R}") || o.Contains(i == 0 ? "{R}" : "{G}"))));
                Assert.That((CanCast(game, dragon), CanCast(game, bear)), Is.EqualTo((true, false)));
                game.Submit(new CastSpell(0, dragon.InstanceId));
                Finish(game);
                Assert.That(dragon.Zone, Is.EqualTo(ZoneType.Battlefield));
            }

            // Sunken Citadel: one mana for anything, or two for abilities of lands.
            {
                var game = new TestGame(2).Main();
                var citadel = game.Put(0, Real("Sunken Citadel"), ZoneType.Hand);
                game.Submit(new PlayLand(0, citadel.InstanceId));
                Finish(game, "Green", "{G}");
                Assert.That(citadel.IsTapped, Is.True);
                Effects(game).SetTapped(citadel.InstanceId, false);
                var (keep, ring) = (game.Put(0, MockDecks.Card("Keep", "", "Land", "{2}: You gain 1 life.")), game.Put(0, MockDecks.Card("Ring", "{1}", "Artifact", "{2}: You gain 1 life.")));
                Assert.That((Affords(game, keep), Affords(game, ring), Affords(game, game.Put(0, Bear, ZoneType.Hand)), Affords(game, game.Put(0, MockDecks.Creature("Imp", "{R}", "Imp", 1, 1), ZoneType.Hand))), Is.EqualTo((true, false, false, false)), "A Bear costs two.");
                Assert.That(Affords(game, game.Put(0, Named("Elf", 1, 1), ZoneType.Hand)), Is.True);
            }

            // Meteor Crater
            foreach (var colors in new[] { "", "G", "RG" })
            {
                var game = new TestGame(2).Main();
                var crater = game.Put(0, Real("Meteor Crater"));
                foreach (var color in colors) game.Put(0, Colored(color.ToString()));
                game.Put(1, Colored("U"));
                var cards = "WUBRG".Select(c => game.Put(0, MockDecks.Creature("Imp" + c, "{" + c + "}", "Imp", 1, 1), ZoneType.Hand)).ToList();
                Assert.That(string.Concat(cards.Where(c => Affords(game, c)).Select(c => c.Name.Last())), Is.EqualTo(colors));
                Assert.That(crater.IsTapped, Is.False);
            }

            // Tarnation Vista
            {
                var game = new TestGame(2).Main();
                var vista = game.Put(0, Real("Tarnation Vista"), ZoneType.Hand);
                game.Submit(new PlayLand(0, vista.InstanceId));
                Finish(game, "Black", "{B}");
                Assert.That(vista.IsTapped, Is.True);
                Effects(game).SetTapped(vista.InstanceId, false);
                Assert.That(ManaFrom(game, vista), Is.EqualTo("B"));
                Effects(game).SetTapped(vista.InstanceId, false);
                foreach (var colors in new[] { "R", "G", "GG", "WU" }) game.Put(0, Colored(colors));
                game.Player(0).ManaPool.Clear();
                game.GiveMana(0, "C");
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Last(t => t.CardId == vista.InstanceId));
                Answer(game);
                Assert.That(string.Concat("WUBRGC".Select((c, i) => new string(c, game.Player(0).ManaPool[(ManaType)i]))), Is.EqualTo("RG"));
            }

            // Great Arashin City
            Assert.That(string.Join(",", new[] { MockDecks.BasicLand('G'), MockDecks.BasicLand('W'), MockDecks.BasicLand('B') }.Select(land => EntersTapped(Real("Great Arashin City"), land))), Is.EqualTo("False,False,True"));

            // Oath of Nissa
            foreach (var hasOath in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                if (hasOath) game.Put(0, Real("Oath of Nissa"));
                for (var i = 0; i < 2; i++) game.Put(0, MockDecks.BasicLand('U'));
                Assert.That((Affords(game, game.Put(0, Walker("Jaya"), ZoneType.Hand)), Affords(game, game.Put(0, Named("Elf", 1, 1), ZoneType.Hand))), Is.EqualTo((hasOath, false)));
            }
        }
        [Test]
        public void OneTargetForEachOpponent()
        {
            // Welcome to . . . and Jurassic Park
            {
                var game = new TestGame(3).Main();
                var (one, two, own) = (game.Put(1, Artifact("One")), game.Put(2, Artifact("Two")), game.Put(0, Artifact("Own")));
                var golem = game.Put(1, TestCards.WithStats(MockDecks.Card("Golem", "{1}", "Artifact Creature \u2014 Golem", ""), "1", "1"));
                var saga = Play(game, 0, Two("Welcome to . . ."), "GGC");
                Finish(game, "One", "Two");
                Assert.That(string.Join(",", new[] { one, two, own, golem }.Select(c => $"{c.Power}{c.Toughness}{c.IsCreature}{c.HasKeyword(Keyword.Defender)}")), Is.EqualTo("04TrueTrue,04TrueTrue,00FalseFalse,11TrueFalse"));
                GoToChapter(game, saga, 2);
                var dinosaur = game.Named(0, "Dinosaur").Single();
                Assert.That((dinosaur.Power, dinosaur.HasKeyword(Keyword.Trample), dinosaur.HasKeyword(Keyword.Haste)), Is.EqualTo((3, true, true)));
                var old = game.Put(0, Named("Rex", 5, 5, "Dinosaur"), ZoneType.Graveyard);
                GoToChapter(game, saga, 3);
                Assert.That((one.Zone, two.Zone, own.Zone, golem.Zone, saga.Zone, saga.Name, saga.Effective.HasType("Land")), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield, "Jurassic Park", true)));
                Assert.That(ManaFrom(game, saga), Is.EqualTo("G"));
                for (var i = 0; i < 2; i++) game.Put(0, Forest, ZoneType.Graveyard);
                game.GiveMana(0, "G");
                Assert.That(CanCast(game, old), Is.False, "Two other cards are not enough.");
                game.Put(0, Bear, ZoneType.Graveyard);
                game.Submit(new CastSpell(0, old.InstanceId, option: "Escape"));
                Finish(game);
                Assert.That((old.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Battlefield, 0)));
            }

            // Battle at the Helvault
            {
                var game = new TestGame(3).Main();
                var (own, one, two) = (game.Put(0, Bear), game.Put(1, Artifact("One")), game.Put(2, Named("Two", 2, 2)));
                var (tale, land) = (game.Put(1, MockDecks.Card("Tale", "{G}", "Enchantment \u2014 Saga", "I, II, III \u2014 You gain 1 life.")), game.Put(2, Forest));
                var saga = Play(game, 0, Real("Battle at the Helvault"), "WWCCCC");
                game.ResolveStack();
                Assert.That(Offered(game, "Bear", "One", "Two", "Tale", "Forest", "Helvault"), Is.EqualTo("Bear"));
                Finish(game, "No target", "One", "Two");
                Assert.That(string.Join(",", new[] { own, one, two, tale, land }.Select(c => c.Zone)), Is.EqualTo("Battlefield,Battlefield,Battlefield,Battlefield,Battlefield"));
                GoToChapter(game, saga, 2, "One", "Two", "No target");
                Assert.That(string.Join(",", new[] { one, two }.Select(c => c.Zone)), Is.EqualTo("Exile,Exile"));
                GoToChapter(game, saga, 3);
                var angel = game.Named(0, "Avacyn").Single();
                Assert.That((angel.Power, angel.HasKeyword(Keyword.Flying) && angel.HasKeyword(Keyword.Vigilance) && angel.HasKeyword(Keyword.Indestructible), one.Zone, two.Zone, saga.Zone), Is.EqualTo((8, true, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
            }

            // Unexplained Absence
            {
                var game = new TestGame(3).Main();
                var (own, one, two) = (game.Put(0, Bear), game.Put(1, Artifact("One")), game.Put(2, Named("Two", 2, 2)));
                Play(game, 0, Real("Unexplained Absence"), "WCCC", On(own), On(one), On(two));
                Finish(game);
                Assert.That(string.Join(",", new[] { own, one, two }.Select(c => c.Zone)), Is.EqualTo("Exile,Exile,Exile"));
                Assert.That(string.Join(",", game.State.Players.Select(p => p.Battlefield.Count(c => c.IsFaceDown && c.Power == 2 && c.Effective.Keywords.Any(k => k.StartsWith("Ward"))))), Is.EqualTo("1,1,1"));
            }

            // Elminster's Simulacrum
            {
                var game = new TestGame(3).Main();
                var (one, two, own) = (game.Put(1, Named("One", 1, 1)), game.Put(2, Named("Two", 2, 2)), game.Put(0, Bear));
                Play(game, 0, Real("Elminster's Simulacrum"), "UUCCCC", On(one), On(two));
                Finish(game);
                Assert.That(string.Join(",", game.Player(0).Battlefield.Where(c => c.IsToken).Select(c => c.Name)), Is.EqualTo("One,Two"));
                game.GiveMana(0, "UUCCCC");
                game.AssertRejected(new CastSpell(0, game.Put(0, Real("Elminster's Simulacrum"), ZoneType.Hand).InstanceId, targets: new[] { On(own), On(one) }), "");
            }

            // Lich's Relic
            foreach (var pays in new[] { true, false })
            {
                var game = new TestGame(3).Main();
                var (one, two, walker, bear) = (game.Put(1, Named("One", 1, 1)), game.Put(2, Walker("Jaya")), game.Put(2, Named("Two", 1, 1)), game.Put(0, Bear));
                var relic = Play(game, 0, Real("Lich's Relic"), pays ? "BCC" : "B");
                Finish(game, "Yes", "Pay {2}", "One", "Jaya");
                Assert.That(string.Join(",", new[] { one, two, walker }.Select(c => c.Zone)), Is.EqualTo(pays ? "Graveyard,Graveyard,Battlefield" : "Battlefield,Battlefield,Battlefield"));
                Spend(game, relic, "Equip", "CC", On(bear));
                Assert.That((bear.Power, bear.Toughness), Is.EqualTo((4, 3)));
            }
        }

        [Test]
        public void SneakAndFreerunning()
        {
            // Sneak: during the blocks, for returning an unblocked attacker to the hand.
            foreach (var (card, mana) in new[] { (Real("Raphael, the Nightwatcher"), "CRR"), (Real("Kitsune's Technique"), "UC"), (Real("New Generation's Technique"), "GCC"), (Real("Donatello, Gadget Master"), "UC"), (Real("Splinter, Hamato Yoshi"), "B") })
            {
                var game = new TestGame(2).Main();
                EmptyHand(game, 0);
                var (free, blocked, foe) = (game.Put(0, Named("Free", 1, 1)), game.Put(0, Named("Blocked", 1, 1)), game.Put(1, Named("Foe", 1, 4)));
                var spell = game.Put(0, card, ZoneType.Hand);
                game.GiveMana(0, mana);
                bool CanSneak() => CanCast(game, spell);
                Assert.That(CanSneak(), Is.False, card.Name);
                game.Attack((free, At(1)), (blocked, At(1)));
                game.GiveMana(0, mana);
                HandOver(game, 0);
                Assert.That(CanSneak(), Is.False, "Not before the blocks.");
                while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
                game.Submit(new DeclareBlockers(1, new BlockDeclaration(foe.InstanceId, blocked.InstanceId)));
                game.GiveMana(0, mana);
                HandOver(game, 0);
                Assert.That(CanSneak(), Is.True, card.Name);
                var library = game.Player(1).Library.Count;
                game.Submit(new CastSpell(0, spell.InstanceId, option: "Sneak"));
                Finish(game, "Free", "Forest");
                Assert.That((free.Zone, blocked.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)), card.Name);
                if (card.Name.StartsWith("Kitsune")) Assert.That(game.Player(1).Graveyard.Count, Is.EqualTo((library + 1) / 2));
                else if (card.Name.StartsWith("New")) Assert.That(game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land") && c.IsTapped), Is.EqualTo(2));
                else Assert.That((spell.Zone, spell.IsTapped, IsAttacking(game, spell)), Is.EqualTo((ZoneType.Battlefield, true, true)), card.Name);
                if (card.Name.StartsWith("Raphael")) Assert.That((spell.HasKeyword(Keyword.DoubleStrike), blocked.HasKeyword(Keyword.DoubleStrike), foe.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((true, true, false)));
            }

            // Freerunning: after an Assassin or a commander of yours dealt combat damage to a player.
            foreach (var (card, mana) in new[] { (Real("Achilles Davenport"), "UB"), (Real("Viewpoint Synchronization"), "GCC"), (Real("Chain Assassination"), "BC") })
            {
                foreach (var who in new[] { "Assassin", "Commander", "Bear" })
                {
                    var game = new TestGame(2).Main();
                    var attacker = game.Put(0, who == "Commander" ? Legend("Rosa") : Named("Attacker", 2, 2, who), ZoneType.Battlefield, who == "Commander");
                    var spell = game.Put(0, card, ZoneType.Hand);
                    game.Fight(attacker, At(1));
                    game.AdvanceTo(TurnStep.PostcombatMain);
                    game.GiveMana(0, mana);
                    if (card.Name.StartsWith("Chain")) game.Put(1, Bear);
                    var can = CanCast(game, spell);
                    Assert.That(can, Is.EqualTo(who != "Bear"), card.Name + " " + who);
                    if (!can) continue;
                    game.Submit(new CastSpell(0, spell.InstanceId, option: "Freerunning"));
                    Finish(game);
                    Assert.That(spell.Zone, Is.EqualTo(card.Name.StartsWith("Achilles") ? ZoneType.Battlefield : ZoneType.Graveyard));
                }
            }
        }

        [Test]
        public void ItEscapesAlsoWhenSomethingElseGivesItEscape()
        {
            foreach (var (name, mana) in new[] { ("Uro, Titan of Nature's Wrath", "GUC"), ("Kroxa, Titan of Death's Hunger", "BR"), ("Phlage, Titan of Fire's Fury", "RWC") })
            {
                foreach (var isFromHand in new[] { true, false })
                {
                    var game = new TestGame(2).Main();
                    game.Put(0, Real("Underworld Breach"));
                    var giant = game.Put(0, Real(name), isFromHand ? ZoneType.Hand : ZoneType.Graveyard);
                    for (var i = 0; i < 3; i++) game.Put(0, Forest, ZoneType.Graveyard);
                    Play(game, 0, giant, mana, isFromHand ? null : "Escape");
                    Finish(game);
                    Assert.That(giant.Zone, Is.EqualTo(isFromHand ? ZoneType.Graveyard : ZoneType.Battlefield), name + ": it was cast with an escape ability (702.138c).");
                }
            }

            // With two ways to escape, the player chooses. A creature that escapes with a counter gets it either way.
            foreach (var wanted in new[] { "{3}{R}{R}", "{R}{R}" })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Underworld Breach"));
                var ox = game.Put(0, Real("Ox of Agonas"), ZoneType.Graveyard);
                for (var i = 0; i < 9; i++) game.Put(0, Forest, ZoneType.Graveyard);
                Play(game, 0, ox, "RRCCC", "Escape");
                Assert.That(game.Options.Count(o => o.Contains("Escape")), Is.EqualTo(2), string.Join(" | ", game.Options));
                game.Choose(game.Options.FindIndex(o => o.Contains(" " + wanted)));
                Finish(game);
                Assert.That((ox.Zone, Counters(ox), game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Battlefield, 1, wanted.Length > 6 ? 3 : 8)));
            }
        }

        [Test]
        public void PartnersThatFindEachOther()
        {
            foreach (var (first, second) in new[]
            {
                ("Chakram Retriever", "Chakram Slinger"), ("Okaun, Eye of Chaos", "Zndrsplt, Eye of Wisdom"), ("Evie Frye", "Jacob Frye"), ("Jacob Frye", "Evie Frye"), ("Virtus the Veiled", "Gorm the Great"), ("Cazur, Ruthless Stalker", "Ukkima, Stalking Shadow"),
                ("Ukkima, Stalking Shadow", "Cazur, Ruthless Stalker"), ("Kamber, the Plunderer", "Laurine, the Diversion"), ("Rocksteady, Mutant Marauder", "Bebop, Skull & Crossbones"), ("Bebop, Skull & Crossbones", "Rocksteady, Mutant Marauder")
            })
            {
                var game = new TestGame(2).Main();
                foreach (var player in new[] { 0, 1 }) EmptyHand(game, player);
                var (own, foes) = (game.PutOnTop(0, Named(second, 1, 1)), game.PutOnTop(1, Named(second, 1, 1)));
                foreach (var player in new[] { 0, 1 }) game.PutOnTop(player, Bear);
                var card = Play(game, 0, Real(first), "WUBRGCCC");
                Finish(game, "Player 1", "P1", "Yes", second);
                Assert.That((card.Zone, own.Zone, foes.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Library, ZoneType.Hand)), first + ": the target player may find it.");
            }
        }
        [Test]
        public void AlsoWhenAnotherOneEnters()
        {
            // Darksteel Splicer
            {
                var game = new TestGame(4).Main();
                Play(game, 0, Real("Darksteel Splicer"), "WCCCCCC");
                Finish(game);
                Assert.That(Tokens(game, 0, "Phyrexian Golem"), Is.EqualTo(3));
                Play(game, 0, Named("Germ", 1, 1, "Phyrexian"), "G");
                Finish(game);
                Play(game, 0, Bear, "GC");
                Finish(game);
                Assert.That((Tokens(game, 0, "Phyrexian Golem"), game.Named(0, "Phyrexian Golem").All(c => c.HasKeyword(Keyword.Indestructible) && c.Power == 3)), Is.EqualTo((6, true)), "The tokens are Phyrexians too, but tokens.");
            }

            // Ondu Cleric and Thieves' Guild Enforcer
            {
                var game = new TestGame(3).Main();
                Play(game, 0, Real("Ondu Cleric"), "WC");
                Finish(game, "Yes");
                Play(game, 0, Named("Friend", 1, 1, "Ally"), "G");
                Finish(game, "Yes");
                Play(game, 0, Bear, "GC");
                Finish(game, "Yes");
                Assert.That(game.Player(0).Life, Is.EqualTo(43));

                var enforcer = Play(game, 0, Real("Thieves' Guild Enforcer"), "B");
                Finish(game);
                Play(game, 0, Named("Thief", 1, 1, "Rogue"), "G");
                Finish(game);
                Assert.That((game.Player(1).Graveyard.Count, game.Player(2).Graveyard.Count, game.Player(0).Graveyard.Count, enforcer.Power, enforcer.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((4, 4, 0, 1, false)));
                for (var i = 0; i < 4; i++) game.Put(2, Forest, ZoneType.Graveyard);
                Assert.That((enforcer.Power, enforcer.Toughness, enforcer.HasKeyword(Keyword.Deathtouch)), Is.EqualTo((3, 2, true)));
            }

            // Giott, King of the Dwarves
            {
                var game = new TestGame(2).Main();
                FillHand(game, 0, 5);
                var drawn = game.Player(0).Library.Count;
                foreach (var definition in new[] { Real("Giott, King of the Dwarves"), Named("Dwalin", 1, 1, "Dwarf"), MockDecks.Card("Club", "{1}", "Artifact \u2014 Equipment", "Equip {1}"), Bear, Artifact("Ring") })
                {
                    Play(game, 0, definition, "WRGC");
                    game.Player(0).ManaPool.Clear();
                    Finish(game, "Yes", "Forest");
                }
                Assert.That((drawn - game.Player(0).Library.Count, game.Player(0).Graveyard.Count), Is.EqualTo((3, 3)));
            }

            // Marit Lage's Slumber
            {
                var game = new TestGame(2).Main();
                CardDefinition Snow(string name) => MockDecks.Card(name, "", "Basic Snow Land \u2014 Forest", "");
                var slumber = game.Put(0, Real("Marit Lage's Slumber"));
                var land = game.Put(0, Snow("Snowy"), ZoneType.Hand);
                game.Submit(new PlayLand(0, land.InstanceId));
                Assert.That(game.State.Stack.Count, Is.EqualTo(1));
                Finish(game);
                for (var i = 0; i < 7; i++) game.Put(0, Snow("Snowy"));
                game.AdvanceTo(TurnStep.EndStep, 1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game);
                Assert.That((slumber.Zone, Tokens(game, 0)), Is.EqualTo((ZoneType.Battlefield, 0)), "Nine are not enough.");
                game.Put(0, Snow("Snowy"));
                game.AdvanceTo(TurnStep.EndStep, 1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game);
                var avatar = game.Named(0, "Marit Lage").Single();
                Assert.That((slumber.Zone, avatar.Power, avatar.HasKeyword(Keyword.Flying), avatar.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Graveyard, 20, true, true)));
            }

            // Experiment Twelve and Printlifter Ooze
            {
                var game = new TestGame(2).Main();
                var (experiment, ooze) = (game.Put(0, Real("Experiment Twelve")), game.Put(0, Real("Printlifter Ooze")));
                var hidden = game.Put(0, MockDecks.Card("Secret", "{G}", "Creature \u2014 Bear", "Disguise {G}"));
                var cat = game.Put(0, TestCards.WithStats(MockDecks.Card("Cat", "{G}", "Creature \u2014 Cat", "Disguise {G}"), "3", "3"));
                Effects(game).TurnFaceDown(cat.InstanceId);
                Finish(game);
                Spend(game, cat, "disguise cost", "G");
                Assert.That((Counters(cat), Counters(experiment), hidden.Zone), Is.EqualTo((3, 0, ZoneType.Graveyard)));
                var token = game.Named(0, "Ooze").Single(c => c.IsToken);
                Assert.That((Counters(token), token.HasKeyword(Keyword.Trample), ooze.IsFaceDown), Is.EqualTo((3, true, false)), "Three other creatures.");
            }

            // Oath of Gideon
            {
                var game = new TestGame(2).Main();
                Play(game, 0, Real("Oath of Gideon"), "WCC");
                Finish(game);
                var (own, foes) = (Play(game, 0, Walker("Jaya"), "GG"), Play(game, 1, WithFlash("Quick"), "G"));
                Finish(game);
                Assert.That((Tokens(game, 0, "Kor Ally"), own.GetCounters(CounterType.Loyalty), foes.Zone), Is.EqualTo((2, 4, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void WhatCostsLess()
        {
            int Costs(TestGame game, CardDefinition definition, int x = 0)
            {
                var card = game.Put(0, definition, ZoneType.Hand);
                for (var mana = 0; mana < 12; mana++)
                {
                    game.Player(0).ManaPool.Clear();
                    game.GiveMana(0, "WUBRG".Substring(0, 0) + new string('G', mana));
                    if (ActionRules.GetError(game.State, new CastSpell(0, card.InstanceId, x: x == 0 ? (int?)null : x)) == null) return mana;
                }
                return -1;
            }

            // Zimone, Infinite Analyst
            {
                var game = new TestGame(2).Main();
                var zimone = game.Put(0, Real("Zimone, Infinite Analyst"));
                var spell = Sorcery("You gain X life.", "{X}{1}{G}");
                Assert.That(Costs(game, spell, 3), Is.EqualTo(5));
                Play(game, 0, game.Put(0, spell, ZoneType.Hand), "GGG", null, 1);
                Finish(game);
                Assert.That((Counters(zimone), Costs(game, spell, 3)), Is.EqualTo((2, 5)), "Only the first one each turn.");
                game.AdvanceTo(TurnStep.EndStep, 1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                Assert.That((Costs(game, spell, 3), Costs(game, MockDecks.Card("Plain", "{4}{G}", "Sorcery", "You gain 1 life."))), Is.EqualTo((3, 5)));
            }

            // Acolyte of Bahamut
            {
                var game = new TestGame(2).Main();
                game.Put(0, Legend("Rosa"), ZoneType.Battlefield, true);
                game.Put(0, Real("Acolyte of Bahamut"));
                var dragon = MockDecks.Creature("Wyrm", "{4}{G}", "Dragon", 4, 4);
                Assert.That((Costs(game, dragon), Costs(game, MockDecks.Creature("Large", "{4}{G}", "Bear", 4, 4))), Is.EqualTo((3, 5)));
                Play(game, 0, dragon, "GGG");
                Finish(game);
                Assert.That(Costs(game, dragon), Is.EqualTo(5));
            }

            // Oath of Ajani and Tam, the Possibility
            foreach (var name in new[] { "Oath of Ajani", "Tam, the Possibility" })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real(name));
                Assert.That((Costs(game, MockDecks.Card("Jaya", "{2}{G}", "Legendary Planeswalker \u2014 Jaya", "", loyalty: 3)), Costs(game, MockDecks.Creature("Bear", "{2}{G}", "Bear", 2, 2))), Is.EqualTo((2, 3)), name);
            }

            // Rowdy Research and Fast Forward
            {
                var game = new TestGame(4).Main();
                var research = MockDecks.Card("Research", "{6}{G}", "Sorcery", "This spell costs {1} less to cast for each creature that attacked this turn.\nDraw three cards.");
                var forward = MockDecks.Card("Forward", "{4}{G}", "Sorcery", "This spell costs {1} less to cast for each opponent you attacked this turn.\nGoad all creatures your opponents control.");
                Assert.That((Costs(game, research), Costs(game, forward)), Is.EqualTo((7, 5)));
                var attackers = Enumerable.Range(0, 4).Select(i => game.Put(0, Bear)).ToList();
                game.Attack((attackers[0], At(1)), (attackers[1], At(1)), (attackers[2], At(2)), (attackers[3], At(2)));
                game.AdvanceTo(TurnStep.PostcombatMain);
                Assert.That((Costs(game, research), Costs(game, forward)), Is.EqualTo((3, 3)));
                var foes = game.State.Players.Skip(1).Select(p => game.Put(p.PlayerId, Bear)).ToList();
                Play(game, 0, Real("Fast Forward"), "RCC");
                Finish(game);
                Assert.That((foes.All(c => c.Effective.Keywords.Any(k => k.StartsWith("Goaded"))), attackers.Any(c => c.Effective.Keywords.Any(k => k.StartsWith("Goaded")))), Is.EqualTo((true, false)));
                EmptyHand(game, 0);
                Play(game, 0, Real("Rowdy Research"), "UCC");
                Finish(game);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3));
            }
        }

        [Test]
        public void DamageThatIsPreventedOrDoesMore()
        {
            // Ethereal Haze, Eerie Interference and Respite
            foreach (var (name, mana, expected) in new[] { ("Ethereal Haze", "W", "40,40,0,0,37"), ("Eerie Interference", "WCC", "40,38,0,2,37"), ("Respite", "GC", "42,40,0,0,39") })
            {
                var game = new TestGame(3).Main();
                var (one, two, own) = (game.Put(1, Named("One", 2, 9)), game.Put(1, Named("Two", 2, 9)), game.Put(0, Named("Own", 2, 9)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Play(game, 0, Real(name), mana);
                if (name == "Respite")
                {
                    // It counts the attacking creatures as it resolves.
                    game.Player(0).ManaPool.Clear();
                    Finish(game);
                    game.Player(0).Life = 40;
                }
                else Finish(game);
                game.Attack((one, At(0)), (two, At(2)));
                if (name == "Respite") Play(game, 0, Real(name), mana);
                Finish(game);
                game.AdvanceTo(TurnStep.DeclareBlockers, 1);
                game.AdvanceTo(TurnStep.PostcombatMain, 1);
                Play(game, 1, Instant("Target creature deals damage equal to its power to target creature."), "G", On(two), On(own));
                Finish(game);
                var life = string.Join(",", game.State.Players.Take(1).Concat(game.State.Players.Skip(2)).Select(p => p.Life));
                Play(game, 1, Instant("Target creature deals damage equal to its power to target creature."), "G", On(own), On(one));
                Finish(game);
                Play(game, 1, Instant("~ deals 3 damage to target player."), "G", At(0));
                Finish(game);
                Assert.That($"{life},{own.DamageMarked - (name == "Respite" ? 2 : 0)},{one.DamageMarked - (name == "Respite" ? 2 : 0)},{game.Player(0).Life}", Is.EqualTo(expected), name);
            }

            // Blazing Sunsteel
            {
                var game = new TestGame(4).Main();
                var bear = game.Put(0, Named("Large", 2, 9));
                Equip(game, 0, Real("Blazing Sunsteel"), bear);
                Assert.That(bear.Power, Is.EqualTo(5));
                Play(game, 1, Instant("~ deals 3 damage to target creature."), "G", On(bear));
                Finish(game, "P2");
                Assert.That(game.Player(2).Life, Is.EqualTo(37));
            }

            // Needle Drop
            {
                var game = new TestGame(2).Main();
                var (hurt, fresh) = (game.Put(1, Named("Hurt", 2, 3)), game.Put(1, Named("Fresh", 2, 3)));
                Play(game, 0, Instant("~ deals 2 damage to target creature."), "G", On(hurt));
                Finish(game);
                EmptyHand(game, 0);
                var drop = game.Put(0, Real("Needle Drop"), ZoneType.Hand);
                game.GiveMana(0, "R");
                game.AssertRejected(new CastSpell(0, drop.InstanceId, targets: new[] { On(fresh) }), "");
                game.AssertRejected(new CastSpell(0, drop.InstanceId, targets: new[] { At(1) }), "");
                game.Submit(new CastSpell(0, drop.InstanceId, targets: new[] { On(hurt) }));
                Finish(game);
                Assert.That((hurt.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            }

            // Fathom Fleet Swordjack, at a player and at a planeswalker
            foreach (var isWalker in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var walker = game.Put(1, MockDecks.Card("Jaya", "{G}", "Legendary Planeswalker \u2014 Jaya", "", loyalty: 9));
                for (var i = 0; i < 3; i++) game.Put(0, Artifact("Ring" + i));
                game.Attack((game.Put(0, Real("Fathom Fleet Swordjack")), isWalker ? On(walker) : At(1)));
                Finish(game);
                Assert.That((walker.GetCounters(CounterType.Loyalty), game.Player(1).Life), Is.EqualTo(isWalker ? (6, 40) : (9, 37)));
            }

            // Ayara, Widow of the Realm, at a battle; and Atraxa's Fall
            {
                var game = new TestGame(3).Main();
                var ayara = game.Put(0, Two("Ayara, Widow of the Realm"));
                var fodder = game.Put(0, Artifact("Five", 5));
                var siege = game.Put(1, MockDecks.Card("Siege", "{G}", "Battle \u2014 Siege", ""));
                siege.AddCounters("defense", 9);
                game.AssertRejected(new ActivateAbility(0, ayara.InstanceId, 0, new[] { At(0) }), "");
                game.Use(0, ayara, "Sacrifice another", On(siege));
                Finish(game, "Five");
                Assert.That((siege.GetCounters("defense"), game.Player(0).Life, fodder.Zone), Is.EqualTo((4, 45, ZoneType.Graveyard)));
                Play(game, 0, Real("Atraxa's Fall"), "GC", On(siege));
                Finish(game);
                Assert.That(siege.Zone, Is.EqualTo(ZoneType.Graveyard));
            }

            // The Elder Dragon War
            {
                var game = new TestGame(3).Main();
                var (own, foe) = (game.Put(0, Bear), game.Put(1, Named("Foe", 3, 3)));
                Play(game, 0, Real("The Elder Dragon War"), "RRCC");
                Finish(game, "1");
                Assert.That((own.Zone, foe.DamageMarked, string.Join(",", game.State.Players.Select(p => p.Life))), Is.EqualTo((ZoneType.Graveyard, 2, "40,38,38")));
            }
        }

        [Test]
        public void LandsVehiclesAndArmor()
        {
            // Hall of Storm Giants and Hive of the Eye Tyrant
            foreach (var name in new[] { "Hall of Storm Giants", "Hive of the Eye Tyrant" })
            {
                Assert.That((EntersTapped(Real(name), Forest), EntersTapped(Real(name), Forest, Forest)), Is.EqualTo((false, true)), name);
                var game = new TestGame(2).Main();
                var land = game.Put(0, Real(name));
                var foe = game.Put(1, Bear, ZoneType.Graveyard);
                Spend(game, land, "becomes", name[1] == 'a' ? "UCCCCC" : "BCCC");
                Assert.That((land.IsCreature, land.Power, land.Effective.HasType("Land"), land.HasKeyword(Keyword.Menace)), Is.EqualTo((true, name[1] == 'a' ? 7 : 3, true, name[1] != 'a')));
                game.Attack((land, At(1)));
                Finish(game, "Bear");
                Assert.That(foe.Zone, Is.EqualTo(name[1] == 'a' ? ZoneType.Graveyard : ZoneType.Exile));
            }

            // Deluxe Dragster
            {
                var game = new TestGame(2).Main();
                var dragster = game.Put(0, Real("Deluxe Dragster"));
                var (driver, bear) = (game.Put(0, Bear), game.Put(1, Bear));
                var car = game.Put(1, TestCards.WithStats(MockDecks.Card("Car", "{2}", "Artifact \u2014 Vehicle", "Crew 1"), "2", "2"));
                var spell = game.Put(1, Sorcery("You gain 5 life."), ZoneType.Graveyard);
                game.Use(0, dragster, "Crew");
                Finish(game);
                HandOver(game, 1);
                game.Use(1, car, "Crew");
                Finish(game);
                game.Attack((dragster, At(1)));
                Assert.That((CanBlock(game, bear, dragster), driver.IsTapped), Is.EqualTo((false, true)));
                while (game.State.Step != TurnStep.PostcombatMain)
                {
                    if (game.State.PendingChoice != null) Answer(game, "Yes", "Cast", "Sorcery");
                    else if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(1));
                    else game.Pass();
                }
                Assert.That((game.Player(1).Life, game.Player(0).Life, spell.Zone), Is.EqualTo((36, 45, ZoneType.Exile)));
            }

            // Iron Man Armor
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                game.Put(0, Artifact("Ring"));
                var armor = Play(game, 0, Real("Iron Man Armor"), "CCC");
                Finish(game, "Bear");
                Assert.That((bear.Power, bear.Toughness, bear.HasKeyword(Keyword.Flying), armor.AttachedToId == bear.InstanceId), Is.EqualTo((4, 3, true, true)));
                Spend(game, armor, "isn't a creature", "CC");
                Assert.That((armor.IsCreature, armor.Power, armor.Toughness, armor.HasKeyword(Keyword.Flying), armor.AttachedToId == null, bear.Power), Is.EqualTo((true, 2, 2, true, true, 2)), "A creature cannot stay attached (301.5c).");
                Spend(game, armor, "isn't a creature", "CC");
                Assert.That(armor.Power, Is.EqualTo(2), "It is a creature already.");
            }

            // Doctor Doom
            {
                var game = new TestGame(2).Main();
                var doom = Play(game, 0, Real("Doctor Doom"), "BBCCCC");
                Finish(game);
                Assert.That((Tokens(game, 0, "Doombot"), doom.HasKeyword(Keyword.Indestructible)), Is.EqualTo((2, true)));
                Effects(game).MoveCards(game.Named(0, "Doombot").Select(c => c.InstanceId).ToList(), ZoneType.Exile);
                game.Notice();
                Assert.That(doom.HasKeyword(Keyword.Indestructible), Is.False);
                game.Put(0, MockDecks.Card("Scheme", "{B}", "Enchantment \u2014 Plan", ""));
                Assert.That(doom.HasKeyword(Keyword.Indestructible), Is.True);
            }

            // Wall Crawl
            {
                var game = new TestGame(2).Main();
                game.Put(0, Named("Web", 1, 1, "Spider"));
                Play(game, 0, Real("Wall Crawl"), "GCCC");
                Finish(game);
                var spider = game.Named(0, "Spider").Single();
                Assert.That((spider.Power, spider.Toughness, spider.HasKeyword(Keyword.Reach), game.Player(0).Life), Is.EqualTo((3, 2, true, 42)));
                var (wall, bear) = (game.Put(1, TestCards.WithStats(MockDecks.Card("Wall", "{G}", "Creature \u2014 Wall", "Defender"), "0", "4")), game.Put(1, Bear));
                spider.SummoningSickness = false;
                game.Attack((spider, At(1)));
                Assert.That((CanBlock(game, wall, spider), CanBlock(game, bear, spider)), Is.EqualTo((false, true)));
            }

            // Plague Reaver
            {
                var game = new TestGame(3).Main();
                FillHand(game, 0, 2);
                var reaver = game.Put(0, Real("Plague Reaver"));
                game.Use(0, reaver, "Choose target opponent", At(1));
                Finish(game);
                Assert.That((reaver.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 0)));
                game.AdvanceTo(TurnStep.Upkeep, 1);
                Finish(game);
                Assert.That((reaver.Zone, reaver.ControllerId, reaver.OwnerId), Is.EqualTo((ZoneType.Battlefield, 1, 0)));
                var bear = game.Put(1, Bear);
                game.AdvanceTo(TurnStep.EndStep, 1);
                Finish(game);
                Assert.That((bear.Zone, reaver.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
            }

            // Osteomancer Adept, with a Food
            {
                var game = new TestGame(2).Main();
                var adept = game.Put(0, Real("Osteomancer Adept"));
                var (wolf, spell) = (game.Put(0, Named("Wolf", 2, 2), ZoneType.Graveyard), game.Put(0, Instant("You gain 5 life."), ZoneType.Graveyard));
                game.Use(0, adept, "foraging");
                Finish(game);
                game.GiveMana(0, "G");
                Assert.That((CanCast(game, wolf), CanCast(game, spell)), Is.EqualTo((false, false)), "Neither three cards nor a Food.");
                var food = game.Put(0, MockDecks.Card("Food", "{1}", "Artifact \u2014 Food", "{2}, {T}, Sacrifice this artifact: You gain 3 life."));
                Assert.That((CanCast(game, wolf), CanCast(game, spell)), Is.EqualTo((true, false)));
                game.Submit(new CastSpell(0, wolf.InstanceId));
                Finish(game);
                Assert.That((wolf.Zone, wolf.GetCounters("finality"), food.Zone), Is.EqualTo((ZoneType.Battlefield, 1, ZoneType.Graveyard)));
            }
        }
    }
}

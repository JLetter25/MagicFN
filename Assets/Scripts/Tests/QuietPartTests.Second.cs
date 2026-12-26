using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    // Cards that did something else in a watched game than their text says, or whose effect no watched game had shown.
    public sealed partial class QuietPartTests
    {
        // ---------------------------------------------------------------- Whom something attacks that enters attacking

        [Test]
        public void KaaliasCreatureAttacksTheSameOpponent()
        {
            foreach (var victim in new[] { 1, 2, 3 })
            {
                var game = new TestGame().Main();
                var kaalia = game.Put(0, Real("Kaalia of the Vast"));
                game.Put(victim, MockDecks.Card("Walker", "{3}", "Planeswalker \u2014 Test", "+1: You gain 1 life.", 0, 0, 5));
                EmptyHand(game, 0);
                var angel = game.Put(0, Creature(4, 4, "Defender", "Angel"), ZoneType.Hand);
                game.Attack((kaalia, At(victim)));
                game.ResolveStack();
                Assert.That(game.Options.Any(o => o.StartsWith("P")), Is.False, "Only which creature it is.");
                Finish(game);
                Assert.That((angel.Zone, angel.IsTapped, angel.AttackTarget.PlayerId.Value), Is.EqualTo((ZoneType.Battlefield, true, victim)));
            }
        }

        [Test]
        public void KaaliasCreatureDoesNotAttackWhenThatOpponentHasLeft()
        {
            var game = new TestGame().Main();
            var kaalia = game.Put(0, Real("Kaalia of the Vast"));
            EmptyHand(game, 0);
            var angel = game.Put(0, Creature(4, 4, "Vigilance", "Angel"), ZoneType.Hand);
            game.Attack((kaalia, At(2)));
            game.Submit(new Concede(2));
            Finish(game);
            Assert.That((angel.Zone, angel.IsTapped, IsAttacking(game, angel)), Is.EqualTo((ZoneType.Battlefield, true, false)));
        }

        [Test]
        public void TheMotherOfOwlbearCubAttacksTheSamePlayer()
        {
            var game = new TestGame().Main();
            var cub = game.Put(0, Real("Owlbear Cub"));
            for (var i = 0; i < 8; i++) game.Put(3, Forest);
            var mother = game.PutOnTop(0, Named("Mother", 5, 5));
            game.Attack((cub, At(3)));
            Finish(game, "Mother");
            Assert.That((mother.Zone, mother.IsTapped, mother.AttackTarget.PlayerId.Value), Is.EqualTo((ZoneType.Battlefield, true, 3)));

            game = new TestGame().Main();
            cub = game.Put(0, Real("Owlbear Cub"));
            for (var i = 0; i < 8; i++) game.Put(3, Forest);
            game.Attack((cub, At(1)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(0), "This player has fewer lands.");
        }

        [Test]
        public void AdelinesTokensAttackAPlayerOrAPlaneswalker()
        {
            var game = new TestGame().Main();
            var adeline = game.Put(0, Real("Adeline, Resplendent Cathar"));
            var walker = game.Put(2, MockDecks.Card("Walker", "{3}", "Planeswalker \u2014 Test", "+1: You gain 1 life.", 0, 0, 5));
            game.Attack((adeline, At(1)));
            game.ResolveStack();
            // Only one of the three opponents has a planeswalker.
            Assert.That(string.Join("/", game.Options), Is.EqualTo("Walker/P2"));
            game.Choose(0);
            Finish(game);
            var tokens = game.Named(0, "Human").ToList();
            Assert.That(string.Join(",", tokens.Select(t => t.AttackTarget.PlayerId?.ToString() ?? game.State.GetCard(t.AttackTarget.CardId.Value).Name).OrderBy(t => t)), Is.EqualTo("1,3,Walker"));
            Assert.That((tokens.All(t => t.IsTapped), adeline.Power), Is.EqualTo((true, 4)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((walker.GetCounters(CounterType.Loyalty), game.Player(1).Life, game.Player(2).Life, game.Player(3).Life), Is.EqualTo((4, 35, 40, 39)));
        }

        [Test]
        public void AdelinesTokensEnterTogether()
        {
            var game = new TestGame().Main();
            var adeline = game.Put(0, Real("Adeline, Resplendent Cathar"));
            game.Put(0, Enchantment("Whenever one or more tokens you control enter, you gain 1 life."));
            game.Put(0, Enchantment("If one or more tokens would be created under your control, twice that many of those tokens are created instead."));
            game.Attack((adeline, At(1)));
            Finish(game);
            var tokens = game.Named(0, "Human").ToList();
            Assert.That((game.Player(0).Life, string.Join(",", tokens.Select(t => t.AttackTarget.PlayerId.Value).OrderBy(p => p))), Is.EqualTo((41, "1,1,2,2,3,3")));
        }

        [Test]
        public void NajeelasTokenMayAttackAPlaneswalker()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Najeela, the Blade-Blossom"));
            var warrior = game.Put(0, Creature(2, 2, "", "Warrior"));
            game.Put(3, MockDecks.Card("Walker", "{3}", "Planeswalker \u2014 Test", "+1: You gain 1 life.", 0, 0, 5));
            game.Attack((warrior, At(1)));
            game.ResolveStack();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1), "Whether is up to the controller of Najeela.");
            game.Choose(0);
            Assert.That((game.State.DecisionPlayerId, string.Join("/", game.Options)), Is.EqualTo((0, "P1/P2/P3/Walker")), "Whom it attacks is up to the controller of the token.");
            game.Choose(3);
            var token = game.Named(0, "Warrior").Single(c => c.IsToken);
            Assert.That((token.IsTapped, game.State.GetCard(token.AttackTarget.CardId.Value).Name), Is.EqualTo((true, "Walker")));
        }

        // ---------------------------------------------------------------- One event that fits twice

        [Test]
        public void OneWithTheKamiTriggersOnceForEachCreature()
        {
            foreach (var enchantedDies in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var (bear, other) = (game.Put(0, Bear), game.Put(0, Named("Giant", 3, 3)));
                Effects(game).Attach(game.Put(0, Real("One with the Kami")).InstanceId, bear.InstanceId);
                Effects(game).AddCounters(other.InstanceId, CounterType.PlusOnePlusOne, 1);
                game.Notice();
                Kill(game, enchantedDies ? bear : other);
                Assert.That(Tokens(game, 0, "Spirit"), Is.EqualTo(enchantedDies ? 2 : 4));
            }

            // Both at once are two creatures.
            {
                var game = new TestGame(2).Main();
                var (bear, other, plain) = (game.Put(0, Bear), game.Put(0, Named("Giant", 3, 3)), game.Put(0, Named("Ox", 5, 5)));
                Effects(game).Attach(game.Put(0, Real("One with the Kami")).InstanceId, bear.InstanceId);
                Effects(game).AddCounters(other.InstanceId, CounterType.PlusOnePlusOne, 1);
                game.Notice();
                Kill(game, bear, other, plain);
                Assert.That(Tokens(game, 0, "Spirit"), Is.EqualTo(6));
            }
        }
        // ---------------------------------------------------------------- What players read

        /// <summary>Everything that was asked in a game, without what comes before the first turn.</summary>
        private static List<string> Asked(TestGame game) =>
            game.Events.OfType<ChoiceRequested>().Select(e => e.Choice.Prompt).Where(p => !p.StartsWith("Keep your opening hand")).ToList();

        [Test]
        public void WaysToCastSayWhatTheyCost()
        {
            string Ways(string name, string mana, params CardDefinition[] hand)
            {
                var game = new TestGame().Main();
                EmptyHand(game, 0);
                foreach (var card in hand) game.Put(0, card, ZoneType.Hand);
                for (var i = 0; i < 3; i++) game.Put(0, Bear);
                game.Put(0, Bear, ZoneType.Graveyard);
                game.Put(0, MockDecks.BasicLand('B'));
                game.Put(0, Artifact("Rock", 2));
                game.Put(1, Bear);
                var spell = game.Put(0, Real(name), name == "Dread Return" ? ZoneType.Graveyard : ZoneType.Hand);
                game.GiveMana(0, mana);
                game.Submit(new CastSpell(0, spell.InstanceId));
                return string.Join(" | ", game.Options.Where(o => o != "Cancel"));
            }
            Assert.That(Ways("Fury", "RRRRR", Colored("R")), Is.EqualTo("Normally for {3}{R}{R} | Evoke: exile a red card from your hand"));
            Assert.That(Ways("Snuff Out", "BBBB"), Is.EqualTo("Normally for {3}{B} | Instead of its mana cost: pay 4 life"));
            Assert.That(Ways("Winds of Abandon", "WWWWWW"), Is.EqualTo("Normally for {1}{W} | Overload {4}{W}{W}"));
            Assert.That(Ways("Goblin Bushwhacker", "RR"), Is.EqualTo("Normally for {R} | Kicker ({R} more)"));
            Assert.That(Ways("Rowan's Grim Search", "BBB"), Is.EqualTo("Normally for {2}{B} | Bargain (sacrifice an artifact, enchantment, or token)"));
        }

        [Test]
        public void CostsOfSeveralThingsAreWords()
        {
            Cost Read(string cost) => CardCharacteristics.Of(MockDecks.Card("Engine", "{1}", "Artifact", cost + ": Draw a card."), 0).Behavior.Activated[0].Cost;
            Assert.That(Read("Sacrifice a creature").Text, Is.EqualTo("sacrifice a creature"));
            Assert.That(Read("Sacrifice another creature").Text, Is.EqualTo("sacrifice another creature"));
            Assert.That(Read("Sacrifice two artifacts").Text, Is.EqualTo("sacrifice two artifacts"));
            Assert.That(Read("Sacrifice an artifact or creature").Text, Is.EqualTo("sacrifice an artifact or creature"));
            Assert.That(Read("Tap an untapped creature you control").Text, Is.EqualTo("tap a creature you control"));
            Assert.That(Read("Return a land you control to its owner's hand").Text, Is.EqualTo("return a land you control to its owner's hand"));
            Assert.That(Read("Discard two cards").Text, Is.EqualTo("discard two cards"));
            Assert.That(Read("Discard a creature card").Text, Is.EqualTo("discard a creature card"));
            Assert.That(Read("Exile a card from your graveyard").Text, Is.EqualTo("exile a card from your graveyard"));
        }

        [Test]
        public void EverybodyIsAskedAboutTheirOwnCards()
        {
            var game = new TestGame().Main();
            var grinder = game.Put(0, Real("Ruin Grinder"));
            Kill(game, grinder);
            Finish(game);
            Assert.That(Asked(game).Count(p => p == "Ruin Grinder: Discard your hand and draw seven cards?"), Is.EqualTo(4));

            game = new TestGame().Main();
            var heavy = game.Put(0, Real("Shakedown Heavy"));
            game.Attack((heavy, At(1)));
            game.ResolveStack();
            Assert.That((game.State.PendingChoice.PlayerId, game.State.PendingChoice.Prompt), Is.EqualTo((1, "Shakedown Heavy: Have P0 draw a card?")));

            game = new TestGame().Main();
            Play(game, 0, Real("Khorvath's Fury"), "RRRRR");
            Finish(game);
            Assert.That(string.Join(" ", Asked(game)), Is.EqualTo("Khorvath's Fury: are you a friend or a foe? Khorvath's Fury: is P1 a friend or a foe? Khorvath's Fury: is P2 a friend or a foe? Khorvath's Fury: is P3 a friend or a foe?"));
        }

        [Test]
        public void TargetsOfEachOpponentNameThePlayer()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 1, 2, 3 }) for (var i = 0; i < 2; i++) game.Put(player, Bear);
            game.Submit(new Concede(2));
            Play(game, 0, Real("Blatant Thievery"), "UUUUUUU");
            Finish(game);
            Assert.That(string.Join(" ", Asked(game)), Is.EqualTo("Blatant Thievery: choose a permanent of P1. Blatant Thievery: choose a permanent of P3."));
        }

        [Test]
        public void CardsOfAPileAreNamed()
        {
            var game = new TestGame().Main();
            foreach (var name in new[] { "Three", "Two", "One" }) game.PutOnTop(0, Named(name, 1, 1));
            Play(game, 0, Real("Telling Time"), "UU");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Telling Time: put a card into your hand. You see One, Two, Three."));
        }

        [Test]
        public void ButtonsSayWhatIsPrintedOnTheCard()
        {
            // The program reads these texts with other words than the ones that are printed.
            foreach (var (name, text) in new[]
            {
                ("Marit Lage's Slumber", "At the beginning of your upkeep, if you control ten or more snow permanents, sacrifice Marit Lage's Slumber. If you do, create Marit Lage, a legendary 20/20 black Avatar creature token with flying and indestructible."),
                ("Diamond City", "{T}: Move a shield counter from Diamond City onto target creature. Activate only if two or more creatures entered the battlefield under your control this turn."),
            })
            {
                var behavior = CardCharacteristics.Of(Real(name), 0).Behavior;
                Assert.That(behavior.Triggers.Select(t => t.Text).Concat(behavior.Activated.Select(a => a.Text)), Does.Contain(text));
            }
        }

        [Test]
        public void ACardSaysWhyItsAbilityCannotBeUsed()
        {
            var game = new TestGame().Main();
            var city = game.Put(0, Real("Diamond City"));
            Effects(game).AddCounters(city.InstanceId, "shield", 1);
            var bear = game.Put(0, Bear);
            var move = city.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Move a shield counter"));
            var error = game.Engine.SubmitAction(new ActivateAbility(0, city.InstanceId, move, new[] { On(bear) })).Error;
            Assert.That(error, Is.EqualTo("Activate only if two or more creatures entered the battlefield under your control this turn."));
        }

        [Test]
        public void AnyNumberIsCountedAndNotLimited()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 2; i++) game.Put(0, Bear);
            Play(game, 0, Real("Abdel Adrian, Gorion's Ward"), "WWWWW");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.Prompt, Does.EndWith("Choose another nonland permanent you control (0 so far)."));
            game.Say("Choose Bear");
            Assert.That(game.State.PendingChoice.Prompt, Does.EndWith("Choose another nonland permanent you control (1 so far)."));
        }

        [Test]
        public void QuestionsNameWhatWasTargeted()
        {
            string Ask(string name, System.Action<TestGame> prepare, params string[] answers)
            {
                var game = new TestGame().Main();
                prepare(game);
                var card = game.Put(0, Real(name), ZoneType.Hand);
                game.GiveMana(0, "WWUUBBRRGGCC");
                game.Submit(new CastSpell(0, card.InstanceId));
                Finish(game, answers);
                return string.Join(" | ", game.Events.OfType<ChoiceRequested>().Where(a => a.Choice.Type == ChoiceType.YesOrNo && a.Choice.Prompt.StartsWith(name)).Select(a => a.Choice.Prompt.Substring(name.Length + 2)));
            }
            Assert.That(Ask("Gravedigger", game => { game.Put(0, Bear, ZoneType.Graveyard); game.Put(0, Named("Cub", 1, 1), ZoneType.Graveyard); }, "Cub"), Is.EqualTo("Return Cub to your hand?"));
            Assert.That(Ask("Munitions Expert", game => game.Put(1, Named("Cub", 1, 1)), "Cub"), Is.EqualTo("Have Munitions Expert deal damage to Cub equal to the number of Goblins you control?"));
            Assert.That(Ask("Fiend Hunter", game => game.Put(1, Named("Cub", 1, 1)), "Cub"), Is.EqualTo("Exile Cub?"), "\"Another target creature\".");
            Assert.That(Ask("Detention Sphere", game => game.Put(1, Artifact("Rock", 2)), "Rock"), Is.EqualTo("Exile Rock and all other permanents with the same name as that permanent?"));
            Assert.That(Ask("Felidar Guardian", game => game.Put(0, Artifact("Rock", 2)), "Rock"), Is.EqualTo("Exile Rock, then return that card to the battlefield under its owner's control?"));
        }

        [Test]
        public void QuestionsAboutOtherCardsUseTheirNames()
        {
            // What a token can do is said about the token, and not about the card that creates it.
            var game = new TestGame().Main(3);
            game.Put(0, Real("Awakening Zone"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Awakening Zone: Create a 0/1 colorless Eldrazi Spawn creature token with \"Sacrifice this token: Add {C}.\"?"));

            game = new TestGame().Main();
            game.Put(1, Real("Grothama, All-Devouring"));
            var cub = game.Put(0, Named("Cub", 5, 5));
            game.Attack((cub, At(1)));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Cub: Have Cub fight Grothama, All-Devouring?"));

            game = new TestGame().Main();
            var (climber, cat) = (game.Put(0, Named("Climber", 2, 2)), game.Put(1, Named("Cat", 2, 2)));
            game.Put(1, Bear);
            Equip(game, 0, Real("Grappling Hook"), climber);
            game.Attack((climber, At(1)));
            game.Choose(ChoiceType.Target, "Cat");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Grappling Hook: Have Cat block Climber this turn?"));
            Answer(game, "Yes");
            Assert.That(CanBlock(game, cat, climber), Is.True);
        }
        // ---------------------------------------------------------------- What no watched game had shown

        /// <summary>The mana that the controller can get from tapping or using this now, one entry for each ability or color.</summary>
        private static string ManaOffered(TestGame game, CardInstance card)
        {
            HandOver(game, card.ControllerId);
            return string.Join(" ", LegalActionGenerator.GetLegalActions(game.State, card.ControllerId).OfType<TapForMana>().Where(t => t.CardId == card.InstanceId)
                .Select(t => t.Describe(game.State)).Select(t => t.Substring(t.IndexOf(" for ") + 5)));
        }

        /// <summary>Uses the ability that adds this mana, and says what was really added.</summary>
        private static string GetMana(TestGame game, CardInstance card, string mana, params string[] answers)
        {
            game.Player(card.ControllerId).ManaPool.Clear();
            HandOver(game, card.ControllerId);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, card.ControllerId).OfType<TapForMana>().First(t => t.CardId == card.InstanceId && (t.Describe(game.State) + " ").Contains($" for {mana} ")));
            Answer(game, answers);
            var pool = game.Player(card.ControllerId).ManaPool;
            return string.Concat("WUBRGC".Select((c, i) => new string(c, pool[(ManaType)i])));
        }

        [Test]
        public void ManaThatNoWatchedGameShowed()
        {
            {
                var game = new TestGame().Main();
                var shop = game.Put(0, Real("Urza's Workshop"));
                game.Put(0, MockDecks.Card("Urza's Mine", "", "Land \u2014 Urza's Mine", "{T}: Add {C}."));
                game.Put(1, MockDecks.Card("Urza's Mine", "", "Land \u2014 Urza's Mine", "{T}: Add {C}."));
                for (var i = 0; i < 2; i++) game.Put(0, Artifact("Rock"));
                Assert.That(ManaOffered(game, shop), Is.EqualTo("{C}"), "Two artifacts are not enough.");
                game.Put(0, Artifact("Rock"));
                Assert.That((ManaOffered(game, shop), GetMana(game, shop, "{C}{C}")), Is.EqualTo(("{C} {C}{C}", "CC")));
            }
            {
                var game = new TestGame().Main();
                var gate = game.Put(0, Real("Baldur's Gate"));
                for (var i = 0; i < 3; i++) game.Put(0, MockDecks.Card("Guildgate", "", "Land \u2014 Gate", "{T}: Add {W}."));
                game.Put(1, MockDecks.Card("Guildgate", "", "Land \u2014 Gate", "{T}: Add {W}."));
                game.GiveMana(0, "CC");
                var use = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(t => t.CardId == gate.InstanceId && t.OptionIndex == 4);
                Assert.That(use.Describe(game.State), Is.EqualTo("Tap Baldur's Gate for {R}{R}{R} (pay {2})"));
                game.Submit(use);
                Assert.That((game.Player(0).ManaPool[ManaType.R], game.Player(0).ManaPool.Total), Is.EqualTo((3, 3)));
            }
            {
                var game = new TestGame().Main();
                for (var i = 0; i < 3; i++) game.Put(0, Bear, ZoneType.Graveyard);
                game.Put(0, Forest, ZoneType.Graveyard);
                game.Put(1, Bear, ZoneType.Graveyard);
                Play(game, 0, Real("Songs of the Damned"), "B");
                game.ResolveStack();
                Assert.That(game.Player(0).ManaPool[ManaType.B], Is.EqualTo(3));
            }
            {
                var game = new TestGame().Main();
                var (mine, theirs) = (game.Put(0, Forest), game.Put(1, Forest));
                Play(game, 0, Real("Rain of Filth"), "B");
                game.ResolveStack();
                var later = game.Put(0, Forest);
                mine.IsTapped = true;
                Assert.That(GetMana(game, mine, "{B} (sacrifice it)"), Is.EqualTo("B"), "Also for a tapped land.");
                Assert.That((mine.Zone, ManaOffered(game, later)), Is.EqualTo((ZoneType.Graveyard, "{G}")), "Only lands that were there then.");
                Assert.That(ManaOffered(game, theirs), Is.EqualTo("{G}"));
            }
            {
                var game = new TestGame().Main();
                var jack = game.Put(0, Real("Orcish Lumberjack"));
                game.Put(0, MockDecks.BasicLand('U'));
                Assert.That(ManaOffered(game, jack), Is.EqualTo(""), "Without a Forest.");
                var forest = game.Put(0, Forest);
                Assert.That(ManaOffered(game, jack).Replace(" (sacrifice a Forest)", ""), Is.EqualTo("{R}{R}{R} {R}{R}{G} {R}{G}{G} {G}{G}{G}"));
                var mana = GetMana(game, jack, "{R}{G}{G}");
                Assert.That((mana, forest.Zone), Is.EqualTo(("RGG", ZoneType.Graveyard)));
            }
            {
                var game = new TestGame().Main();
                var dog = game.Put(0, Real("Arbor Adherent"));
                Assert.That(ManaOffered(game, dog), Is.EqualTo("{W} {U} {B} {R} {G}"), "Without another creature it is only the first ability.");
                Assert.That(GetMana(game, dog, "{U}"), Is.EqualTo("U"));
                dog.IsTapped = false;
                game.Put(0, Named("Wall", 0, 7));
                game.Put(0, Named("Mouse", 1, 1));
                game.Put(1, Named("Fort", 0, 9));
                Assert.That(GetMana(game, dog, "{G}{G}{G}{G}{G}{G}{G}"), Is.EqualTo("GGGGGGG"), "Its own toughness does not count, and neither do creatures of others.");
            }
            {
                var game = new TestGame().Main();
                var guardian = game.Put(0, Real("Axebane Guardian"));
                game.Put(0, Creature(0, 4, "Defender", "Wall"));
                game.Put(0, Bear);
                game.Put(1, Creature(0, 4, "Defender", "Wall"));
                Assert.That((ManaOffered(game, guardian), GetMana(game, guardian, "2 mana in any colors", "{U}")), Is.EqualTo(("2 mana in any colors", "UU")));
            }
            {
                // As long as it is modified, it has a second ability.
                var game = new TestGame().Main();
                var snake = game.Put(0, Real("Orochi Merge-Keeper"));
                Assert.That(ManaOffered(game, snake), Is.EqualTo("{G}"));
                Effects(game).AddCounters(snake.InstanceId, CounterType.PlusOnePlusOne, 1);
                Assert.That((ManaOffered(game, snake), GetMana(game, snake, "{G}{G}")), Is.EqualTo(("{G} {G}{G}", "GG")));
            }
            {
                var game = new TestGame().Main();
                var forum = game.Put(0, Real("Guildmages' Forum"));
                TapForMana White() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(t => t.CardId == forum.InstanceId && t.Describe(game.State).StartsWith("Tap Guildmages' Forum for {W}"));
                game.GiveMana(0, "C");
                game.Submit(White());
                game.GiveMana(0, "U");
                var gold = game.Put(0, Colored("WU"), ZoneType.Hand);
                game.Submit(new CastSpell(0, gold.InstanceId));
                game.ResolveStack();
                Assert.That(Counters(gold), Is.EqualTo(1));
                var plain = game.Put(0, Colored("WW"), ZoneType.Hand);
                forum.IsTapped = false;
                game.GiveMana(0, "C");
                game.Submit(White());
                game.GiveMana(0, "W");
                game.Submit(new CastSpell(0, plain.InstanceId));
                game.ResolveStack();
                Assert.That(Counters(plain), Is.EqualTo(0), "Only one color.");
            }
            {
                var game = new TestGame().Main();
                EmptyHand(game, 0);
                var koth = game.Put(0, Real("Koth, the Geomancer"));
                var mountain = game.Put(0, MockDecks.BasicLand('R'), ZoneType.Hand);
                game.Submit(new PlayLand(0, mountain.InstanceId));
                game.ResolveStack();
                Assert.That((game.Player(1).Life, game.Player(3).Life, game.Player(0).ManaPool[ManaType.R]), Is.EqualTo((39, 39, 1)));
                Effects(game).MoveCards(new[] { game.Put(0, Forest, ZoneType.Hand).InstanceId }, ZoneType.Battlefield);
                Finish(game);
                Assert.That((game.Player(1).Life, game.Player(0).ManaPool.Total), Is.EqualTo((38, 1)), "A Forest adds nothing.");
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("A Realm Reborn"));
                var (rock, bear) = (game.Put(0, Artifact("Rock")), game.Put(0, Bear));
                Assert.That((GetMana(game, rock, "{B}"), GetMana(game, bear, "{U}")), Is.EqualTo(("B", "U")));
                bear.IsTapped = false;
                bear.SummoningSickness = true;
                Assert.That(ManaOffered(game, bear), Is.EqualTo(""), "A creature that has just come cannot be tapped for it.");
                Assert.That(ManaOffered(game, game.Named(0, "A Realm Reborn").Single()), Is.EqualTo(""), "Only other permanents.");
            }
            {
                var game = new TestGame().Main();
                var druid = game.Put(0, Real("Citanul Hierophants"));
                var bear = game.Put(0, Bear);
                Assert.That((ManaOffered(game, druid), ManaOffered(game, bear), ManaOffered(game, game.Put(1, Bear))), Is.EqualTo(("{G}", "{G}", "")));
            }
        }

        /// <summary>How much generic mana this spell costs now besides its colored mana, or -1 when it cannot be cast.</summary>
        private static int Generic(TestGame game, CardInstance card, string colors = "")
        {
            for (var n = 0; n < 20; n++)
            {
                game.Player(card.OwnerId).ManaPool.Clear();
                game.GiveMana(card.OwnerId, colors + new string('C', n));
                if (LegalActionGenerator.GetLegalActions(game.State, card.OwnerId).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId)) return n;
            }
            return -1;
        }

        private static CardDefinition ArtifactCreature(string name, int power, int toughness, string subtype = "Golem") =>
            TestCards.WithStats(MockDecks.Card(name, "{3}", "Artifact Creature \u2014 " + subtype, ""), power.ToString(), toughness.ToString());

        [Test]
        public void ChangedCostsThatNoWatchedGameShowed()
        {
            {
                // For everybody, and also for the spells of opponents. Only generic mana.
                var game = new TestGame().Main();
                game.Put(0, Real("Helm of Awakening"));
                var (rock, bolt) = (game.Put(0, Artifact("Rock", 3), ZoneType.Hand), game.Put(1, MockDecks.Card("Spark", "{2}{R}", "Instant", "Draw a card."), ZoneType.Hand));
                Assert.That(Generic(game, rock), Is.EqualTo(2));
                HandOver(game, 1);
                Assert.That(Generic(game, bolt, "R"), Is.EqualTo(1));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Temur Battlecrier"));
                var (spell, answer) = (game.Put(0, MockDecks.Card("Wave", "{4}{U}", "Instant", "Draw a card."), ZoneType.Hand), game.Put(1, MockDecks.Card("Spark", "{4}{R}", "Instant", "Draw a card."), ZoneType.Hand));
                Assert.That(Generic(game, spell, "U"), Is.EqualTo(3), "Its own power is 4.");
                game.Put(0, Named("Giant", 5, 5));
                game.Put(0, Named("Cub", 3, 3));
                game.Put(1, Named("Giant", 5, 5));
                Assert.That(Generic(game, spell, "U"), Is.EqualTo(2));
                game.Player(0).ManaPool.Clear();
                GoTo(game, TurnStep.Upkeep, 1);
                HandOver(game, 0);
                Assert.That(Generic(game, spell, "U"), Is.EqualTo(4), "Only during your turn.");
            }
            {
                foreach (var (name, color, other) in new[] { ("Oketra's Monument", "W", "B"), ("Bontu's Monument", "B", "W") })
                {
                    var game = new TestGame().Main();
                    game.Put(0, Real(name));
                    CardInstance Card(string cost, string type) => game.Put(0, type == "Creature" ? TestCards.WithStats(MockDecks.Card("Thing", cost, "Creature \u2014 Beast", ""), "2", "2") : MockDecks.Card("Thing", cost, type, "Draw a card."), ZoneType.Hand);
                    Assert.That((Generic(game, Card($"{{2}}{{{color}}}", "Creature"), color), Generic(game, Card($"{{2}}{{{other}}}", "Creature"), other), Generic(game, Card($"{{2}}{{{color}}}", "Sorcery"), color)), Is.EqualTo((1, 2, 2)), name);
                    game.Player(0).ManaPool.Clear();
                    Play(game, 0, Named("Cub", 2, 2), "G");
                    Finish(game);
                    Assert.That((Tokens(game, 0, "Warrior"), game.Player(0).Life, game.Player(2).Life), Is.EqualTo(color == "W" ? (1, 40, 40) : (0, 41, 39)), name);
                }
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Goblin Warchief"));
                var goblin = game.Put(0, MockDecks.Creature("Raider", "{2}{R}", "Goblin", 2, 2), ZoneType.Hand);
                Assert.That((Generic(game, goblin, "R"), Generic(game, game.Put(0, MockDecks.Creature("Cub", "{2}{R}", "Bear", 2, 2), ZoneType.Hand), "R")), Is.EqualTo((1, 2)));
                game.Submit(new CastSpell(0, goblin.InstanceId));
                game.ResolveStack();
                Assert.That((goblin.HasKeyword(Keyword.Haste), game.Named(0, "Goblin Warchief").Single().HasKeyword(Keyword.Haste)), Is.EqualTo((true, true)));
            }
            {
                var game = new TestGame().Main();
                var thing = game.Put(0, Bear, ZoneType.Graveyard);
                Play(game, 0, Real("Honest Rutstein"), "CBG");
                Finish(game);
                Assert.That(thing.Zone, Is.EqualTo(ZoneType.Hand));
                Assert.That((Generic(game, game.Put(0, MockDecks.Creature("Cub", "{2}{R}", "Bear", 2, 2), ZoneType.Hand), "R"), Generic(game, game.Put(0, Artifact("Rock", 2), ZoneType.Hand))), Is.EqualTo((1, 2)));
            }
            {
                var game = new TestGame().Main(1);
                var aura = game.Put(0, Real("Aura of Silence"));
                game.Put(0, Real("Starnheim Courser"));
                var (rock, charm, cub) = (game.Put(1, Artifact("Rock", 2), ZoneType.Hand), game.Put(1, MockDecks.Card("Charm", "{1}{W}", "Enchantment", ""), ZoneType.Hand), game.Put(1, MockDecks.Creature("Cub", "{2}{R}", "Bear", 2, 2), ZoneType.Hand));
                Assert.That((Generic(game, rock), Generic(game, charm, "W"), Generic(game, cub, "R")), Is.EqualTo((4, 3, 2)));
                HandOver(game, 0);
                Spend(game, aura, "Sacrifice", "", On(game.Put(1, Artifact("Relic"))));
                Assert.That((game.Named(1, "Relic").Count(), aura.Zone), Is.EqualTo((0, ZoneType.Graveyard)));
                HandOver(game, 1);
                Assert.That(Generic(game, rock), Is.EqualTo(2));
                GoTo(game, TurnStep.PrecombatMain, 0);
                Assert.That((Generic(game, game.Put(0, Artifact("Rock", 2), ZoneType.Hand)), Generic(game, game.Put(0, MockDecks.Card("Charm", "{1}{W}", "Enchantment", ""), ZoneType.Hand), "W"), Generic(game, game.Put(0, MockDecks.Creature("Cub", "{2}{R}", "Bear", 2, 2), ZoneType.Hand), "R")), Is.EqualTo((1, 0, 2)));
            }
            {
                var game = new TestGame().Main();
                var hamza = game.Put(0, Real("Hamza, Guardian of Arashin"), ZoneType.Hand);
                for (var i = 0; i < 2; i++) Effects(game).AddCounters(game.Put(0, Named("Cub", 1, 1)).InstanceId, CounterType.PlusOnePlusOne, 2);
                Effects(game).AddCounters(game.Put(1, Named("Cub", 1, 1)).InstanceId, CounterType.PlusOnePlusOne, 2);
                Assert.That(Generic(game, hamza, "GW"), Is.EqualTo(2));
                game.Submit(new CastSpell(0, hamza.InstanceId));
                game.ResolveStack();
                Assert.That((Generic(game, game.Put(0, MockDecks.Creature("Giant", "{5}{R}", "Giant", 5, 5), ZoneType.Hand), "R"), Generic(game, game.Put(0, Artifact("Rock", 4), ZoneType.Hand))), Is.EqualTo((3, 4)));
            }
            {
                var game = new TestGame().Main();
                var shuri = game.Put(0, Real("Shuri, Wakandan Inventor"));
                Assert.That((Generic(game, game.Put(0, Artifact("Rock", 2), ZoneType.Hand)), Generic(game, game.Put(0, MockDecks.Card("Charm", "{1}{W}", "Enchantment", ""), ZoneType.Hand), "W")), Is.EqualTo((1, 1)));
                game.Player(0).ManaPool.Clear();
                var (tablet, crown) = (game.Put(0, Artifact("Tablet")), game.Put(0, TestCards.WithStats(MockDecks.Card("Crown", "{4}", "Legendary Artifact Creature \u2014 Golem", ""), "4", "4")));
                game.GiveMana(0, "C");
                game.Use(0, shuri, "becomes a copy", On(tablet), On(crown));
                Finish(game);
                Assert.That((tablet.Name, tablet.Power, tablet.Effective.HasType("Legendary"), game.Named(0, "Crown").Count(), tablet.Zone), Is.EqualTo(("Crown", 4, false, 2, ZoneType.Battlefield)));
                game.AdvanceTo(TurnStep.Upkeep, 1);
                Assert.That(tablet.Name, Is.EqualTo("Tablet"));
            }
        }

        [Test]
        public void PartsThatNoWatchedGameShowed()
        {
            {
                var game = new TestGame().Main();
                var depot = game.Put(0, Real("Power Depot"), ZoneType.Hand);
                game.Submit(new PlayLand(0, depot.InstanceId));
                game.ResolveStack();
                Assert.That((depot.IsTapped, Counters(depot)), Is.EqualTo((true, 1)));
                var (golem, bear) = (game.Put(0, ArtifactCreature("Golem", 3, 3)), game.Put(0, Bear));
                depot.IsTapped = false;
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == depot.InstanceId && t.Describe(game.State).Contains("{R}")));
                Assert.That((CanCast(game, game.Put(0, MockDecks.Card("Wave", "{R}", "Sorcery", "Draw a card."), ZoneType.Hand)), CanCast(game, game.Put(0, MockDecks.Card("Lamp", "{R}", "Artifact", ""), ZoneType.Hand))), Is.EqualTo((false, true)));
                Effects(game).Destroy(new[] { depot.InstanceId });
                game.ResolveStack();
                Assert.That(Offered(game, "Golem", "Bear"), Is.EqualTo("nothing").Or.EqualTo("Golem"));
                Finish(game, "Golem", "Yes");
                Assert.That((Counters(golem), Counters(bear)), Is.EqualTo((1, 0)));
            }
            {
                var game = new TestGame().Main();
                var giant = game.Put(1, Named("Giant", 5, 5));
                var counter = game.Put(1, MockDecks.Card("No", "{U}", "Instant", "Counter target spell."), ZoneType.Hand);
                var cards = game.Player(2).Hand.Count;
                var rise = Play(game, 0, Real("Rise of the Eldrazi"), "CCCCCCCCCCCC", On(giant), At(2));
                game.GiveMana(1, "U");
                HandOver(game, 1);
                game.Submit(new CastSpell(1, counter.InstanceId, targets: new[] { On(rise) }));
                Finish(game);
                Assert.That((giant.Zone, game.Player(2).Hand.Count, rise.Zone), Is.EqualTo((ZoneType.Graveyard, cards + 4, ZoneType.Exile)), "It cannot be countered.");
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Assert.That(game.State.TurnNumber, Is.EqualTo(2));
            }
            {
                // A creature of a type that you have: cast it. Anything else goes to the bottom, also when you do not want it.
                foreach (var (card, answer, zone) in new[] { (Named("Cub", 2, 2), "Yes", ZoneType.Battlefield), (Named("Cub", 2, 2), "No", ZoneType.Library), (MockDecks.Creature("Fish", "{U}", "Fish", 1, 1), "Yes", ZoneType.Library), (Artifact("Rock"), "Yes", ZoneType.Library) })
                {
                    var game = new TestGame().Main(3);
                    game.Put(0, Real("Descendants' Path"));
                    game.Put(0, Named("Wolf", 2, 2));
                    var top = game.PutOnTop(0, card);
                    var next = game.Player(0).Library[1];
                    game.AdvanceTo(TurnStep.Upkeep, 0);
                    game.ResolveStack();
                    Assert.That(game.State.PendingChoice != null, Is.EqualTo(card.Name == "Cub"), card.Name);
                    Finish(game, answer == "Yes" ? "Cast Cub" : "nothing");
                    Assert.That((top.Zone, game.Player(0).Library[0] == next, zone == ZoneType.Library && game.Player(0).Library.Last() != top), Is.EqualTo((zone, true, false)), card.Name + " " + answer);
                }
            }
            {
                var game = new TestGame().Main();
                game.Put(1, Real("Zenith Chronicler"));
                int[] Hands() => game.State.Players.Select(p => p.Hand.Count).ToArray();
                var before = Hands();
                Play(game, 0, Named("Cub", 2, 2), "G");
                game.ResolveStack();
                Assert.That(Hands(), Is.EqualTo(before), "One color.");
                Play(game, 0, Colored("WU"), "WU");
                game.ResolveStack();
                Assert.That(Hands(), Is.EqualTo(new[] { before[0], before[1] + 1, before[2] + 1, before[3] + 1 }));
                Play(game, 0, Colored("BR"), "BR");
                game.ResolveStack();
                Assert.That(Hands(), Is.EqualTo(new[] { before[0], before[1] + 1, before[2] + 1, before[3] + 1 }), "Only the first in each turn.");
            }
            foreach (var forests in new[] { 2, 3 })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < forests; i++) game.Put(0, Forest);
                for (var i = 0; i < 3; i++) game.Put(1, Forest);
                var cabin = game.Put(0, Real("Gingerbread Cabin"), ZoneType.Hand);
                game.Submit(new PlayLand(0, cabin.InstanceId));
                game.ResolveStack();
                Assert.That((cabin.IsTapped, Tokens(game, 0, "Food")), Is.EqualTo(forests == 3 ? (false, 1) : (true, 0)));
            }
            {
                var game = new TestGame().Main();
                var ship = game.Put(0, Real("Weatherlight"));
                var pilot = game.Put(0, Named("Pilot", 3, 3));
                foreach (var card in new[] { Bear, Artifact("Rock"), Legend("Hero"), MockDecks.Card("Tale", "{2}", "Enchantment \u2014 Saga", "(As this Saga enters and after your draw step, add a lore counter.)\nI \u2014 Draw a card."), Forest }) game.PutOnTop(0, card);
                game.Use(0, ship, "Crew 3");
                Finish(game, "Pilot");
                game.Attack((ship, At(1)));
                game.AdvanceTo(TurnStep.EndOfCombat);
                Finish(game, "Tale");
                Assert.That((game.Player(1).Life, InZone(game, "Tale", ZoneType.Hand).Count, InZone(game, "Rock", ZoneType.Library).Count), Is.EqualTo((36, 1, 1)));
                Assert.That(game.Player(0).Library.Skip(game.Player(0).Library.Count - 4).Select(c => c.Name).OrderBy(n => n), Is.EqualTo(new[] { "Bear", "Forest", "Hero", "Rock" }));
                Assert.That(game.Events.OfType<ChoiceRequested>().Last(e => e.Choice.Prompt.StartsWith("Weatherlight")).Choice.Options.Select(o => o.Label).Count(l => l.Contains("Bear") || l.Contains("Forest")), Is.EqualTo(0), "Only historic cards.");
            }
            {
                var game = new TestGame().Main();
                var runner = game.Put(0, Bear);
                Equip(game, 0, Real("Prowler's Helm"), runner);
                var (wall, cat) = (game.Put(1, MockDecks.Creature("Fence", "{G}", "Wall", 0, 4)), game.Put(1, Named("Cat", 2, 2)));
                game.Attack((runner, At(1)));
                game.AdvanceTo(TurnStep.DeclareBlockers);
                Assert.That((CanBlock(game, wall, runner), CanBlock(game, cat, runner)), Is.EqualTo((true, false)));
            }
            {
                var game = new TestGame().Main();
                var shifter = game.Put(0, Real("Shifting Sliver"));
                var (other, theirs, cat) = (game.Put(0, MockDecks.Creature("Spike", "{G}", "Sliver", 1, 1)), game.Put(1, MockDecks.Creature("Spike", "{G}", "Sliver", 1, 1)), game.Put(1, Named("Cat", 2, 2)));
                game.Attack((shifter, At(1)), (other, At(1)));
                game.AdvanceTo(TurnStep.DeclareBlockers);
                Assert.That((CanBlock(game, theirs, shifter), CanBlock(game, theirs, other), CanBlock(game, cat, other)), Is.EqualTo((true, true, false)));
            }
            {
                var game = new TestGame().Main();
                var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
                Play(game, 0, Real("Wrap in Vigor"), "CG");
                game.ResolveStack();
                Effects(game).Destroy(new[] { mine.InstanceId });
                Effects(game).Destroy(new[] { theirs.InstanceId });
                Finish(game);
                Assert.That((mine.Zone, mine.IsTapped, theirs.Zone), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Graveyard)));
            }
            {
                var game = new TestGame().Main();
                var squirrel = game.Put(0, Real("Valley Rotcaller"));
                foreach (var type in new[] { "Squirrel", "Bat", "Lizard", "Rat", "Mouse" }) game.Put(0, MockDecks.Creature(type, "{G}", type, 1, 1));
                game.Put(1, MockDecks.Creature("Rat", "{G}", "Rat", 1, 1));
                game.Attack((squirrel, At(1)));
                Finish(game);
                Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(3).Life), Is.EqualTo((44, 36, 36)));
            }
        }

        [Test]
        public void TokensOfMirrorMarchComeTogether()
        {
            var most = 0;
            for (var before = 0; before < 12; before++)
            {
                var game = new TestGame().Main();
                for (var i = 0; i < before; i++) game.Resolve(0, MockDecks.Card("Gamble", "{R}", "Sorcery", "Flip a coin. If you win the flip, you gain 1 life."), "R");
                game.Put(0, Real("Mirror March"));
                var greeter = game.Put(0, Creature(0, 7, "Whenever another creature enters, you gain 1 life."));
                var (flips, life) = (game.State.History.Count(e => e.Type == TriggerType.FlipsCoin), game.Player(0).Life);
                Play(game, 0, Named("Cub", 2, 2), "G");
                Finish(game);
                var wins = game.State.History.Where(e => e.Type == TriggerType.FlipsCoin).Skip(flips).Count() - 1;
                var tokens = game.Named(0, "Cub").Where(c => c.IsToken).ToList();
                Assert.That((tokens.Count, tokens.Count(t => t.HasKeyword(Keyword.Haste)), game.Player(0).Life), Is.EqualTo((wins, wins, life + wins + 1)), "The last flip is lost.");
                most = System.Math.Max(most, wins);
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Assert.That((game.Named(0, "Cub").Count(), greeter.Zone), Is.EqualTo((1, ZoneType.Battlefield)), "All of them are exiled.");
            }
            Assert.That(most, Is.GreaterThan(1));
        }

        [Test]
        public void SeldomPartsOfRareCards()
        {
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Determined Iteration"));
                game.Resolve(0, Sorcery("Create a 2/2 green Bear creature token named Cub."), "G");
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                Finish(game);
                var cubs = game.Named(0, "Cub").ToList();
                Assert.That((cubs.Count, cubs.Count(c => c.HasKeyword(Keyword.Haste))), Is.EqualTo((2, 1)));
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Assert.That((game.Named(0, "Cub").Count(), game.Named(0, "Cub").Single().HasKeyword(Keyword.Haste)), Is.EqualTo((1, false)));
            }
            {
                // The counters come from one permanent, and any kinds of counters count.
                var game = new TestGame().Main();
                var refinery = game.Put(0, Real("Moxite Refinery"));
                var (rock, cub, other) = (game.Put(0, Artifact("Rock")), game.Put(0, Named("Cub", 1, 1)), game.Put(0, Named("Fox", 1, 1)));
                Effects(game).AddCounters(rock.InstanceId, "charge", 2);
                Effects(game).AddCounters(cub.InstanceId, CounterType.PlusOnePlusOne, 3);
                Effects(game).AddCounters(cub.InstanceId, "shield", 1);
                Effects(game).AddCounters(game.Put(1, Named("Cat", 1, 1)).InstanceId, CounterType.PlusOnePlusOne, 9);
                game.GiveMana(0, "CC");
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == refinery.InstanceId));
                game.Choose(ChoiceType.Mode, "+1/+1 counters");
                Assert.That(string.Join(",", game.Options.Where(o => o != "Cancel")), Is.EqualTo("X = 0,X = 1,X = 2,X = 3,X = 4"));
                Finish(game, "X = 4", "Fox", "+1/+1 counter from", "shield counter from");
                Assert.That((Counters(other), Counters(cub), cub.GetCounters("shield"), rock.GetCounters("charge")), Is.EqualTo((4, 0, 0, 2)));
            }
            {
                var game = new TestGame().Main();
                var (rock, bear, walker, land) = (game.Put(0, MockDecks.Card("Rock", "{1}", "Artifact", "{T}: Add {C}.\n{1}: You gain 1 life.")), game.Put(1, TestCards.WithStats(MockDecks.Card("Elf", "{G}", "Creature \u2014 Elf", "{T}: Add {G}."), "1", "1")), game.Put(0, Walker("Ajani")), game.Put(0, MockDecks.Card("Well", "", "Land", "{T}: Add {C}.\n{1}: You gain 1 life.")));
                game.GiveMana(0, "CC");
                Assert.That((CanUse(game, rock), CanUse(game, walker), CanUse(game, land)), Is.EqualTo((true, true, true)));
                game.Put(1, Real("Clarion Conqueror"));
                Assert.That((CanUse(game, rock), CanUse(game, walker), CanUse(game, land), ManaOffered(game, rock), ManaOffered(game, bear), ManaOffered(game, land)), Is.EqualTo((false, false, true, "", "", "{C}")));
            }
            {
                var game = new TestGame().Main();
                var serpent = game.Put(0, Real("Serpent of Yawning Depths"));
                var bear = game.Put(0, Bear);
                var (kraken, cat) = (game.Put(1, MockDecks.Creature("Squid", "{U}", "Kraken", 1, 1)), game.Put(1, Named("Cat", 1, 1)));
                game.Attack((serpent, At(1)), (bear, At(1)));
                game.AdvanceTo(TurnStep.DeclareBlockers);
                Assert.That((CanBlock(game, kraken, serpent), CanBlock(game, cat, serpent), CanBlock(game, cat, bear)), Is.EqualTo((true, false, true)));
            }
            {
                var game = new TestGame().Main();
                var (merfolk, knight, both, bear, theirs) = (game.Put(0, MockDecks.Creature("Fish", "{U}", "Merfolk", 1, 1)), game.Put(0, MockDecks.Creature("Sir", "{W}", "Knight", 1, 1)), game.Put(0, MockDecks.Creature("Sir Fish", "{W}", "Merfolk Knight", 1, 1)), game.Put(0, Bear), game.Put(1, MockDecks.Creature("Fish", "{U}", "Merfolk", 1, 1)));
                var wave = game.Put(0, Real("Vodalian Wave-Knight"));
                game.Resolve(0, Sorcery("Draw two cards."), "G");
                Finish(game);
                Assert.That((Counters(merfolk), Counters(knight), Counters(both), Counters(bear), Counters(theirs), Counters(wave)), Is.EqualTo((2, 2, 2, 0, 0, 0)));
            }
            {
                // X can be 0, and the spell is exiled then.
                var game = new TestGame().Main();
                var living = game.Put(1, MockDecks.Card("Dream", "", "Sorcery", "Draw two cards."), ZoneType.Graveyard);
                game.Put(1, MockDecks.Card("Wave", "{1}{U}", "Sorcery", "Draw a card."), ZoneType.Graveyard);
                game.Put(0, MockDecks.Card("Flood", "{4}{U}", "Sorcery", "Draw a card."), ZoneType.Graveyard);
                Play(game, 0, Real("Halo Forager"), "CUBRRR");
                game.ResolveStack();
                Assert.That(string.Join(",", game.Options), Is.EqualTo("Don't,X = 0,X = 2"), "Only what there is a card for.");
                Finish(game, "X = 0", "Dream", "Cast");
                Assert.That(living.Zone, Is.EqualTo(ZoneType.Exile));
            }
        }

        [Test]
        public void MorePartsOfRareCards()
        {
            {
                var game = new TestGame().Main();
                var ward = Play(game, 0, Real("Ward Sliver"), "CCCCW");
                Finish(game, "Red");
                var (mine, theirs, bear) = (game.Put(0, MockDecks.Creature("Spike", "{G}", "Sliver", 1, 1)), game.Put(1, MockDecks.Creature("Spike", "{G}", "Sliver", 1, 1)), game.Put(0, Bear));
                var (shock, zap) = (game.Put(0, MockDecks.Card("Shock", "{R}", "Instant", "~ deals 2 damage to target creature."), ZoneType.Hand), game.Put(0, MockDecks.Card("Zap", "{U}", "Instant", "~ deals 2 damage to target creature."), ZoneType.Hand));
                game.GiveMana(0, "RU");
                foreach (var sliver in new[] { ward, mine, theirs }) game.AssertRejected(new CastSpell(0, shock.InstanceId, targets: new[] { On(sliver) }), "protection");
                Assert.That(CanCast(game, shock), Is.True, "On the Bear");
                game.Submit(new CastSpell(0, zap.InstanceId, targets: new[] { On(theirs) }));
                game.ResolveStack();
                Assert.That((theirs.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Deepchannel Mentor"));
                var (fish, bear) = (game.Put(0, MockDecks.Creature("Fish", "{U}", "Fish", 1, 1)), game.Put(0, Bear));
                var cat = game.Put(1, Named("Cat", 2, 2));
                game.Attack((fish, At(1)), (bear, At(1)));
                game.AdvanceTo(TurnStep.DeclareBlockers);
                Assert.That((CanBlock(game, cat, fish), CanBlock(game, cat, bear)), Is.EqualTo((false, true)));
            }
            {
                var game = new TestGame().Main();
                EmptyHand(game, 0);
                game.Put(0, Real("Nexus of Becoming"));
                game.PutOnTop(0, Forest);
                var (cub, rock) = (game.Put(0, TestCards.WithStats(MockDecks.Card("Cub", "{G}", "Creature \u2014 Beast", "Trample"), "1", "1"), ZoneType.Hand), game.Put(0, Artifact("Rock"), ZoneType.Hand));
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                game.ResolveStack();
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3));
                Finish(game, "Yes", "Cub");
                var token = game.Named(0, "Cub").Single(c => c.Zone == ZoneType.Battlefield);
                Assert.That((cub.Zone, token.IsToken, token.Power, token.Toughness, token.HasKeyword(Keyword.Trample), token.Effective.HasType("Beast"), token.Effective.HasType("Golem"), token.Effective.HasType("Artifact")), Is.EqualTo((ZoneType.Exile, true, 3, 3, true, true, true, true)));
                Assert.That(rock.Zone, Is.EqualTo(ZoneType.Hand));
            }
            {
                // One for each creature that attacks this player, and only for this player.
                var game = new TestGame().Main(1);
                game.Put(0, Real("Collective Restraint"));
                game.Put(0, Forest);
                game.Put(0, MockDecks.BasicLand('U'));
                game.Put(0, MockDecks.BasicLand('U'));
                game.Put(0, MockDecks.Card("Taiga", "", "Land \u2014 Mountain Forest", ""));
                var (one, two) = (game.Put(1, Named("One", 1, 1)), game.Put(1, Named("Two", 1, 1)));
                game.GiveMana(1, "CCCCC");
                game.AdvanceTo(TurnStep.DeclareAttackers);
                Assert.That(ActionRules.GetAttackTax(game.State, new[] { new AttackDeclaration(one.InstanceId, At(0)), new AttackDeclaration(two.InstanceId, At(0)) }).Mana.ToString(), Is.EqualTo("{6}"), "Forest, Island and Mountain.");
                Assert.That(ActionRules.GetAttackTax(game.State, new[] { new AttackDeclaration(one.InstanceId, At(0)), new AttackDeclaration(two.InstanceId, At(2)) }).Mana.ToString(), Is.EqualTo("{3}"));
            }
            {
                var game = new TestGame().Main();
                var ace = game.Put(0, Real("Interface Ace"));
                var ship = game.Put(0, TestCards.WithStats(MockDecks.Card("Ship", "{4}", "Artifact \u2014 Vehicle", "Crew 4"), "5", "5"));
                game.Use(0, ship, "Crew 4");
                Finish(game, "Interface Ace");
                Assert.That((ship.IsCreature, ace.IsTapped), Is.EqualTo((true, false)), "It untaps for the first time.");
                var second = game.Put(0, TestCards.WithStats(MockDecks.Card("Boat", "{4}", "Artifact \u2014 Vehicle", "Crew 4"), "5", "5"));
                game.Use(0, second, "Crew 4");
                Finish(game, "Interface Ace");
                Assert.That((second.IsCreature, ace.IsTapped), Is.EqualTo((true, true)));
            }
            {
                var game = new TestGame().Main();
                var bear = game.Put(0, Bear);
                Equip(game, 0, Real("Multiclass Baldric"), bear);
                string Has() => string.Join(",", new[] { Keyword.Lifelink, Keyword.Deathtouch, Keyword.Haste, Keyword.Flying }.Where(k => bear.HasKeyword(k)));
                Assert.That(Has(), Is.EqualTo(""));
                game.Put(1, MockDecks.Creature("Priest", "{W}", "Cleric", 1, 1));
                Assert.That(Has(), Is.EqualTo(""));
                game.Put(0, MockDecks.Creature("Priest", "{W}", "Cleric", 1, 1));
                game.Put(0, MockDecks.Creature("Mage", "{W}", "Wizard", 1, 1));
                Assert.That(Has(), Is.EqualTo("Lifelink,Flying"));
                Effects(game).DealDamage(game.Put(1, Bear).InstanceId, On(bear), 1);
                Assert.That(bear.DamageMarked, Is.EqualTo(1));
                game.Put(0, MockDecks.Creature("Thief", "{W}", "Rogue", 1, 1));
                game.Put(0, MockDecks.Creature("Axe", "{W}", "Warrior", 1, 1));
                Assert.That(Has(), Is.EqualTo("Lifelink,Deathtouch,Haste,Flying"));
                Effects(game).DealDamage(game.Put(1, Bear).InstanceId, On(bear), 9);
                Assert.That((bear.DamageMarked, bear.Zone), Is.EqualTo((1, ZoneType.Battlefield)));
            }
            {
                var game = new TestGame().Main();
                var nissa = game.Put(0, Real("Nissa, Worldsoul Speaker"));
                game.Resolve(0, Sorcery("You get {E}{E}{E}{E}{E}{E}."), "G");
                var (giant, wave) = (game.Put(0, MockDecks.Creature("Giant", "{7}{G}{G}", "Giant", 9, 9), ZoneType.Hand), game.Put(0, MockDecks.Card("Wave", "{7}{G}{G}", "Sorcery", "Draw a card."), ZoneType.Hand));
                Assert.That(CanCast(game, giant), Is.False);
                var forest = game.Put(0, Forest, ZoneType.Hand);
                game.Submit(new PlayLand(0, forest.InstanceId));
                game.ResolveStack();
                Assert.That((game.Player(0).GetCounters(CounterType.Energy), CanCast(game, giant), CanCast(game, wave)), Is.EqualTo((8, true, false)));
                game.Submit(new CastSpell(0, giant.InstanceId));
                Finish(game);
                Assert.That((giant.Zone, game.Player(0).GetCounters(CounterType.Energy), nissa.Zone), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void AbilitiesInCombatThatNoWatchedGameShowed()
        {
            {
                // Mutant token: "Food" is one more kind of token.
                var game = new TestGame().Main();
                game.Put(0, Real("Tippy-Toe, Terrific Partner"));
                game.Resolve(0, Sorcery("Create two 1/1 white Soldier creature tokens. You gain 2 life."), "G");
                Assert.That((Tokens(game, 0, "Soldier"), Tokens(game, 0, "Food")), Is.EqualTo((2, 1)));
                var cards = game.Player(0).Hand.Count;
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
            }
            {
                // Once for each player who is dealt damage, whoever dealt it, but not for tokens.
                var game = new TestGame().Main();
                game.Put(0, Real("Feywild Visitor"));
                var leader = game.Put(0, Legend("Leader"), isCommander: true);
                var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
                game.Resolve(0, Sorcery("Create a 1/1 white Soldier creature token with haste."), "G");
                var soldier = game.Named(0, "Soldier").Single();
                game.Attack((one, At(1)), (two, At(1)), (soldier, At(2)), (leader, At(3)));
                game.AdvanceTo(TurnStep.EndOfCombat);
                Assert.That(Tokens(game, 0, "Faerie Dragon"), Is.EqualTo(2), "For the players 1 and 3.");
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Popular Entertainer"));
                game.Put(0, Legend("Leader"), isCommander: true);
                var bear = game.Put(0, Bear);
                var (cat, dog) = (game.Put(1, Named("Cat", 2, 2)), game.Put(2, Named("Dog", 2, 2)));
                game.Attack((bear, At(1)));
                game.AdvanceTo(TurnStep.EndOfCombat);
                Finish(game);
                Assert.That((cat.Effective.Keywords.Any(k => k.StartsWith("Goaded")), dog.Effective.Keywords.Any(k => k.StartsWith("Goaded"))), Is.EqualTo((true, false)));
            }
            {
                var game = new TestGame().Main();
                var bear = game.Put(0, Bear);
                var top = game.PutOnTop(1, MockDecks.Card("Wave", "{R}", "Sorcery", "You gain 3 life."));
                Play(game, 0, Real("Predators' Hour"), "CB");
                game.ResolveStack();
                Assert.That((bear.HasKeyword(Keyword.Menace), game.Put(0, Named("Late", 1, 1)).HasKeyword(Keyword.Menace)), Is.EqualTo((true, false)));
                game.Attack((bear, At(1)));
                game.AdvanceTo(TurnStep.PostcombatMain);
                Assert.That((top.Zone, top.IsHidden, top.IsKnownTo(0), top.IsKnownTo(1), top.IsKnownTo(2)), Is.EqualTo((ZoneType.Exile, true, true, false, false)));
                Assert.That(CanCast(game, top), Is.False);
                game.GiveMana(0, "U");
                Assert.That(CanCast(game, top), Is.True, "Any mana will do.");
                game.Player(0).ManaPool.Clear();
                GoTo(game, TurnStep.PrecombatMain, 0);
                game.GiveMana(0, "U");
                game.Submit(new CastSpell(0, top.InstanceId));
                game.ResolveStack();
                Assert.That((game.Player(0).Life, top.Zone, top.OwnerId), Is.EqualTo((43, ZoneType.Graveyard, 1)), "Also in a later turn.");
            }
            {
                var game = new TestGame().Main();
                var both = game.Put(0, Real("Raph & Leo, Sibling Rivals"));
                var (one, two) = (game.Put(0, Bear), game.Put(0, Named("Fox", 1, 1)));
                game.Attack((both, At(1)), (one, At(1)), (two, At(1)));
                Finish(game, "Raph", "Fox");
                Assert.That((both.IsTapped, one.IsTapped, two.IsTapped), Is.EqualTo((false, true, false)));
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                game.AdvanceTo(TurnStep.DeclareAttackers);
                game.Attack((both, At(1)), (two, At(1)));
                Finish(game);
                Assert.That((both.IsTapped, two.IsTapped), Is.EqualTo((true, true)), "Not in the second combat.");
                game.AdvanceTo(TurnStep.EndStep);
                Assert.That(game.State.TurnNumber, Is.EqualTo(1));
            }
            {
                var game = new TestGame().Main();
                var raphael = game.Put(0, Real("Raphael, Tag Team Tough"));
                var bear = game.Put(0, Bear);
                game.Attack((raphael, At(1)), (bear, At(2)));
                game.AdvanceTo(TurnStep.EndOfCombat);
                Assert.That((raphael.IsTapped, bear.IsTapped), Is.EqualTo((false, false)));
                game.AdvanceTo(TurnStep.DeclareAttackers);
                Assert.That(game.State.TurnNumber, Is.EqualTo(1));
                game.Attack((raphael, At(1)));
                game.AdvanceTo(TurnStep.EndOfCombat);
                Assert.That(raphael.IsTapped, Is.True, "Only for the first time each turn.");
                game.AdvanceTo(TurnStep.EndStep);
                Assert.That((game.Player(1).Life, game.State.TurnNumber), Is.EqualTo((30, 1)));
            }
            {
                var game = new TestGame().Main();
                var viper = game.Put(0, Real("Ohran Viper"));
                var wall = game.Put(1, Named("Wall", 0, 9));
                game.Attack((viper, At(1)));
                game.AdvanceTo(TurnStep.DeclareBlockers);
                game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(wall.InstanceId, viper.InstanceId) }));
                game.AdvanceTo(TurnStep.CombatDamage);
                Assert.That(wall.Zone, Is.EqualTo(ZoneType.Battlefield));
                game.AdvanceTo(TurnStep.PostcombatMain);
                Assert.That(wall.Zone, Is.EqualTo(ZoneType.Graveyard));
                game = new TestGame().Main();
                viper = game.Put(0, Real("Ohran Viper"));
                game.Attack((viper, At(1)));
                game.AdvanceTo(TurnStep.CombatDamage);
                game.ResolveStack();
                var cards = game.Player(0).Hand.Count;
                Finish(game, "Yes");
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
            }
            {
                // +1/+1 for each opponent that was attacked, for each of the Spirits.
                var game = new TestGame().Main();
                var (soldiers, ghost, bear) = (game.Put(0, Real("Drogskol Reinforcements")), game.Put(0, MockDecks.Creature("Ghost", "{W}", "Spirit", 1, 1)), game.Put(0, Bear));
                var foe = game.Put(1, Bear);
                Effects(game).DealDamage(foe.InstanceId, On(ghost), 1);
                Effects(game).DealDamage(foe.InstanceId, On(bear), 1);
                Assert.That((ghost.DamageMarked, bear.DamageMarked), Is.EqualTo((0, 1)));
                game.Attack((soldiers, At(1)), (ghost, At(2)), (bear, At(3)));
                Finish(game);
                Assert.That((soldiers.Power, ghost.Power, bear.Power), Is.EqualTo((5, 4, 2)));
                Assert.That(game.Put(1, MockDecks.Creature("Ghost", "{W}", "Spirit", 1, 1)).HasKeyword("Melee"), Is.False);
            }
        }

        [Test]
        public void ScenesThatNoWatchedGameShowed()
        {
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Jenson Carthalion, Druid Exile"));
                Play(game, 0, Named("Cub", 2, 2), "G");
                Assert.That(game.State.Stack.Count, Is.EqualTo(1), "One color.");
                game.ResolveStack();
                Play(game, 0, Colored("WU"), "WU");
                Finish(game);
                Assert.That((Asked(game).Count(p => p.Contains("scry")), Tokens(game, 0, "Angel")), Is.EqualTo((1, 0)));
                Play(game, 0, Colored("WUBRG"), "WUBRG");
                Finish(game);
                var angel = game.Named(0, "Angel").Single();
                Assert.That((angel.Power, angel.HasKeyword(Keyword.Flying), angel.HasKeyword(Keyword.Vigilance)), Is.EqualTo((4, true, true)));
                var druid = game.Named(0, "Jenson Carthalion, Druid Exile").Single();
                game.GiveMana(0, "CCCCC");
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(t => t.CardId == druid.InstanceId));
                Assert.That("WUBRG".Select((c, i) => game.Player(0).ManaPool[(ManaType)i]), Is.All.EqualTo(1));
            }
            {
                var game = new TestGame().Main();
                var pup = game.Put(0, Real("Packsong Pup"));
                game.Put(1, MockDecks.Creature("Howler", "{G}", "Wolf", 2, 2));
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                game.ResolveStack();
                Assert.That(Counters(pup), Is.EqualTo(0), "Not a Wolf of somebody else, and not itself.");
                GoTo(game, TurnStep.PrecombatMain, 0);
                game.Put(0, MockDecks.Creature("Howler", "{G}", "Werewolf", 2, 2));
                game.AdvanceTo(TurnStep.BeginningOfCombat);
                game.ResolveStack();
                Assert.That(Counters(pup), Is.EqualTo(1));
                Kill(game, pup);
                Finish(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(42));
            }
            {
                var game = new TestGame().Main();
                var shop = game.Put(0, Real("Thopter Shop"));
                var (one, two, three, rock) = (game.Put(0, ArtifactCreature("One", 1, 1)), game.Put(0, ArtifactCreature("Two", 1, 1)), game.Put(0, ArtifactCreature("Three", 1, 1)), game.Put(0, Artifact("Rock")));
                var cards = game.Player(0).Hand.Count;
                Kill(game, rock);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
                Kill(game, one, two);
                game.ResolveStack();
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
                Kill(game, three);
                game.ResolveStack();
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1), "Once each turn.");
                Spend(game, shop, "Create", "CCW");
                Assert.That(Tokens(game, 0, "Thopter"), Is.EqualTo(1));
            }
            {
                // "That player" is whose artifact it was, and it does not have to be destroyed.
                var game = new TestGame().Main();
                var goblin = game.Put(0, Real("Sardian Avenger"));
                var (theirs, mine, lent) = (game.Put(1, Artifact("Rock")), game.Put(0, Artifact("Rock")), game.Put(2, Artifact("Lamp")));
                game.Put(1, Artifact("Ring"));
                Effects(game).Sacrifice(new[] { theirs.InstanceId });
                Effects(game).Sacrifice(new[] { mine.InstanceId });
                game.Notice();
                game.ResolveStack();
                Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(0).Life), Is.EqualTo((39, 40, 40)));
                Effects(game).MoveCard(lent.InstanceId, ZoneType.Exile);
                game.Notice();
                game.ResolveStack();
                Assert.That(game.Player(2).Life, Is.EqualTo(40));
                game.Put(2, Artifact("Lamp"));
                game.Attack((goblin, At(3)));
                game.ResolveStack();
                Assert.That(goblin.Power, Is.EqualTo(3));
            }
            {
                var game = new TestGame().Main();
                var turtle = Play(game, 0, Real("Michelangelo, Mutant BFF"), "CCGG");
                game.ResolveStack();
                Assert.That(Tokens(game, 0, "Mutagen"), Is.EqualTo(1));
                var (strong, plain) = (game.Put(0, Bear), game.Put(0, Named("Fox", 2, 2)));
                Effects(game).AddCounters(strong.InstanceId, "shield", 1);
                turtle.SummoningSickness = false;
                var (one, two, three, four) = (game.Put(1, Bear), game.Put(1, Bear), game.Put(1, Bear), game.Put(1, Bear));
                game.Attack((turtle, At(1)), (strong, At(1)), (plain, At(1)));
                game.ResolveStack();
                Assert.That(Tokens(game, 0, "Mutagen"), Is.EqualTo(2));
                game.AdvanceTo(TurnStep.DeclareBlockers);
                game.AssertRejected(new DeclareBlockers(1, new[] { new BlockDeclaration(one.InstanceId, strong.InstanceId), new BlockDeclaration(two.InstanceId, strong.InstanceId) }), "");
                game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(one.InstanceId, strong.InstanceId), new BlockDeclaration(two.InstanceId, plain.InstanceId), new BlockDeclaration(three.InstanceId, plain.InstanceId) }));
                Assert.That(four.IsTapped, Is.False);
            }
            {
                var game = new TestGame().Main();
                var bot = Play(game, 0, Real("Towashi Guide-Bot"), "CCCC");
                var fox = game.Put(0, Named("Fox", 1, 1));
                Finish(game, "Fox");
                Assert.That(Counters(fox), Is.EqualTo(1));
                Equip(game, 0, MockDecks.Card("Sword", "{1}", "Artifact \u2014 Equipment", "Equipped creature gets +1/+1.\nEquip {1}"), game.Put(0, Bear));
                Effects(game).AddCounters(game.Put(1, Bear).InstanceId, "shield", 1);
                bot.SummoningSickness = false;
                game.GiveMana(0, "C");
                Assert.That(CanUse(game, bot), Is.False);
                game.GiveMana(0, "C");
                Assert.That(CanUse(game, bot), Is.True, "Two modified creatures.");
            }
            {
                var game = new TestGame().Main();
                var plan = game.Put(0, Real("Claim the Kingdom"));
                var bear = game.Put(0, Bear);
                for (var i = 1; i <= 4; i++)
                {
                    Assert.That((Counters(bear), plan.GetCounters("plan"), plan.Zone), Is.EqualTo((i - 1, i - 1, ZoneType.Battlefield)));
                    Effects(game).MoveCard(game.Put(0, Forest, ZoneType.Hand).InstanceId, ZoneType.Battlefield);
                    Finish(game, "Bear");
                }
                Assert.That((plan.Zone, Counters(bear), bear.GetCounters("indestructible"), bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Graveyard, 4, 1, true)));
            }
            {
                var game = new TestGame().Main();
                var plan = game.Put(0, Real("Doom Reigns Supreme"));
                for (var i = 1; i <= 4; i++) { Effects(game).MoveCard(game.Put(0, MockDecks.Creature("Doom", "{B}", "Villain", 1, 1), ZoneType.Hand).InstanceId, ZoneType.Battlefield); Finish(game); }
                Assert.That((game.Player(1).Life, game.Player(3).Life, game.Player(0).Life, plan.GetCounters("plan")), Is.EqualTo((36, 36, 44, 4)));
                foreach (var name in new[] { "Wave", "Tide", "Flood" }) game.PutOnTop(1, MockDecks.Card(name, "{4}{U}", "Sorcery", "You gain 1 life."));
                game.PutOnTop(1, Forest);
                Effects(game).MoveCard(game.Put(0, MockDecks.Creature("Doom", "{B}", "Villain", 1, 1), ZoneType.Hand).InstanceId, ZoneType.Battlefield);
                Finish(game, "P1", "Wave", "Tide");
                Assert.That((plan.Zone, game.Player(0).Life, game.Player(1).GetZone(ZoneType.Exile).Count), Is.EqualTo((ZoneType.Graveyard, 47, 3)), "Two of the five were cast.");
                Assert.That(string.Join(",", game.Player(1).GetZone(ZoneType.Graveyard).Select(c => c.Name).OrderBy(n => n)), Is.EqualTo("Tide,Wave"));
            }
        }

        [Test]
        public void SpellsAndSagasThatNoWatchedGameShowed()
        {
            {
                var game = new TestGame().Main();
                var cube = game.Put(0, Real("Construct a Cosmic Cube"));
                for (var i = 0; i < 3; i++) { game.Resolve(0, Sorcery("Draw a card."), "G"); Finish(game); }
                Assert.That((Tokens(game, 0, "Villain"), cube.GetCounters("plan")), Is.EqualTo((1, 1)), "Only the second card of a turn.");
                Effects(game).AddCounters(cube.InstanceId, "plan", 5);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                HandOver(game, 0);
                game.Resolve(0, Instant("Draw two cards."), "G");
                Finish(game, "P2");
                Assert.That((cube.Zone, Tokens(game, 0, "Villain")), Is.EqualTo((ZoneType.Graveyard, 2)));
                GoTo(game, TurnStep.PrecombatMain, 2);
                Assert.That(game.State.GetDecider(2), Is.EqualTo(0));
                GoTo(game, TurnStep.PrecombatMain, 3);
                Assert.That((game.State.GetDecider(2), game.State.GetDecider(3)), Is.EqualTo((2, 3)));
            }
            {
                var game = new TestGame().Main();
                var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
                var hero = game.Put(0, Legend("Hero"), ZoneType.Graveyard);
                game.Put(0, Bear, ZoneType.Graveyard);
                var night = Play(game, 0, Real("The Night of the Doctor"), "CCCCWW");
                Finish(game);
                Assert.That((mine.Zone, theirs.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
                GoToChapter(game, night, 2, "Hero", "vigilance");
                Assert.That((hero.Zone, hero.HasKeyword(Keyword.Vigilance), hero.HasKeyword(Keyword.Lifelink), night.Zone), Is.EqualTo((ZoneType.Battlefield, true, false, ZoneType.Graveyard)));
            }
            {
                var game = new TestGame().Main();
                game.PutOnTop(0, Named("One", 1, 1));
                game.PutOnTop(0, Named("Two", 1, 1));
                game.PutOnTop(0, Named("Three", 1, 1));
                var cards = game.Player(0).Hand.Count;
                var ambition = Play(game, 0, Real("Increasing Ambition"), "CCCCB");
                Finish(game, "One");
                Assert.That((game.Player(0).Hand.Count, InZone(game, "One", ZoneType.Hand).Count, ambition.Zone), Is.EqualTo((cards + 1, 1, ZoneType.Graveyard)));
                game.GiveMana(0, "CCCCCCCB");
                game.Submit(new CastSpell(0, ambition.InstanceId));
                Finish(game, "Two", "Three");
                Assert.That((InZone(game, "Two", ZoneType.Hand).Count, InZone(game, "Three", ZoneType.Hand).Count, game.Player(0).Hand.Count, ambition.Zone), Is.EqualTo((1, 1, cards + 3, ZoneType.Exile)));
            }
            {
                var game = new TestGame().Main();
                var machine = game.Put(0, Real("War Machine, Avenging Arsenal"));
                var (strong, plain, home, foe) = (game.Put(0, Bear), game.Put(0, Named("Fox", 2, 2)), game.Put(0, Bear), game.Put(1, Bear));
                foreach (var card in new[] { strong, home, foe }) Effects(game).AddCounters(card.InstanceId, "shield", 1);
                game.Attack((machine, At(1)), (strong, At(1)), (plain, At(1)));
                game.ResolveStack();
                Assert.That(new[] { machine, strong, plain, home, foe }.Select(c => c.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo(new[] { false, true, false, false, false }));
            }
            foreach (var isDescended in new[] { false, true })
            {
                var game = new TestGame().Main();
                var (bear, rock) = (game.Put(1, Bear), game.Put(1, Artifact("Rock")));
                game.Put(1, Artifact("Big Rock", 2));
                if (isDescended) game.Resolve(0, Sorcery("Mill two cards."), "G");
                if (isDescended) Kill(game, game.Put(0, Bear));
                var spell = game.Put(0, Real("Molten Collapse"), ZoneType.Hand);
                game.GiveMana(0, "BR");
                if (!isDescended) game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: new[] { On(bear), On(rock) }, modes: new[] { 0, 1 }), "");
                game.Submit(isDescended ? new CastSpell(0, spell.InstanceId, targets: new[] { On(bear), On(rock) }, modes: new[] { 0, 1 }) : new CastSpell(0, spell.InstanceId, targets: new[] { On(rock) }, modes: new[] { 1 }));
                game.ResolveStack();
                Assert.That((bear.Zone == ZoneType.Graveyard, rock.Zone), Is.EqualTo((isDescended, ZoneType.Graveyard)));
            }
            {
                var game = new TestGame().Main();
                var (bear, moot) = (game.Put(0, Bear), game.Put(0, Real("Assemble the Entmoot")));
                Assert.That(bear.HasKeyword(Keyword.Reach), Is.True);
                game.Resolve(0, Sorcery("You gain 2 life."), "G");
                game.Resolve(0, Sorcery("You gain 3 life."), "G");
                Spend(game, moot, "Sacrifice", "");
                var trees = game.Named(0, "Treefolk").ToList();
                Assert.That((trees.Count, trees.Count(t => t.IsTapped && t.Power == 5 && t.Toughness == 5 && t.GetCounters("reach") == 1 && t.HasKeyword(Keyword.Reach)), bear.HasKeyword(Keyword.Reach)), Is.EqualTo((3, 3, false)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Assert.That(trees[0].Power, Is.EqualTo(5), "X was worked out once.");
            }
            {
                var game = new TestGame().Main();
                var (tapped, ready, killer) = (game.Put(1, Bear), game.Put(1, Named("Fox", 2, 2)), game.Put(0, MockDecks.Creature("Killer", "{B}", "Assassin", 1, 1)));
                tapped.IsTapped = true;
                var fallen = game.Put(0, MockDecks.Creature("Shade", "{B}", "Assassin", 1, 1), ZoneType.Graveyard);
                var saga = Play(game, 0, Real("The Revelations of Ezio"), "CCB");
                game.ResolveStack();
                Assert.That(Offered(game, "Bear", "Fox"), Is.EqualTo("nothing"), "Only one creature is tapped.");
                Finish(game);
                Assert.That((tapped.Zone, ready.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
                GoToChapter(game, saga, 2);
                game.Attack((killer, At(1)));
                Finish(game);
                Assert.That(Counters(killer), Is.EqualTo(1));
                GoToChapter(game, saga, 3, "Shade");
                Assert.That((fallen.Zone, Counters(fallen)), Is.EqualTo((ZoneType.Battlefield, 1)));
            }
            {
                var game = new TestGame().Main();
                var warden = game.Put(0, Real("Warden of the Grove"));
                game.AdvanceTo(TurnStep.EndStep);
                game.ResolveStack();
                Assert.That(Counters(warden), Is.EqualTo(1));
                GoTo(game, TurnStep.PrecombatMain, 0);
                Effects(game).AddCounters(warden.InstanceId, "shield", 1);
                foreach (var wantsToken in new[] { true, false })
                {
                    var cub = Play(game, 0, Named("Cub", 1, 1), "G");
                    Finish(game, wantsToken ? "Spirit" : "counters");
                    Assert.That((Counters(cub), game.Player(0).Battlefield.Count(c => c.IsToken && c.Power == 2 && c.Effective.HasType("Spirit"))), Is.EqualTo(wantsToken ? (0, 1) : (2, 1)), "X is 2, whatever the counters are.");
                }
                game.Resolve(0, Sorcery("Create a 1/1 white Soldier creature token."), "G");
                Finish(game);
                Assert.That(game.State.PendingChoice, Is.Null);
            }
        }

        [Test]
        public void LastCardsThatNoWatchedGameShowed()
        {
            {
                var game = new TestGame().Main();
                var (bear, squid, theirs) = (game.Put(0, Bear), game.Put(0, MockDecks.Creature("Squid", "{U}", "Octopus", 1, 1)), game.Put(1, Bear));
                var saga = Play(game, 0, Real("Summon: Leviathan"), "CCCCUU");
                Finish(game);
                Assert.That((bear.Zone, squid.Zone, theirs.Zone, saga.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield, ZoneType.Hand, ZoneType.Battlefield)));
                GoToChapter(game, saga, 2);
                var fish = game.Put(0, MockDecks.Creature("Fish", "{U}", "Merfolk", 1, 1));
                var cat = game.Put(0, Named("Cat", 1, 1));
                saga.SummoningSickness = false;
                var cards = game.Player(0).Hand.Count;
                game.Attack((saga, At(1)), (squid, At(2)), (fish, At(2)), (cat, At(1)));
                Finish(game);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 3), "One card for each of them.");
                GoToChapter(game, saga, 3);
                Assert.That(saga.Zone, Is.EqualTo(ZoneType.Graveyard), "The last chapter was its end.");
            }
            {
                var game = new TestGame().Main();
                var bear = game.Put(0, Named("Cub", 7, 7));
                Play(game, 0, Real("Level Up"), "CG", On(bear));
                Finish(game);
                Assert.That(Counters(bear), Is.EqualTo(1));
                var cards = game.Player(0).Hand.Count;
                game.Attack((bear, At(1)));
                Finish(game);
                Assert.That((Counters(bear), bear.Power, game.Player(0).Hand.Count), Is.EqualTo((2, 9, cards)));
                GoTo(game, TurnStep.PrecombatMain, 0);
                cards = game.Player(0).Hand.Count;
                game.Attack((bear, At(1)));
                Finish(game);
                Assert.That((Counters(bear), bear.Power, game.Player(0).Hand.Count), Is.EqualTo((4, 11, cards + 1)));
            }
            {
                var game = new TestGame().Main();
                var bear = game.Put(0, Bear);
                Play(game, 0, Real("Nerd Rage"), "CCU", On(bear));
                Finish(game);
                FillHand(game, 0, 9);
                game.Attack((bear, At(1)));
                Finish(game);
                Assert.That(bear.Power, Is.EqualTo(2), "Nine cards.");
                GoTo(game, TurnStep.PrecombatMain, 1);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(9), "No maximum hand size.");
                GoTo(game, TurnStep.PrecombatMain, 0);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(10));
                game.Attack((bear, At(1)));
                Finish(game);
                Assert.That((bear.Power, bear.Toughness), Is.EqualTo((12, 12)));
            }
            {
                var game = new TestGame().Main();
                var changeling = game.Put(0, Real("Amoeboid Changeling"));
                var bear = game.Put(0, Bear);
                Spend(game, changeling, "gains all", "", On(bear));
                Assert.That((bear.Effective.HasType("Goblin"), bear.Effective.HasType("Bear")), Is.EqualTo((true, true)));
                changeling.IsTapped = false;
                Spend(game, changeling, "loses all", "", On(bear));
                Assert.That((bear.Effective.HasType("Goblin"), bear.Effective.HasType("Bear"), bear.IsCreature), Is.EqualTo((false, false, true)));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Assert.That((bear.Effective.HasType("Goblin"), bear.Effective.HasType("Bear")), Is.EqualTo((false, true)));
            }
            {
                // Both Backgrounds are about creatures you own that are commanders, whoever controls them.
                var game = new TestGame().Main();
                game.Put(0, Real("Far Traveler"));
                game.Put(0, Real("Flaming Fist"));
                var leader = game.Put(0, Legend("Leader"), isCommander: true);
                var bear = game.Put(0, Bear);
                var visit = game.Put(1, Legend("Rival"), isCommander: true);
                Effects(game).AddCounters(leader.InstanceId, CounterType.PlusOnePlusOne, 1);
                game.Attack((leader, At(1)), (bear, At(1)));
                game.ResolveStack();
                Assert.That((leader.HasKeyword(Keyword.DoubleStrike), bear.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((true, false)));
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game, "Leader");
                Assert.That((leader.Zone, leader.IsTapped, Counters(leader), bear.IsTapped, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, false, 0, true, 32)));
                Assert.That(visit.Effective.Triggers.Count, Is.EqualTo(0));
            }
            {
                // Everybody untaps one nonbasic land and all other permanents.
                var game = new TestGame().Main();
                game.Put(1, Real("Winter Moon"));
                CardInstance Tapped(int player, CardDefinition card) { var o = game.Put(player, card); o.IsTapped = true; return o; }
                var cave = MockDecks.Card("Cave", "", "Land", "{T}: Add {C}.");
                var (one, two, forest, bear) = (Tapped(0, cave), Tapped(0, cave), Tapped(0, Forest), Tapped(0, Bear));
                game.AdvanceTo(TurnStep.EndStep, 3);
                GoTo(game, TurnStep.PrecombatMain, 0);
                Assert.That((new[] { one, two }.Count(c => c.IsTapped), forest.IsTapped, bear.IsTapped), Is.EqualTo((1, false, false)));
            }
            {
                var game = new TestGame().Main(1);
                var (small, large) = (game.Put(1, MockDecks.Card("Wave", "{2}{R}", "Sorcery", "You gain 1 life."), ZoneType.Hand), game.Put(1, MockDecks.Card("Flood", "{3}{R}", "Sorcery", "You gain 1 life."), ZoneType.Hand));
                var sprite = game.Put(0, Two("Hypnotic Sprite"), ZoneType.Hand);
                game.GiveMana(1, "RRRRRRR");
                game.Submit(new CastSpell(1, large.InstanceId));
                HandOver(game, 0);
                game.GiveMana(0, "CCU");
                Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == sprite.InstanceId), Is.False);
                game.ResolveStack();
                game.Submit(new CastSpell(1, small.InstanceId));
                HandOver(game, 0);
                game.GiveMana(0, "CCU");
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == sprite.InstanceId));
                Finish(game);
                Assert.That((game.Player(1).Life, small.Zone, sprite.Zone), Is.EqualTo((41, ZoneType.Graveyard, ZoneType.Exile)));
                GoTo(game, TurnStep.PrecombatMain, 0);
                game.GiveMana(0, "UU");
                game.Submit(new CastSpell(0, sprite.InstanceId));
                game.ResolveStack();
                Assert.That((sprite.Zone, sprite.Power), Is.EqualTo((ZoneType.Battlefield, 2)));
            }
            {
                var game = new TestGame().Main();
                var city = game.Put(0, Real("Diamond City"), ZoneType.Hand);
                game.Submit(new PlayLand(0, city.InstanceId));
                Assert.That(city.GetCounters("shield"), Is.EqualTo(1));
                var cub = Play(game, 0, Named("Cub", 1, 1), "G");
                game.ResolveStack();
                Play(game, 1, WithFlash("Rock"), "G");
                game.ResolveStack();
                HandOver(game, 0);
                Assert.That(CanUse(game, city), Is.False, "One creature.");
                game.Resolve(0, Sorcery("Create a 1/1 white Soldier creature token."), "G");
                Assert.That(CanUse(game, city), Is.True);
                Spend(game, city, "Move", "", On(cub));
                Assert.That((city.GetCounters("shield"), cub.GetCounters("shield")), Is.EqualTo((0, 1)));
                Kill(game, cub);
                Assert.That((cub.Zone, cub.GetCounters("shield")), Is.EqualTo((ZoneType.Battlefield, 0)));
            }
        }

        /// <summary>
        /// "Spells you cast" are all of them, from wherever the player may cast them. It is one alternative cost, so flashback does not go with it (118.9a),
        /// but whatever else has to be paid does (118.8d).
        /// </summary>
        [Test]
        public void AnotherCostIsForSpellsFromEveryZone()
        {
            var ghoul = MockDecks.Creature("Ghoul", "{3}{B}", "Zombie", 2, 2);
            var plan = Sorcery("Exile the top card of your library. You may play that card this turn.");
            static string[] Ways(TestGame game, CardInstance card, string mana)
            {
                if (mana.Length > 0) game.GiveMana(0, mana);
                game.Submit(new CastSpell(0, card.InstanceId));
                return game.Options.Where(o => o != "Cancel").ToArray();
            }
            {
                // Gravecrawler still needs another Zombie, and other Zombie cards cannot be cast from there at all.
                var game = new TestGame().Main();
                game.Put(0, Real("Rooftop Storm"));
                var (crawler, other) = (game.Put(0, Real("Gravecrawler"), ZoneType.Graveyard), game.Put(0, ghoul, ZoneType.Graveyard));
                Assert.That(CanCast(game, crawler), Is.False, "No Zombie.");
                game.Put(0, ghoul);
                Assert.That((CanCast(game, crawler), CanCast(game, other)), Is.EqualTo((true, false)));
                Play(game, 0, crawler, "");
                Finish(game);
                Kill(game, crawler);
                Assert.That(Ways(game, crawler, "B"), Is.EqualTo(new[] { "From the graveyard for {B}", "Without paying its mana cost" }));
                Finish(game, "Without");
                Assert.That((crawler.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 1)));
            }
            {
                // A Dragon that may be played from exile, and one in the command zone, where the tax is still paid.
                var game = new TestGame().Main();
                game.Put(0, Real("Dracogenesis"));
                var (dragon, whelp) = (MockDecks.Creature("Dragon", "{4}{R}{R}", "Dragon", 5, 5), MockDecks.Card("Whelp", "{4}{R}{R}", "Legendary Creature \u2014 Dragon", ""));
                var top = game.PutOnTop(0, dragon);
                game.Resolve(0, plan, "G");
                Assert.That((top.Zone, CanCast(game, top)), Is.EqualTo((ZoneType.Exile, true)));
                Play(game, 0, top, "");
                Finish(game);
                Assert.That(top.Zone, Is.EqualTo(ZoneType.Battlefield));
                var leader = game.Put(0, TestCards.WithStats(whelp, "2", "2"), ZoneType.Command, isCommander: true);
                Play(game, 0, leader, "");
                Finish(game);
                Effects(game).MoveCard(leader.InstanceId, ZoneType.Command);
                Finish(game);
                Assert.That((leader.Zone, CanCast(game, leader)), Is.EqualTo((ZoneType.Command, false)));
                Play(game, 0, leader, "GG");
                Finish(game);
                Assert.That((leader.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));
            }
            {
                // It takes the place of the mana cost and not of the flashback cost.
                var game = new TestGame().Main();
                game.Put(0, Real("Fist of Suns"));
                var looting = game.Put(0, Real("Faithless Looting"), ZoneType.Graveyard);
                game.GiveMana(0, "WUBG");
                Assert.That(CanCast(game, looting), Is.False);
                game.GiveMana(0, "RRR");
                game.Submit(new CastSpell(0, looting.InstanceId));
                Assert.That((game.State.PendingChoice == null, game.State.Stack.Single().CastingOption), Is.EqualTo((true, "Flashback")));
                Finish(game);
                foreach (var zone in new[] { ZoneType.Graveyard, ZoneType.Exile })
                {
                    var squee = game.Put(0, Real("Squee, the Immortal"), zone);
                    Assert.That(Ways(game, squee, "WUBRGRRR").Count(w => w.EndsWith("for {1}{R}{R}")), Is.EqualTo(1));
                    Assert.That(game.Options, Has.Some.EqualTo("Normally for {W}{U}{B}{R}{G}"));
                    Finish(game, "{W}{U}{B}{R}{G}");
                    Assert.That(squee.Zone, Is.EqualTo(ZoneType.Battlefield));
                    Effects(game).MoveCard(squee.InstanceId, ZoneType.Library);
                }
            }
            {
                // "You may cast it for Fist of Suns's alternative cost and still spend any color of mana to cover that cost."
                var game = new TestGame().Main();
                game.Put(0, Real("Fist of Suns"));
                var giant = game.PutOnTop(1, MockDecks.Creature("Giant", "{7}{G}", "Giant", 8, 8));
                game.Resolve(0, Sorcery("Exile the top card of target opponent's library. You may cast that card this turn, and you may spend mana as though it were mana of any color to cast it."), "G", At(1));
                game.GiveMana(0, "WWWW");
                Assert.That(CanCast(game, giant), Is.False);
                game.GiveMana(0, "W");
                Play(game, 0, giant, "");
                Finish(game);
                Assert.That((giant.Zone, giant.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
            }
            {
                // With retrace, the land card is discarded as well.
                var game = new TestGame().Main();
                game.Put(0, Real("Jodah, Archmage Eternal"));
                EmptyHand(game, 0);
                var chaos = game.Put(0, Real("Throes of Chaos"), ZoneType.Graveyard);
                game.GiveMana(0, "WUBRG");
                Assert.That(CanCast(game, chaos), Is.False, "No land card in hand.");
                var forest = game.Put(0, Forest, ZoneType.Hand);
                game.Submit(new CastSpell(0, chaos.InstanceId));
                Assert.That(game.Options, Has.Some.EqualTo("Normally for {W}{U}{B}{R}{G}, discard a land card"));
                Answer(game, "Normally for {W}{U}{B}{R}{G}");
                Assert.That((forest.Zone, game.Player(0).ManaPool.Total, chaos.Zone), Is.EqualTo((ZoneType.Graveyard, 0, ZoneType.Stack)));
            }
            {
                // One spell each turn for each As Foretold, whatever zone it comes from.
                var game = new TestGame().Main();
                var squees = new[] { ZoneType.Graveyard, ZoneType.Exile, ZoneType.Hand }.Select(z => game.Put(0, TestCards.WithStats(MockDecks.Card("Squee " + z, "{1}{R}{R}", "Creature \u2014 Goblin", Real("Squee, the Immortal").OracleText), "2", "1"), z)).ToList();
                for (var i = 0; i < 2; i++) Effects(game).AddCounters(game.Put(0, Real("As Foretold")).InstanceId, "time", 3);
                Play(game, 0, squees[0], "");
                Finish(game);
                Play(game, 0, squees[1], "");
                Finish(game);
                Assert.That((squees[0].Zone, squees[1].Zone, CanCast(game, squees[2])), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, false)));
            }
            {
                // Eight energy, but only for permanents. Darksteel Monolith says "from your hand".
                var game = new TestGame().Main();
                game.Put(0, Real("Nissa, Worldsoul Speaker"));
                game.Put(0, Real("Darksteel Monolith"));
                Effects(game).AddPlayerCounters(0, "energy", 8);
                var (squee, wave, golem) = (game.Put(0, Real("Squee, the Immortal"), ZoneType.Graveyard), game.PutOnTop(0, Sorcery("You gain 1 life.")), Artifact("Golem", 4));
                game.Resolve(0, plan, "G");
                Assert.That((wave.Zone, CanCast(game, wave)), Is.EqualTo((ZoneType.Exile, false)));
                Play(game, 0, squee, "");
                Assert.That(game.Player(0).GetCounters("energy"), Is.EqualTo(0));
                Finish(game);
                var top = game.PutOnTop(0, golem);
                game.Resolve(0, plan, "G");
                Assert.That((top.Zone, CanCast(game, top)), Is.EqualTo((ZoneType.Exile, false)));
                Assert.That(CanCast(game, game.Put(0, golem, ZoneType.Hand)), Is.True);
            }
            {
                // Aluren lets everybody do it, as though the card had flash.
                var game = new TestGame().Main(1);
                game.Put(0, Real("Aluren"));
                var (squee, bear) = (game.Put(0, Real("Squee, the Immortal"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
                HandOver(game, 0);
                Assert.That((CanCast(game, squee), CanCast(game, bear)), Is.EqualTo((true, false)));
                Play(game, 0, squee, "");
                Finish(game);
                Assert.That(squee.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
            {
                // "The next red or green creature spell you cast this turn": one of them, from anywhere.
                var game = new TestGame().Main();
                var (squee, bear) = (game.Put(0, Real("Squee, the Immortal"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Hand));
                Play(game, 0, Real("World War Hulk"), "GGGGRRRR");
                game.ResolveStack();
                Finish(game);
                Assert.That((CanCast(game, squee), CanCast(game, bear)), Is.EqualTo((true, true)));
                Play(game, 0, squee, "");
                Assert.That(CanCast(game, bear), Is.False);
                Finish(game);
                Assert.That((squee.Zone, CanCast(game, bear)), Is.EqualTo((ZoneType.Battlefield, false)));
            }
        }

        private static CardDefinition Blink => MockDecks.Card("Blink", "{W}", "Instant", "Exile target nontoken permanent, then return it to the battlefield under its owner's control.");

        private static void Flicker(TestGame game, CardInstance card)
        {
            HandOver(game, 0);
            game.Resolve(0, Blink, "W", On(card));
            Finish(game);
        }

        /// <summary>A permanent that left and came back is another one: it has done nothing yet this turn, and nothing has happened to it (400.7).</summary>
        [Test]
        public void AfterBlinkingACreatureHasNotAttackedThisTurn()
        {
            {
                // Moraug counts its attacks, and Agent Frank Horrigan is indestructible after one.
                var game = new TestGame().Main();
                game.Put(0, Real("Moraug, Fury of Akoum"));
                var (frank, bear) = (game.Put(0, Real("Agent Frank Horrigan")), game.Put(0, Bear));
                game.Attack((frank, At(1)), (bear, At(1)));
                Finish(game);
                Assert.That((frank.HasKeyword(Keyword.Indestructible), frank.Power, bear.Power), Is.EqualTo((true, 9, 3)));
                Flicker(game, frank);
                Flicker(game, bear);
                Assert.That((frank.HasKeyword(Keyword.Indestructible), frank.Power, bear.Power), Is.EqualTo((false, 8, 2)));
            }
            foreach (var isBlinked in new[] { false, true })
            {
                // Angel of Destiny only ends the game for players whom it has attacked itself.
                var game = new TestGame().Main();
                var angel = game.Put(0, Real("Angel of Destiny"));
                game.Player(0).Life = 60;
                game.Attack((angel, At(1)));
                Finish(game);
                game.AdvanceTo(TurnStep.PostcombatMain);
                if (isBlinked) Flicker(game, angel);
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That(game.Player(1).HasLost, Is.EqualTo(!isBlinked));
            }
            foreach (var isBlinked in new[] { false, true })
            {
                // Berserk destroys the creature that it was about, and Riders of the Mark return if they have attacked.
                var game = new TestGame().Main();
                var (bear, riders) = (game.Put(0, Bear), game.Put(0, Real("Riders of the Mark")));
                game.Resolve(0, Real("Berserk"), "G", On(bear));
                game.Attack((bear, At(1)), (riders, At(2)));
                Finish(game);
                game.AdvanceTo(TurnStep.PostcombatMain);
                if (isBlinked) Flicker(game, bear);
                if (isBlinked) Flicker(game, riders);
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That((bear.Zone, riders.Zone, Tokens(game, 0)), Is.EqualTo(isBlinked ? (ZoneType.Battlefield, ZoneType.Battlefield, 0) : (ZoneType.Graveyard, ZoneType.Hand, 4)));
            }
            foreach (var isBlinked in new[] { false, true })
            {
                // Taigam gives rebound after an attack, and Varragoth can boast.
                var game = new TestGame().Main();
                var (taigam, varragoth) = (game.Put(0, Real("Taigam, Ojutai Master")), game.Put(0, Real("Varragoth, Bloodsky Sire")));
                game.Attack((taigam, At(1)), (varragoth, At(1)));
                Finish(game);
                game.AdvanceTo(TurnStep.PostcombatMain);
                if (isBlinked) Flicker(game, taigam);
                if (isBlinked) Flicker(game, varragoth);
                game.GiveMana(0, "CB");
                Assert.That(CanUse(game, varragoth), Is.EqualTo(!isBlinked));
                var wave = game.Resolve(0, Sorcery("You gain 1 life."), "G");
                Finish(game);
                Assert.That(wave.Zone, Is.EqualTo(isBlinked ? ZoneType.Graveyard : ZoneType.Exile));
            }
            foreach (var isBlinked in new[] { false, true })
            {
                // Port Razer has not attacked this player yet after it came back.
                var game = new TestGame().Main();
                game.Put(0, Enchantment("Creatures you control have haste."));
                var razer = game.Put(0, Real("Port Razer"));
                game.Attack((razer, At(1)));
                game.AdvanceTo(TurnStep.CombatDamage);
                Finish(game);
                if (isBlinked) Flicker(game, razer);
                game.AdvanceTo(TurnStep.DeclareAttackers);
                var again = new DeclareAttackers(0, new[] { new AttackDeclaration(razer.InstanceId, At(1)) });
                if (!isBlinked) game.AssertRejected(again, "can't attack");
                else game.Submit(again);
            }
        }

        [Test]
        public void AfterBlinkingACreatureHasNotHurtAnybodyThisTurn()
        {
            foreach (var isBlinked in new[] { false, true })
            {
                // Steel Hellkite destroys only what belongs to players that it has hit itself.
                var game = new TestGame().Main();
                var hellkite = game.Put(0, Real("Steel Hellkite"));
                var (ring, other) = (game.Put(1, Artifact("Ring", 1)), game.Put(2, Artifact("Ring", 1)));
                game.Attack((hellkite, At(1)));
                game.AdvanceTo(TurnStep.PostcombatMain);
                if (isBlinked) Flicker(game, hellkite);
                game.GiveMana(0, "C");
                game.Submit(new ActivateAbility(0, hellkite.InstanceId, 1, x: 1));
                Finish(game);
                Assert.That((ring.Zone, other.Zone), Is.EqualTo((isBlinked ? ZoneType.Battlefield : ZoneType.Graveyard, ZoneType.Battlefield)));
            }
            foreach (var isBlinked in new[] { false, true })
            {
                // Spear of Heliod: "target creature that dealt damage to you this turn".
                var game = new TestGame().Main(1);
                var (spear, bear, lazy) = (game.Put(0, Real("Spear of Heliod")), game.Put(1, Bear), game.Put(1, Named("Lazy", 1, 1)));
                game.Attack((bear, At(0)));
                game.AdvanceTo(TurnStep.PostcombatMain);
                if (isBlinked) Flicker(game, bear);
                game.GiveMana(0, "CWW");
                HandOver(game, 0);
                Assert.That((CanUse(game, spear), lazy.Zone), Is.EqualTo((!isBlinked, ZoneType.Battlefield)));
            }
            {
                // Wave of Rats comes back once. The new one has not dealt any damage.
                var game = new TestGame().Main();
                var rats = game.Put(0, Real("Wave of Rats"));
                game.Attack((rats, At(1)));
                game.AdvanceTo(TurnStep.PostcombatMain);
                Kill(game, rats);
                Assert.That(rats.Zone, Is.EqualTo(ZoneType.Battlefield));
                Kill(game, rats);
                Assert.That(rats.Zone, Is.EqualTo(ZoneType.Graveyard));
            }
            foreach (var isBlinked in new[] { false, true })
            {
                // Tangled Colony counts the damage dealt to it, and Needle Drop looks for something that was dealt damage.
                var game = new TestGame().Main();
                var colony = game.Put(0, Real("Tangled Colony"));
                game.Resolve(0, Instant("This spell deals 1 damage to target creature."), "G", On(colony));
                if (isBlinked) Flicker(game, colony);
                var drop = game.Put(0, Real("Needle Drop"), ZoneType.Hand);
                game.GiveMana(0, "R");
                Assert.That(CanCast(game, drop), Is.EqualTo(!isBlinked));
                Kill(game, colony);
                Assert.That(Tokens(game, 0), Is.EqualTo(isBlinked ? 0 : 1));
            }
        }

        /// <summary>A card with mayhem that was cast and died in the same turn has not been discarded since.</summary>
        [Test]
        public void MayhemIsForTheCardThatWasDiscarded()
        {
            var game = new TestGame().Main();
            var carnage = game.Put(0, Real("Carnage, Crimson Chaos"), ZoneType.Hand);
            Effects(game).Discard(0, new[] { carnage.InstanceId });
            Finish(game);
            game.GiveMana(0, "BR");
            Assert.That(CanCast(game, carnage), Is.True);
            Play(game, 0, carnage, "");
            Finish(game);
            Assert.That(carnage.Zone, Is.EqualTo(ZoneType.Battlefield));
            Kill(game, carnage);
            game.GiveMana(0, "BR");
            Assert.That((carnage.Zone, CanCast(game, carnage)), Is.EqualTo((ZoneType.Graveyard, false)));
        }

        /// <summary>Creatures that crewed a Vehicle this turn, and Vehicles that were crewed.</summary>
        [Test]
        public void AfterBlinkingACreatureHasNotCrewedAnything()
        {
            foreach (var blinked in new[] { "nothing", "crew", "vehicle" })
            {
                var game = new TestGame().Main();
                game.Put(0, Enchantment("Each noncreature artifact is an artifact creature with power and toughness each equal to its mana value."));
                game.Put(0, Enchantment("Creatures you control get +1/+1 and have haste."));
                var vehicles = new[] { "Golden Argosy", "Subterranean Schooner", "Adrestia", "Luxurious Locomotive" }.Select(name => game.Put(0, Real(name))).ToList();
                var crew = vehicles.Select(v => game.Put(0, Named("Crew of " + v.Name, 1, 1, "Assassin"))).ToList();
                game.PutOnTop(0, Forest);
                for (var i = 0; i < 4; i++)
                {
                    game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == vehicles[i].InstanceId));
                    Answer(game, crew[i].Name);
                    Finish(game);
                }
                Assert.That(vehicles.All(v => v.IsCreature) && crew.All(c => c.IsTapped), Is.True);
                foreach (var card in blinked == "crew" ? crew : blinked == "vehicle" ? vehicles : new List<CardInstance>()) Flicker(game, card);
                var hand = game.Player(0).Hand.Count;
                game.Attack(vehicles.Select(v => (v, At(1))).ToArray());
                Finish(game);
                Assert.That((crew[0].Zone, game.Player(0).Hand.Count - hand, Tokens(game, 0, "Treasure")), Is.EqualTo(blinked == "nothing" ? (ZoneType.Exile, 2, 1) : blinked == "crew" ? (ZoneType.Battlefield, 1, 1) : (ZoneType.Battlefield, 0, 0)), blinked);
            }
        }

        /// <summary>All creatures that crewed a Vehicle this turn count, and not only the last ones.</summary>
        [Test]
        public void EveryCreatureThatCrewedItThisTurnCounts()
        {
            var game = new TestGame().Main();
            var (schooner, locomotive) = (game.Put(0, Real("Subterranean Schooner")), game.Put(0, Real("Luxurious Locomotive")));
            var crew = new[] { "Ann", "Bob", "Cid", "Dan" }.Select(name => game.Put(0, Named(name, 1, 1))).ToList();
            void Crew(CardInstance vehicle, params CardInstance[] with)
            {
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == vehicle.InstanceId));
                foreach (var card in with) Answer(game, card.Name);
                Finish(game);
            }
            Crew(schooner, crew[0]);
            Crew(schooner, crew[1]);
            Crew(locomotive, crew[2]);
            game.PutOnTop(0, Bear);
            game.Attack((schooner, At(1)), (locomotive, At(1)));
            game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("explores"))));
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Ann (P0)", "Bob (P0)" }));
            Finish(game, "Ann", "graveyard");
            Assert.That((Counters(crew[0]), Counters(crew[1]), Tokens(game, 0, "Treasure")), Is.EqualTo((1, 0, 1)));
        }

        /// <summary>"For the first time this turn" is about a permanent, and starts again with the permanent that the card becomes.</summary>
        [Test]
        public void AfterBlinkingItIsTheFirstTimeAgain()
        {
            {
                // Captain America untaps the first time, and Tale of Katara and Toph gives a counter for it.
                var game = new TestGame().Main();
                var (captain, tale, elf) = (game.Put(0, Real("Captain America, Living Legend")), game.Put(0, Real("Tale of Katara and Toph")), game.Put(0, Creature(1, 1, "{T}: You gain 1 life.")));
                game.Put(0, Enchantment("Creatures you control have haste."));
                void TapIt()
                {
                    game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == elf.InstanceId));
                    Finish(game);
                }
                TapIt();
                Assert.That((elf.IsTapped, Counters(elf)), Is.EqualTo((false, 1)));
                TapIt();
                Assert.That((elf.IsTapped, Counters(elf)), Is.EqualTo((true, 1)));
                Flicker(game, elf);
                Assert.That((elf.IsTapped, Counters(elf)), Is.EqualTo((false, 0)));
                TapIt();
                Assert.That((elf.IsTapped, Counters(elf)), Is.EqualTo((false, 1)));
                TapIt();
                Assert.That((elf.IsTapped, Counters(elf)), Is.EqualTo((true, 1)));
            }
            {
                // Kid Loki: a creature that you have put a counter on. The one that comes back has none.
                var game = new TestGame().Main();
                var (loki, bear) = (game.Put(0, Real("Kid Loki")), game.Put(0, Bear));
                game.Resolve(0, Instant("Put a +1/+1 counter on target creature."), "G", On(bear));
                Assert.That((bear.HasKeyword(Keyword.Hexproof), loki.HasKeyword(Keyword.Hexproof)), Is.EqualTo((true, false)));
                Flicker(game, bear);
                Assert.That((bear.HasKeyword(Keyword.Hexproof), Counters(bear)), Is.EqualTo((false, 0)));
            }
            {
                // Deep Gnome Terramancer: a land that was played does not count, but it does when it comes back.
                var game = new TestGame().Main(1);
                var gnome = game.Put(0, Real("Deep Gnome Terramancer"));
                var plains = game.Put(0, MockDecks.BasicLand('W'), ZoneType.Library);
                var forest = game.Put(1, Forest, ZoneType.Hand);
                game.Submit(new PlayLand(1, forest.InstanceId));
                game.Notice();
                Assert.That((forest.Zone, game.State.Stack.Count, game.State.PendingChoice), Is.EqualTo((ZoneType.Battlefield, 0, (PendingChoice)null)));
                HandOver(game, 0);
                game.Resolve(0, Blink, "W", On(forest));
                Finish(game, "Yes", "Plains");
                Assert.That((forest.Zone, plains.Zone, gnome.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield)));
            }
            {
                // Predator Ooze: "dealt damage by this creature this turn". The bear that comes back was not.
                foreach (var isBlinked in new[] { false, true })
                {
                    var game = new TestGame().Main();
                    var (ooze, bear) = (game.Put(0, Real("Predator Ooze")), game.Put(1, Named("Wall", 0, 5)));
                    Effects(game).DealDamage(ooze.InstanceId, On(bear), 1);
                    game.Notice();
                    if (isBlinked) Flicker(game, bear);
                    Kill(game, bear);
                    Assert.That(Counters(ooze), Is.EqualTo(isBlinked ? 0 : 1));
                }
            }
        }

        /// <summary>What has happened is about the cards as they were then, whatever has become of them since.</summary>
        [Test]
        public void WhatHasHappenedIsAboutCardsAsTheyWere()
        {
            {
                // Stomp was an instant spell, even if its card is a creature now. The creature spell itself does not count.
                var game = new TestGame().Main();
                game.Put(0, Real("Thousand-Year Storm"));
                var giant = Second(game, 0, Two("Bonecrusher Giant"), "RR", At(1));
                Finish(game);
                Assert.That((giant.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 38)));
                Play(game, 0, giant, "RRR");
                Finish(game);
                Assert.That((giant.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 38)));
                game.Resolve(0, Instant("You gain 1 life."), "G");
                Finish(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(42));
            }
            foreach (var isStillThere in new[] { false, true })
            {
                // Two lands have entered, also when one of them is gone.
                var game = new TestGame().Main(1);
                game.Put(0, Real("Smuggler's Share"));
                EmptyHand(game, 1);
                var lands = new[] { game.Put(1, Forest, ZoneType.Hand), game.Put(1, Forest, ZoneType.Hand) };
                game.Submit(new PlayLand(1, lands[0].InstanceId));
                game.Resolve(1, Sorcery("You may put a land card from your hand onto the battlefield."), "G");
                Finish(game, "Forest");
                Assert.That(lands.Select(l => l.Zone), Is.All.EqualTo(ZoneType.Battlefield));
                if (!isStillThere) Kill(game, lands[0]);
                var hand = game.Player(0).Hand.Count;
                GoTo(game, TurnStep.EndStep, 1);
                Finish(game);
                Assert.That((Tokens(game, 0, "Treasure"), game.Player(0).Hand.Count - hand), Is.EqualTo((1, 0)));
            }
            foreach (var (card, treasures, devils) in new[] { (Card: Two("Malakir Rebirth"), Treasures: 0, Devils: 0), (Card: Two("Kazandu Mammoth"), Treasures: 1, Devils: 1) })
            {
                // An instant card in the graveyard is no permanent card, even if its other side has been played as a land from there. A creature card is one.
                var game = new TestGame().Main();
                game.Put(0, Enchantment("You may play lands from your graveyard."));
                game.Put(0, Real("Enterprising Scallywag"));
                game.Put(0, Real("Raphael, Fiendish Savior"));
                var both = game.Put(0, card, ZoneType.Hand);
                Effects(game).Discard(0, new[] { both.InstanceId });
                Finish(game);
                game.Submit(new PlayLand(0, both.InstanceId, 1));
                Finish(game);
                Assert.That((both.Zone, both.Effective.HasType("Land")), Is.EqualTo((ZoneType.Battlefield, true)));
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That((Tokens(game, 0, "Treasure"), Tokens(game, 0, "Devil")), Is.EqualTo((treasures, devils)), card.Name);
            }
        }

        /// <summary>Counters that something moves from or onto several permanents all move at once, so Hardened Scales adds one for each creature and not for each part.</summary>
        [Test]
        public void MovedCountersMoveTogether()
        {
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Hardened Scales"));
                var (ancient, ann, bob, foe) = (game.Put(0, Real("Forgotten Ancient")), game.Put(0, Named("Ann", 1, 1)), game.Put(0, Named("Bob", 1, 1)), game.Put(1, Named("Foe", 1, 1)));
                Effects(game).AddCounters(ancient.InstanceId, CounterType.PlusOnePlusOne, 4);
                Assert.That(Counters(ancient), Is.EqualTo(5));
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.ResolveStack();
                Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Forgotten Ancient: onto what do counters move? 5 counters are left."));
                Assert.That(game.Options, Is.EquivalentTo(new[] { "Move +1/+1 counters onto Ann", "Move +1/+1 counters onto Bob", "Move +1/+1 counters onto Foe", "Move no more" }));
                game.Choose(ChoiceType.Card, "onto Ann");
                Assert.That((game.State.PendingChoice.Prompt, string.Join(" ", game.Options)), Is.EqualTo(("Forgotten Ancient: how many +1/+1 counters move onto Ann?", "5 4 3 2 1")));
                game.Choose(ChoiceType.X, "2");
                Assert.That(game.State.PendingChoice.Prompt, Does.Contain("3 counters are left"));
                Assert.That(game.Options, Has.None.Contains("Ann"));
                game.Choose(ChoiceType.Card, "onto Bob");
                Assert.That((Counters(ancient), Counters(ann), Counters(bob)), Is.EqualTo((5, 0, 0)), "Nothing moves before everything is chosen.");
                game.Choose(ChoiceType.X, "1");
                game.Choose(ChoiceType.Card, "Move no more");
                Finish(game);
                Assert.That((Counters(ancient), Counters(ann), Counters(bob), Counters(foe)), Is.EqualTo((2, 3, 2, 0)));
                GoTo(game, TurnStep.PrecombatMain, 0);
            }
            {
                // Four counters come from two creatures, and one is added to them together.
                var game = new TestGame().Main();
                game.Put(0, Real("Hardened Scales"));
                var (ann, bob, cid) = (game.Put(0, Named("Ann", 1, 1)), game.Put(0, Named("Bob", 1, 1)), game.Put(0, Named("Cid", 1, 1)));
                Effects(game).AddCounters(ann.InstanceId, CounterType.PlusOnePlusOne, 1);
                Effects(game).AddCounters(bob.InstanceId, CounterType.PlusOnePlusOne, 2);
                Effects(game).AddCounters(bob.InstanceId, "shield", 1);
                Play(game, 0, Real("Slippery Bogbonder"), "GGGG");
                game.ResolveStack();
                Answer(game, "Cid");
                game.ResolveStack();
                Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Slippery Bogbonder: which counters move onto Cid?"));
                Assert.That(game.Options, Is.EquivalentTo(new[] { "2 +1/+1 counters from Ann", "3 +1/+1 counters from Bob", "1 shield counter from Bob", "Move no more" }));
                Finish(game, "2 +1/+1 counters", "3 +1/+1 counters", "shield");
                Assert.That((Counters(ann), Counters(bob), bob.GetCounters("shield"), Counters(cid), cid.GetCounters("shield"), cid.GetCounters("hexproof")), Is.EqualTo((0, 0, 0, 6, 1, 1)));
            }
            foreach (var number in new[] { "2", "None" })
            {
                var game = new TestGame().Main();
                var (bandar, ann) = (game.Put(0, Real("Scrounging Bandar")), game.Put(1, Named("Ann", 1, 1)));
                Effects(game).AddCounters(bandar.InstanceId, CounterType.PlusOnePlusOne, 3);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Answer(game, "Ann");
                game.ResolveStack();
                Finish(game, number);
                Assert.That((Counters(bandar), Counters(ann)), Is.EqualTo(number == "2" ? (1, 2) : (3, 0)));
            }
            {
                // "One or more counters": the first has to move, and then the player draws.
                var game = new TestGame().Main();
                var (goldberry, ann) = (game.Put(0, Real("Goldberry, River-Daughter")), game.Put(0, Named("Ann", 1, 1)));
                Effects(game).AddCounters(goldberry.InstanceId, CounterType.PlusOnePlusOne, 2);
                Effects(game).AddCounters(goldberry.InstanceId, "shield", 1);
                game.GiveMana(0, "U");
                game.Use(0, goldberry, "Move one or more", On(ann));
                var hand = game.Player(0).Hand.Count;
                game.ResolveStack();
                Assert.That(game.Options, Is.EquivalentTo(new[] { "2 +1/+1 counters", "1 shield counter" }));
                game.Choose(ChoiceType.Mode, "shield");
                Assert.That(game.Options, Is.EquivalentTo(new[] { "2 +1/+1 counters", "Move no more" }));
                Finish(game, "Move no more");
                Assert.That((Counters(goldberry), Counters(ann), ann.GetCounters("shield"), game.Player(0).Hand.Count - hand), Is.EqualTo((2, 0, 1, 1)));
            }
            {
                // What can't have counters is not offered, and there is nothing to choose when nothing else is there.
                var game = new TestGame().Main();
                var (ancient, kite) = (game.Put(0, Real("Forgotten Ancient")), game.Put(0, Creature(1, 1, "This creature can't have counters put on it.")));
                Effects(game).AddCounters(ancient.InstanceId, CounterType.PlusOnePlusOne, 2);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.ResolveStack();
                Assert.That((game.State.PendingChoice == null, Counters(ancient), Counters(kite)), Is.EqualTo((true, 2, 0)));
            }
        }

        /// <summary>Several cards that go into a hand together, and spells that are cast one after the other.</summary>
        [Test]
        public void MilledCardsAreTakenTogetherAndExiledCardsAreCastOneByOne()
        {
            {
                // Smuggler's Surprise: up to two creature or land cards of the four, at the same time.
                var game = new TestGame().Main();
                var cards = new[] { Bear, Forest, Sorcery("You gain 1 life."), Artifact("Ring") }.Select(card => game.PutOnTop(0, card)).ToList();
                PlayModes(game, 0, Real("Smuggler's Surprise"), "GCC", new[] { 0 });
                game.ResolveStack();
                Assert.That(game.Options.Count(o => o.StartsWith("Take ", System.StringComparison.Ordinal)), Is.EqualTo(3));
                game.Choose(0);
                Assert.That(cards.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Graveyard), "Both go at the same time.");
                game.Choose(0);
                Finish(game);
                Assert.That(cards.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Hand, ZoneType.Graveyard, ZoneType.Graveyard }));
            }
            foreach (var most in new[] { 2, 1 })
            {
                // Plargg and Nassari: two of the other three spells at most, or fewer.
                var game = new TestGame().Main(3);
                game.Put(0, Real("Plargg and Nassari"));
                var cards = Enumerable.Range(0, 4).Select(i => game.PutOnTop(i, Sorcery($"You gain {i + 1} life."))).ToList();
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.ResolveStack();
                game.Choose(ChoiceType.Player, "P2", 0);
                Assert.That((game.State.DecisionPlayerId, game.Options.Count), Is.EqualTo((2, 4)));
                game.Choose(1);
                var asked = 0;
                for (; game.State.PendingChoice != null; asked++)
                {
                    Assert.That(game.Options.Count, Is.EqualTo(4 - asked), "The other three that are left, or nothing.");
                    game.Choose(asked < most ? 0 : game.Options.Count - 1);
                }
                Assert.That((asked, game.State.Stack.Count), Is.EqualTo((2, most)));
                Finish(game);
                Assert.That((cards[1].Zone, cards.Count(c => c.Zone == ZoneType.Exile)), Is.EqualTo((ZoneType.Exile, 4 - most)));
            }
        }

        private static CardInstance Battle(TestGame game, int player, int protector)
        {
            var battle = PlayFace(game, player, game.Put(player, Two("Invasion of Zendikar"), ZoneType.Hand), 0, "GCCC");
            Finish(game, "P" + protector);
            Assert.That((battle.Zone, battle.ProtectorId), Is.EqualTo((ZoneType.Battlefield, (int?)protector)));
            return battle;
        }

        /// <summary>"The player or planeswalker it's attacking" is nobody when it attacks a battle. "If you're the defending player" is also about a battle that you protect.</summary>
        [Test]
        public void AttackingABattleHurtsNeitherAPlayerNorAPlaneswalker()
        {
            foreach (var target in new[] { "player", "planeswalker", "battle" })
            {
                var game = new TestGame().Main();
                var battle = Battle(game, 0, 1);
                var walker = game.Put(1, Walker("Jace"));
                game.Put(0, Real("Hellrider"));
                game.Put(0, Real("Raid Bombardment"));
                var bear = game.Put(0, Bear);
                Equip(game, 0, Real("Mage Slayer"), bear);
                Effects(game).AddCounters(walker.InstanceId, "loyalty", 10 - walker.Loyalty);
                game.Attack((bear, target == "player" ? At(1) : On(target == "battle" ? battle : walker)));
                Finish(game);
                Assert.That((game.Player(1).Life, walker.Loyalty, battle.Defense), Is.EqualTo(target == "player" ? (36, 10, 3) : target == "planeswalker" ? (40, 6, 3) : (40, 10, 3)), target);
            }
            foreach (var target in new[] { "player", "battle" })
            {
                // Myr Battlesphere gets the power anyway.
                var game = new TestGame().Main();
                var battle = Battle(game, 0, 1);
                var sphere = game.Put(0, Real("Myr Battlesphere"));
                var myr = Enumerable.Range(0, 3).Select(_ => game.Put(0, Named("Small Myr", 1, 1, "Myr"))).ToList();
                game.Attack((sphere, target == "player" ? At(1) : On(battle)));
                game.ResolveStack();
                for (var i = 0; i < 3; i++)
                {
                    Assert.That((string.Join(", ", game.Options.Distinct()), myr.Any(m => m.IsTapped)), Is.EqualTo(("Tap Small Myr, Tap nothing more", false)), "They are tapped together.");
                    game.Choose(i < 2 ? 0 : game.Options.Count - 1);
                }
                Assert.That((sphere.Power, myr.Count(m => m.IsTapped), game.Player(1).Life, battle.Defense), Is.EqualTo((6, 2, target == "player" ? 38 : 40, 3)));
            }
            foreach (var (attacked, ogres) in new[] { ("you", 1), ("another", 0), ("your battle", 1), ("a battle of another", 0) })
            {
                var game = new TestGame().Main(1);
                game.Put(0, Real("Kazuul, Tyrant of the Cliffs"));
                var battle = Battle(game, 1, attacked == "your battle" ? 0 : 2);
                var bear = game.Put(1, Bear);
                game.Attack((bear, attacked == "you" ? At(0) : attacked == "another" ? At(2) : On(battle)));
                Finish(game);
                Assert.That(Tokens(game, 0), Is.EqualTo(ogres), attacked);
            }
        }

        /// <summary>"For each permanent put into a graveyard this way": tokens go there too, even if they are gone at once. What goes somewhere else does not count.</summary>
        [Test]
        public void TerastodonCountsWhatReallyWentIntoAGraveyard()
        {
            foreach (var isReplaced in new[] { false, true })
            {
                var game = new TestGame().Main();
                if (isReplaced) game.Put(3, Real("Rest in Peace"));
                var (statue, ring, forest) = (Effects(game).CreateTokens(1, Artifact("Statue"), 1, false).First(), game.Put(2, Artifact("Ring")), game.Put(0, Forest));
                Play(game, 0, Real("Terastodon"), "GGGGGGGG");
                game.ResolveStack();
                Answer(game, "Statue", "Ring", "Forest");
                Finish(game);
                Assert.That((ring.Zone, forest.Zone, game.Player(1).Battlefield.Any(c => c.InstanceId == statue)), Is.EqualTo((isReplaced ? ZoneType.Exile : ZoneType.Graveyard, isReplaced ? ZoneType.Exile : ZoneType.Graveyard, false)));
                Assert.That(string.Join(" ", Enumerable.Range(0, 4).Select(i => Tokens(game, i, "Elephant"))), Is.EqualTo(isReplaced ? "0 0 0 0" : "1 1 1 0"));
            }
        }

        /// <summary>An exchange happens as a whole or not at all (119.7, 119.8). Doubled life changes what is gained, but not what the creature gets.</summary>
        [Test]
        public void ExchangesOfLifeRespectWhatPlayersCannotDo()
        {
            foreach (var (what, life, end, toughness) in new[]
            {
                ("", 40, 13, 40), ("", 4, 13, 4), ("Players can't gain life.", 40, 13, 40), ("Players can't gain life.", 4, 4, 13), ("Players can't lose life.", 40, 40, 13),
                ("Players can't lose life.", 4, 13, 4), ("Your life total can't change.", 40, 40, 13), ("If you would gain life, you gain twice that much life instead.", 4, 22, 4),
                ("If a player would gain life, that player gains no life instead.", 4, 4, 4)
            })
            {
                foreach (var isPerdition in new[] { true, false })
                {
                    var game = new TestGame().Main();
                    var player = isPerdition ? 1 : 0;
                    if (what != "") game.Put(player, Enchantment(what));
                    game.Player(player).Life = life;
                    var tree = game.Put(0, Real(isPerdition ? "Tree of Perdition" : "Tree of Redemption"));
                    if (isPerdition) game.Use(0, tree, "Exchange", At(1));
                    else game.Use(0, tree, "Exchange");
                    Finish(game);
                    Assert.That((game.Player(player).Life, tree.Toughness, tree.Power), Is.EqualTo((end, toughness, 0)), $"{tree.Name}: {what} {life}");
                }
            }
            {
                // The same with power.
                var game = new TestGame().Main();
                var evra = game.Put(0, Creature(4, 4, "{4}: Exchange your life total with this creature's power."));
                game.Player(0).Life = 9;
                Spend(game, evra, "Exchange", "CCCC");
                Assert.That((game.Player(0).Life, evra.Power, evra.Toughness), Is.EqualTo((4, 9, 4)));
                game.Put(0, Enchantment("Players can't gain life."));
                Spend(game, evra, "Exchange", "CCCC");
                Assert.That((game.Player(0).Life, evra.Power), Is.EqualTo((4, 9)));
            }
        }

        /// <summary>"Each player puts" counters: each of them does it, for whoever changes that.</summary>
        [Test]
        public void EachPlayerPutsTheirOwnCounters()
        {
            {
                // Vorinclex doubles those of its controller and halves the others'.
                var game = new TestGame().Main();
                game.Put(1, Real("Vorinclex, Monstrous Raider"));
                var ant = game.Put(0, Real("Agitator Ant"));
                var bears = Enumerable.Range(0, 4).Select(i => game.Put(i, Named("Bear " + i, 2, 2))).ToList();
                var kite = game.Put(2, Creature(1, 1, "This creature can't have counters put on it."));
                Effects(game).MoveCard(bears[3].InstanceId, ZoneType.Hand);
                game.AdvanceTo(TurnStep.EndStep, 0);
                game.ResolveStack();
                for (var i = 0; i < 9 && game.State.PendingChoice != null; i++)
                {
                    Assert.That(game.Options, Has.None.Contains(kite.Name), "It could not have any.");
                    Assert.That(bears.Sum(Counters), Is.EqualTo(0), "All of them are put at the same time.");
                    game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Bear"))));
                }
                Assert.That((Counters(bears[0]), Counters(bears[1]), Counters(bears[2])), Is.EqualTo((1, 4, 1)));
                bool IsGoaded(CardInstance card) => card.HasKeyword(Keyword.GoadedBy + "0");
                Assert.That((bears.Take(3).All(IsGoaded), IsGoaded(kite), IsGoaded(ant)), Is.EqualTo((true, false, false)));
            }
            {
                // Half of one vow counter is none, and then nothing keeps the creature from attacking.
                var game = new TestGame().Main();
                var praetor = game.Put(1, Real("Vorinclex, Monstrous Raider"));
                var (mine, hers, more) = (game.Put(0, Bear), game.Put(2, Bear), game.Put(2, Named("Wolf", 2, 2)));
                Play(game, 0, Real("Promise of Loyalty"), "WWWWW");
                game.ResolveStack();
                Finish(game, "Grizzly Bears");
                Assert.That((praetor.GetCounters("vow"), mine.GetCounters("vow"), hers.GetCounters("vow"), hers.Zone, more.Zone), Is.EqualTo((2, 0, 0, ZoneType.Battlefield, ZoneType.Graveyard)));
                game.AdvanceTo(TurnStep.DeclareAttackers, 1);
                game.AssertRejected(new DeclareAttackers(1, new[] { new AttackDeclaration(praetor.InstanceId, At(0)) }), "");
                game.Attack((praetor, At(2)));
            }
        }

        /// <summary>No limit that the rules do not have: life, mana and creatures may be many.</summary>
        [Test]
        public void ThereIsNoLimitForWhatIsPaid()
        {
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Well of Lost Dreams"));
                for (var i = 0; i < 40; i++) game.Put(0, Forest, ZoneType.Library);
                game.Resolve(0, Instant("You gain 35 life."), "G");
                game.GiveMana(0, new string('G', 33));
                var hand = game.Player(0).Hand.Count;
                game.Notice();
                game.ResolveStack();
                Finish(game, "33");
                Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).ManaPool.Total), Is.EqualTo((33, 0)));
            }
            {
                var game = new TestGame().Main();
                for (var i = 0; i < 4; i++) for (var j = 0; j < 50; j++) game.Put(i, Forest, ZoneType.Library);
                game.Cast(0, Real("Minds Aglow"), "U");
                game.GiveMana(0, new string('G', 34));
                var hands = Enumerable.Range(0, 4).Select(i => game.Player(i).Hand.Count).ToList();
                game.PassAround();
                Finish(game, "34");
                Assert.That(Enumerable.Range(0, 4).Select(i => game.Player(i).Hand.Count - hands[i]), Is.All.EqualTo(34));
            }
            {
                // A spell that costs {2} less for each of any number of creatures.
                var game = new TestGame().Main();
                var rats = Enumerable.Range(0, 14).Select(_ => game.Put(0, Named("Rat", 1, 1))).ToList();
                var torgaar = game.Put(0, TestCards.WithStats(MockDecks.Card("Torgaar", "{20}{B}{B}", "Creature", "As an additional cost to cast this spell, you may sacrifice any number of creatures. This spell costs {2} less to cast for each creature sacrificed this way."), "7", "7"), ZoneType.Hand);
                game.GiveMana(0, "BB");
                game.Submit(new CastSpell(0, torgaar.InstanceId));
                Answer(game, "Sacrifice 14", "Sacrifice Rat");
                Assert.That((torgaar.Zone, rats.Count(r => r.Zone == ZoneType.Graveyard)), Is.EqualTo((ZoneType.Stack, 14)));
            }
        }

        /// <summary>Kindred is a card type like the others (308), so two kindred cards share one.</summary>
        [Test]
        public void KindredIsACardTypeThatCardsShare()
        {
            {
                var game = new TestGame(3).Main();
                game.Put(0, Real("Braids, Arisen Nightmare"));
                var blossom = game.Put(0, Real("Bitterblossom"));
                var (kin, ring, charm) = (game.Put(1, MockDecks.Card("Kin", "{1}", "Kindred Artifact \u2014 Elf", "")), game.Put(1, Artifact("Ring")), game.Put(2, MockDecks.Card("Charm", "{G}", "Enchantment", "")));
                var hand = game.Player(0).Hand.Count;
                game.AdvanceTo(TurnStep.EndStep, 0);
                game.ResolveStack();
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Bitterblossom"))));
                Assert.That((game.State.DecisionPlayerId, game.Options.Any(o => o.Contains("Kin")), game.Options.Any(o => o.Contains("Ring"))), Is.EqualTo((1, true, false)));
                Finish(game, "Kin", "Charm");
                Assert.That((blossom.Zone, kin.Zone, ring.Zone, charm.Zone, game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard, 0)));
            }
            {
                var game = new TestGame().Main();
                var kin = game.Put(1, MockDecks.Card("Kin", "{1}", "Kindred Artifact \u2014 Elf", ""));
                var blossom = game.PutOnTop(1, Real("Bitterblossom"));
                var bear = game.PutOnTop(1, Bear);
                game.Resolve(0, Real("Wild Magic Surge"), "RR", On(kin));
                Finish(game);
                Assert.That((kin.Zone, blossom.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Library)));
            }
        }

        /// <summary>Players who can't search their library are not asked whether they do it, and give nothing to the player who offers.</summary>
        [Test]
        public void TemptWithDiscoveryDoesNotAskWhoCannotSearch()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Your opponents can't search libraries."));
            for (var i = 0; i < 4; i++) for (var j = 0; j < 3; j++) game.PutOnTop(i, MockDecks.BasicLand('W'));
            game.Cast(0, Real("Tempt with Discovery"), "CCCG");
            game.PassAround();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++)
            {
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0));
                game.Choose(0);
            }
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Battlefield.Count(c => c.Effective.HasType("Land")))), Is.EqualTo("1,0,0,0"));

            // Those who play the leader themselves cannot do it either, but somebody who can still does.
            game = new TestGame().Main();
            game.Put(2, Enchantment("Your opponents can't search libraries."));
            for (var i = 0; i < 4; i++) for (var j = 0; j < 3; j++) game.PutOnTop(i, MockDecks.BasicLand('W'));
            game.Cast(0, Real("Tempt with Discovery"), "CCCG");
            game.PassAround();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++)
            {
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(2));
                game.Choose(0);
            }
            Assert.That(string.Join(",", game.State.Players.Select(p => p.Battlefield.Count(c => c.Effective.HasType("Land")))), Is.EqualTo("0,0,1,0"));
        }

        /// <summary>What is done for each flip, result or vote happens at once (608.2f).</summary>
        [Test]
        public void ForEachFlipResultOrVoteEverythingHappensAtOnce()
        {
            CardDefinition counting = Enchantment("Whenever one or more tokens you control enter, you gain 1 life.");
            {
                // Clown Car: 1, 3 and 5 are odd, 2 and 4 even. One counter is added, and not two.
                var game = new TestGame().Main();
                game.Put(0, counting);
                game.Put(0, Enchantment("If one or more +1/+1 counters would be put on an artifact or creature you control, that many plus one +1/+1 counters are put on it instead."));
                var car = game.Put(0, Real("Clown Car"), ZoneType.Hand);
                game.LoadDice(6, 1, 2, 3, 4, 5);
                Play(game, 0, car, "CCCCC", null, 5);
                Finish(game);
                Assert.That((Tokens(game, 0, "Clown Robot"), Counters(car), game.Player(0).Life), Is.EqualTo((3, 3, 41)));
            }
            {
                // Attempted Murder: two counters for each even result, and a Bird for each odd one.
                var game = new TestGame().Main();
                game.Put(0, counting);
                var wall = game.Put(1, Named("Wall", 0, 9));
                var murder = game.Put(0, Real("Attempted Murder"), ZoneType.Hand);
                game.LoadDice(6, 2, 2, 5, 1);
                Play(game, 0, murder, "BBCCCC", null, 4);
                Finish(game, "Wall");
                Assert.That((wall.GetCounters("-1/-1"), Tokens(game, 0, "Storm Crow"), game.Player(0).Life), Is.EqualTo((4, 2, 41)));
            }
            {
                // Circuits Act counts different results.
                var game = new TestGame().Main();
                game.Put(0, counting);
                game.LoadDice(6, 6, 6, 1);
                game.Resolve(0, Real("Circuits Act"), "RCC");
                Finish(game);
                Assert.That((Tokens(game, 0, "Clown Robot"), game.Player(0).Life), Is.EqualTo((2, 41)));
            }
            {
                // Tivit: Treasures for each bribery vote come at once, but each investigation is one of its own.
                var game = new TestGame().Main();
                game.Put(0, counting);
                game.Cast(0, Real("Tivit, Seller of Secrets"), "WUBCCC");
                game.PassAround();
                game.PassAround();
                game.Say("Evidence", "Evidence", "Bribery", "Bribery", "Bribery");
                Finish(game);
                Assert.That((Tokens(game, 0, "Clue"), Tokens(game, 0, "Treasure"), game.Player(0).Life), Is.EqualTo((2, 3, 43)));
            }
            foreach (var aids in new[] { 0, 3 })
            {
                // Elrond of the White Council: a counter for each aid vote, together.
                var game = new TestGame().Main();
                game.Put(0, Real("Hardened Scales"));
                var bear = game.Put(0, Bear);
                Play(game, 0, Real("Elrond of the White Council"), "GUCCC");
                game.ResolveStack();
                game.ResolveStack();
                for (var i = 0; i < 4; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o == (i < aids ? "Aid" : "Fellowship"))));
                Finish(game);
                Assert.That(Counters(bear), Is.EqualTo(aids == 0 ? 0 : 4));
            }
            {
                // Yusri deals the damage for all lost flips at once.
                var game = new TestGame(2).Main();
                var yusri = game.Put(0, Real("Yusri, Fortune's Flame"));
                for (var most = 0; most < 2; )
                {
                    game.Attack((yusri, At(1)));
                    Finish(game, "5");
                    var hits = game.State.History.Where(e => e.Type == TriggerType.PlayerIsDealtDamage && e.PlayerId == 0).ToList();
                    Assert.That(hits.Count, Is.LessThan(2));
                    most = hits.Count == 0 ? 0 : hits[0].Amount / 2;
                    game.AdvanceTo(TurnStep.PrecombatMain, 1);
                    game.AdvanceTo(TurnStep.PrecombatMain, 0);
                }
            }
        }

        /// <summary>What a permanent was as it entered this turn, such as "3/2, 1 +1/+1". Abilities that look at it as it enters see the same (603.6a).</summary>
        private static string Entered(TestGame game, CardInstance card)
        {
            var was = game.State.History.Last(e => e.Type == TriggerType.EntersBattlefield && e.Snapshot.CardId == card.InstanceId).Snapshot;
            return $"{was.Power}/{was.Toughness}" + string.Concat(was.Counters.Where(c => c.Value > 0).OrderBy(c => c.Key).Select(c => $", {c.Value} {c.Key}"));
        }

        /// <summary>What an effect returns "with a counter on it" has the counter from the start (122.6a).</summary>
        [Test]
        public void ReturnedCreaturesHaveTheirCounterAsTheyEnter()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mentor of the Meek"));
            game.Put(0, Real("Elemental Bond"));
            var (finks, geist) = (game.Put(0, Creature(3, 2, "Persist")), game.Put(0, Creature(2, 1, "Undying")));
            var hand = game.Player(0).Hand.Count;
            // With persist, a 3/2 comes back as a 2/1, so Mentor of the Meek asks for {1}, and Elemental Bond does nothing.
            game.GiveMana(0, "C");
            Kill(game, finks);
            Finish(game, "Pay");
            Assert.That((Entered(game, finks), game.Player(0).Hand.Count), Is.EqualTo(("2/1, 1 -1/-1", hand + 1)));
            // With undying, a 2/1 comes back as a 3/2: the other way around.
            game.GiveMana(0, "C");
            Kill(game, geist);
            Finish(game, "Pay");
            Assert.That((Entered(game, geist), game.Player(0).Hand.Count, game.Player(0).ManaPool.Total), Is.EqualTo(("3/2, 1 +1/+1", hand + 2, 1)));
        }

        /// <summary>All counters that something enters with are put on it at once, so "that many plus one" counts once for them, and whoever controls it puts them.</summary>
        [Test]
        public void AllCountersThatSomethingEntersWithAreOneEvent()
        {
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Hardened Scales"));
                var ascendancy = game.Put(0, Real("Simic Ascendancy"));
                var hydra = game.Put(0, Creature(0, 0, "This creature enters with two +1/+1 counters on it.\nUndying"));
                Kill(game, hydra);
                Finish(game);
                // Two of its own, one of undying, and one more. Simic Ascendancy sees all of them together.
                Assert.That((Counters(hydra), ascendancy.GetCounters("growth")), Is.EqualTo((4, 4)));
            }
            foreach (var (raider, duty) in new[] { (0, 0), (1, 2), (2, 0) })
            {
                // The opponent who gets the creature back puts the duty counter on it. Vorinclex halves what the opponents of its player do.
                var game = new TestGame().Main();
                game.Put(raider, Real("Vorinclex, Monstrous Raider"));
                var bear = game.Put(1, Bear, ZoneType.Graveyard);
                game.Resolve(0, Real("Immortal Obligation"), "WC", On(bear));
                Finish(game);
                Assert.That((raider, bear.ControllerId, bear.GetCounters("duty")), Is.EqualTo((raider, 1, duty)));
            }
        }

        [Test]
        public void CreaturesFromGhostVacuumEnterAsSmallSpirits()
        {
            var game = new TestGame().Main();
            var vacuum = game.Put(0, Real("Ghost Vacuum"));
            game.Put(0, Real("Elemental Bond"));
            var (giant, plain) = (game.Put(1, Named("Giant", 5, 5, "Giant"), ZoneType.Graveyard), game.Put(2, Forest, ZoneType.Graveyard));
            var hand = game.Player(0).Hand.Count;
            foreach (var card in new[] { giant, plain })
            {
                game.Use(0, vacuum, "", On(card));
                Finish(game);
                vacuum.IsTapped = false;
            }
            game.GiveMana(0, "CCCCCC");
            game.Use(0, vacuum, "Sacrifice");
            Finish(game);
            Assert.That((Entered(game, giant), giant.ControllerId, giant.Effective.HasType("Spirit"), giant.Effective.HasType("Giant"), giant.HasKeyword(Keyword.Flying)), Is.EqualTo(("1/1, 1 flying", 0, true, true, true)));
            Assert.That((plain.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, hand)));
        }

        [Test]
        public void AberrantReturnWeakensWhatItReturns()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Elemental Bond"));
            var (small, middle, tiny) = (game.Put(0, Named("Small", 3, 3), ZoneType.Graveyard), game.Put(1, Named("Middle", 4, 4), ZoneType.Graveyard), game.Put(2, Named("Tiny", 1, 1), ZoneType.Graveyard));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Aberrant Return"), "BBCCCC", On(small), On(middle), On(tiny));
            Finish(game);
            Assert.That((Entered(game, small), Entered(game, middle), Entered(game, tiny)), Is.EqualTo(("2/2, 1 -1/-1", "3/3, 1 -1/-1", "0/0, 1 -1/-1")));
            Assert.That((tiny.Zone, small.ControllerId, middle.ControllerId, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 0, 0, hand + 1)));
        }

        /// <summary>"If it enters as a creature, it enters with an additional +1/+1 counter on it."</summary>
        [Test]
        public void WhatComesBackAsACreatureHasOneCounterMore()
        {
            {
                var game = new TestGame().Main();
                var (bear, rock) = (game.Put(0, Bear), game.Put(0, Artifact("Rock")));
                foreach (var card in new[] { bear, rock })
                {
                    game.Resolve(0, Real("Teferi's Time Twist"), "UC", On(card));
                    Finish(game);
                    Assert.That(card.Zone, Is.EqualTo(ZoneType.Exile));
                }
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That((Entered(game, bear), rock.Zone, Counters(rock)), Is.EqualTo(("3/3, 1 +1/+1", ZoneType.Battlefield, 0)));
            }
            {
                var game = new TestGame().Main();
                var (bear, walker, jace) = (game.Put(0, Bear), game.Put(0, Walker("Teferi")), game.Put(0, Walker("Jace")));
                game.Resolve(0, Real("Semester's End"), "WCCC", On(bear), On(walker));
                Finish(game);
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That((Entered(game, bear), Entered(game, walker), jace.GetCounters("loyalty")), Is.EqualTo(("3/3, 1 +1/+1", "0/0, 4 loyalty", 3)));
            }
            {
                // An artifact that comes back has none, and a creature has one, also if it is an artifact.
                var game = new TestGame().Main();
                var (rock, golem) = (game.Put(0, Artifact("Rock"), ZoneType.Graveyard), game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature \u2014 Golem", ""), ZoneType.Graveyard));
                foreach (var card in new[] { rock, golem })
                {
                    game.Resolve(0, Real("Recommission"), "WC", On(card));
                    Finish(game);
                }
                Assert.That((rock.Zone, Counters(rock)), Is.EqualTo((ZoneType.Battlefield, 0)));
                Assert.That(Entered(game, golem), Does.EndWith("1 +1/+1"));
            }
        }

        [Test]
        public void WhatIsFoundEntersWithItsCounters()
        {
            foreach (var isCheap in new[] { false, true })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Elemental Bond"));
                var creature = game.PutOnTop(0, isCheap ? MockDecks.Creature("Cub", "{G}", "Bear", 1, 1) : MockDecks.Creature("Cub", "{4}{G}", "Bear", 1, 1));
                var hand = game.Player(0).Hand.Count;
                PlayFace(game, 0, game.Put(0, Two("Turntimber Symbiosis"), ZoneType.Hand), 0, "GGGCCCC");
                Finish(game, "Cub");
                Assert.That((Entered(game, creature), game.Player(0).Hand.Count - hand), Is.EqualTo(isCheap ? ("4/4, 3 +1/+1", 1) : ("1/1", 0)));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Elemental Bond"));
                var (bear, giant) = (game.Put(0, Bear), game.PutOnTop(0, MockDecks.Creature("Giant", "{2}{G}", "Giant", 2, 2)));
                var hand = game.Player(0).Hand.Count;
                Play(game, 0, Real("Neoform"), "GU");
                Finish(game, "Giant");
                Assert.That((bear.Zone, Entered(game, giant), game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, "3/3, 1 +1/+1", 1)));
            }
        }

        [Test]
        public void TokensEnterWithAsManyCountersAsTheySay()
        {
            {
                // The other creatures: Printlifter Ooze and two more.
                var game = new TestGame().Main();
                game.Put(0, Real("Elemental Bond"));
                game.Put(0, Bear);
                game.Put(0, Bear);
                var ooze = game.Put(0, Real("Printlifter Ooze"), ZoneType.Hand);
                game.GiveMana(0, "CCC");
                game.Submit(new CastSpell(0, ooze.InstanceId, faceIndex: ooze.PlayableFaces.Last()));
                Finish(game);
                var hand = game.Player(0).Hand.Count;
                game.GiveMana(0, "GCCC");
                game.Use(0, ooze, "disguise cost");
                Finish(game);
                var token = game.Player(0).Battlefield.Single(c => c.IsToken);
                Assert.That((Entered(game, token), token.HasKeyword(Keyword.Trample), game.Player(0).Hand.Count - hand), Is.EqualTo(("3/3, 3 +1/+1", true, 1)));
            }
            foreach (var (x, tokens, was) in new[] { (5, 1, "2/2, 2 +1/+1"), (3, 1, "1/1, 1 +1/+1"), (1, 0, "") })
            {
                var game = new TestGame().Main();
                var jelly = game.Put(0, Real("Ochre Jelly"), ZoneType.Hand);
                Play(game, 0, jelly, new string('G', x + 1), x: x);
                Finish(game);
                Assert.That(Counters(jelly), Is.EqualTo(x));
                Kill(game, jelly);
                Finish(game);
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That((x, Tokens(game, 0)), Is.EqualTo((x, tokens)));
                if (tokens > 0) Assert.That(Entered(game, game.Player(0).Battlefield.Single(c => c.IsToken)), Is.EqualTo(was));
            }
        }

        [Test]
        public void CardsOfOneKindReturnWithTheirCounters()
        {
            {
                // Eight lives, and then one fewer each time.
                var game = new TestGame().Main();
                var familiar = game.Put(0, Real("Nine-Lives Familiar"), ZoneType.Hand);
                Play(game, 0, familiar, "BBC");
                Finish(game);
                Assert.That(familiar.GetCounters("revival"), Is.EqualTo(8));
                Kill(game, familiar);
                Finish(game);
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That(Entered(game, familiar), Is.EqualTo("1/1, 7 revival"));
            }
            foreach (var returns in new[] { true, false })
            {
                var game = new TestGame().Main();
                var (gilraen, bear) = (game.Put(0, Real("Gilraen, Dúnedain Protector")), game.Put(0, Bear));
                game.GiveMana(0, "CC");
                game.Use(0, gilraen, "", On(bear));
                Finish(game, returns ? "Return it now" : "Return it later");
                Assert.That(bear.Zone, Is.EqualTo(returns ? ZoneType.Battlefield : ZoneType.Exile));
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That((returns, Entered(game, bear), bear.HasKeyword(Keyword.Vigilance), bear.HasKeyword(Keyword.Lifelink)), Is.EqualTo((returns, returns ? "2/2" : "2/2, 1 lifelink, 1 vigilance", !returns, !returns)));
            }
        }

        [Test]
        public void KastralPutsABirdIntoPlayWithOneQuestion()
        {
            foreach (var takes in new[] { true, false })
            {
                var game = new TestGame().Main();
                EmptyHand(game, 0);
                var kastral = game.Put(0, Real("Kastral, the Windcrested"));
                var (hawk, crow) = (game.Put(0, Named("Hawk", 1, 1, "Bird"), ZoneType.Hand), game.Put(0, Named("Crow", 1, 1, "Bird"), ZoneType.Graveyard));
                game.Attack((kastral, At(1)));
                game.AdvanceTo(TurnStep.CombatDamage);
                game.Notice();
                Answer(game, "You may put");
                game.ResolveStack();
                Assert.That(game.Options.Count, Is.EqualTo(3));
                game.Choose(ChoiceType.Card, takes ? "Crow" : "None", 0);
                game.ResolveStack();
                Assert.That((takes, game.State.PendingChoice == null, hawk.Zone, crow.Zone), Is.EqualTo((takes, true, ZoneType.Hand, takes ? ZoneType.Battlefield : ZoneType.Graveyard)));
                if (takes) Assert.That(Entered(game, crow), Is.EqualTo("1/1, 1 finality"));
            }
        }

        [Test]
        public void LateAbilitiesReturnCreaturesWithCounters()
        {
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Elemental Bond"));
                var talent = game.Put(0, Real("Scavenger's Talent"));
                game.GiveMana(0, "BCBCC");
                game.Use(0, talent, "Level 2");
                Finish(game);
                game.Use(0, talent, "Level 3");
                Finish(game);
                var food = new[] { game.Put(0, Artifact("Rock")), game.Put(0, Artifact("Stone")), game.Put(0, Artifact("Pebble")) };
                var giant = game.Put(0, Named("Giant", 5, 5), ZoneType.Graveyard);
                var hand = game.Player(0).Hand.Count;
                game.AdvanceTo(TurnStep.EndStep);
                Finish(game, "Rock", "Stone", "Pebble", "Giant", "Sacrifice", "Player");
                Assert.That((food.All(c => c.Zone == ZoneType.Graveyard), Entered(game, giant), game.Player(0).Hand.Count - hand), Is.EqualTo((true, "5/5, 1 finality", 1)));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Elemental Bond"));
                var giant = game.Put(0, Named("Giant", 1, 1), ZoneType.Graveyard);
                var (hand, life) = (game.Player(0).Hand.Count, game.Player(0).Life);
                game.LoadDice(10, 7, 4);
                game.Resolve(0, Real("Grave Endeavor"), "BBCCCCC");
                Finish(game, "7");
                Assert.That((Entered(game, giant), game.Player(0).Hand.Count - hand, game.Player(0).Life - life, game.Player(1).Life, game.Player(3).Life), Is.EqualTo(("8/8, 7 +1/+1", 1, 4, 36, 36)));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Elemental Bond"));
                var sothera = game.Put(0, Real("Sothera, the Supervoid"));
                var (cub, mine) = (game.Put(0, Bear), game.Put(1, Named("Ogre", 1, 1)));
                Kill(game, cub);
                Finish(game);
                Assert.That(mine.Zone, Is.EqualTo(ZoneType.Exile));
                var hand = game.Player(0).Hand.Count;
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That((sothera.Zone, mine.ControllerId, Entered(game, mine), game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, 0, "3/3, 2 +1/+1", 1)));
            }
        }

        [Test]
        public void CosimaReturnsAsLargeAsItsVoyageWasLong()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("You may play two additional lands on each of your turns."));
            var cosima = game.Put(0, Two("Cosima, God of the Voyage"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Yes");
            Assert.That(cosima.Zone, Is.EqualTo(ZoneType.Exile));
            game.Main(0);
            var hand = 0;
            for (var i = 0; i < 3; i++)
            {
                game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
                if (i < 2) Assert.That(cosima.GetCounters("voyage"), Is.EqualTo(i));
                hand = game.Player(0).Hand.Count;
                Finish(game, i < 2 ? "Yes" : "No");
            }
            Assert.That((cosima.Zone, Entered(game, cosima), game.Player(0).Hand.Count - hand), Is.EqualTo((ZoneType.Battlefield, "4/6, 2 +1/+1", 2)));
            // It is a new object now, and lands mean nothing to it any more.
            Assert.That((cosima.GetCounters("voyage"), cosima.Given == null), Is.EqualTo((0, true)));
        }

        [Test]
        public void AttackersThatComeBackHaveTheirCounters()
        {
            {
                var game = new TestGame().Main();
                game.Put(0, Creature(2, 2, "Whenever another creature you control with power 2 or greater enters, you gain 1 life."));
                var chick = game.Put(0, Real("Phoenix Chick"), ZoneType.Graveyard);
                var bears = new[] { game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear) };
                foreach (var _ in new[] { 1, 2 }) game.Put(0, MockDecks.BasicLand('R'));
                game.Attack(bears.Select(b => (b, At(1))).ToArray());
                Finish(game, "Pay", "Player 2");
                Assert.That((Entered(game, chick), IsAttacking(game, chick), chick.IsTapped, game.Player(0).Life), Is.EqualTo(("2/2, 1 +1/+1", true, true, 41)));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Creature(2, 2, "Whenever another Vampire you control with power 3 or greater enters, you gain 1 life."));
                var (drana, bear) = (game.Put(0, Real("Drana, the Last Bloodchief")), game.Put(0, Bear, ZoneType.Graveyard));
                game.Attack((drana, At(1)));
                Finish(game);
                Assert.That((Entered(game, bear), bear.Effective.HasType("Vampire"), bear.Effective.HasType("Bear"), game.Player(0).Life), Is.EqualTo(("3/3, 1 +1/+1", true, true, 41)));
            }
            {
                // It counts as a blue creature with no more than what it is: a finality counter, menace, deathtouch and haste.
                var game = new TestGame().Main();
                var (gearhulk, ogre) = (game.Put(0, Real("Coalstoke Gearhulk"), ZoneType.Hand), game.Put(2, Named("Ogre", 3, 3), ZoneType.Graveyard));
                Play(game, 0, gearhulk, "BBRRC");
                Finish(game, "Ogre");
                Assert.That((ogre.ControllerId, Entered(game, ogre), ogre.HasKeyword(Keyword.Menace), ogre.HasKeyword(Keyword.Haste)), Is.EqualTo((0, "3/3, 1 finality", true, true)));
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That(ogre.Zone, Is.EqualTo(ZoneType.Exile));
            }
        }

        [Test]
        public void SpellsAndTheirPermanentsHaveTheirCounters()
        {
            {
                var game = new TestGame().Main();
                var origins = game.Put(0, Two("Esper Origins"), ZoneType.Graveyard);
                PlayFace(game, 0, origins, 0, "GCCC", "Flashback");
                Finish(game);
                Assert.That((origins.Zone, origins.Name, Entered(game, origins)), Is.EqualTo((ZoneType.Battlefield, "Summon: Esper Maduin", "4/4, 1 finality")));
            }
            {
                var game = new TestGame().Main();
                var ogre = game.Put(1, Named("Ogre", 3, 3), ZoneType.Graveyard);
                game.Resolve(0, Real("From the Catacombs"), "BBCCC", On(ogre));
                Finish(game);
                Assert.That((ogre.ControllerId, Entered(game, ogre)), Is.EqualTo((0, "3/3, 1 corpse")));
                Kill(game, ogre);
                Finish(game);
                Assert.That(ogre.Zone, Is.EqualTo(ZoneType.Exile));
            }
            {
                var game = new TestGame().Main();
                var (bones, ogre) = (game.Put(0, Real("Emperor of Bones")), game.Put(1, Named("Ogre", 3, 3), ZoneType.Graveyard));
                game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
                Finish(game, "Ogre");
                if (ogre.Zone == ZoneType.Graveyard)
                {
                    game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
                    Finish(game, "Ogre");
                }
                Assert.That(ogre.Zone, Is.EqualTo(ZoneType.Exile));
                game.GiveMana(0, "BC");
                game.Use(0, bones, "Adapt");
                Finish(game);
                Assert.That((ogre.ControllerId, Entered(game, ogre), ogre.HasKeyword(Keyword.Haste), Counters(bones)), Is.EqualTo((0, "3/3, 1 finality", true, 2)));
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That(ogre.Zone, Is.EqualTo(ZoneType.Exile));
            }
        }

        [Test]
        public void NissaPutsACreatureIntoPlayWithTwoCounters()
        {
            foreach (var zone in new[] { ZoneType.Hand, ZoneType.Graveyard })
            {
                var game = new TestGame().Main();
                EmptyHand(game, 0);
                game.Put(0, Real("Elemental Bond"));
                var nissa = game.Put(0, Real("Nissa of Shadowed Boughs"));
                Effects(game).AddCounters(nissa.InstanceId, "loyalty", 6);
                foreach (var _ in new[] { 1, 2 }) game.Put(0, Forest);
                var (cub, giant) = (game.Put(0, MockDecks.Creature("Cub", "{1}{G}", "Bear", 1, 1), zone), game.Put(0, MockDecks.Creature("Giant", "{2}{G}", "Giant", 3, 3), zone));
                game.Use(0, nissa, "-5");
                Finish(game, "Put", "Cub");
                Assert.That((zone, Entered(game, cub), giant.Zone), Is.EqualTo((zone, "3/3, 2 +1/+1", zone)));
            }
        }

        [Test]
        public void HexParasiteChoosesHowManyOfEachKindAndRemovesThemTogether()
        {
            foreach (var (first, second, expected) in new[] { ("1", "2", "2 +1/+1, 0 charge, 4/1"), ("3", "1", "0 +1/+1, 1 charge, 5/1"), ("None", "None", "3 +1/+1, 2 charge, 1/1") })
            {
                var game = new TestGame().Main();
                var (parasite, golem) = (game.Put(0, Real("Hex Parasite")), game.Put(1, ArtifactCreature("Stone", 1, 1)));
                Effects(game).AddCounters(golem.InstanceId, CounterType.PlusOnePlusOne, 3);
                Effects(game).AddCounters(golem.InstanceId, "charge", 2);
                game.GiveMana(0, "BCCCC");
                game.Submit(new ActivateAbility(0, parasite.InstanceId, 0, targets: new[] { On(golem) }, x: 4));
                game.Say("Pay all of it with mana");
                game.ResolveStack();
                Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Hex Parasite: how many +1/+1 counters do you remove from Stone? You can remove 4 in all."));
                Assert.That(string.Join(" ", game.Options), Is.EqualTo("3 2 1 None"));
                game.Choose(ChoiceType.X, first, 0);
                Assert.That(Counters(golem), Is.EqualTo(3), "nothing is removed before everything is chosen");
                Assert.That(string.Join(" ", game.Options), Is.EqualTo(first == "3" ? "1 None" : "2 1 None"));
                game.Choose(ChoiceType.X, second, 0);
                game.ResolveStack();
                Assert.That($"{Counters(golem)} +1/+1, {golem.GetCounters("charge")} charge, {parasite.Power}/{parasite.Toughness}", Is.EqualTo(expected));
            }
            {
                // One question for one kind of counters, and one for one counter.
                var game = new TestGame().Main();
                var (hydra, golem) = (game.Put(1, Named("Hydra", 1, 1)), game.Put(1, ArtifactCreature("Stone", 1, 1)));
                Effects(game).AddCounters(hydra.InstanceId, CounterType.PlusOnePlusOne, 4);
                PlayModes(game, 0, Real("Heartless Act"), "BC", new[] { 1 }, On(hydra));
                game.ResolveStack();
                Assert.That(string.Join(" ", game.Options), Is.EqualTo("3 2 1 None"));
                Finish(game);
                Assert.That(Counters(hydra), Is.EqualTo(1));
                Effects(game).AddCounters(golem.InstanceId, "charge", 1);
                Effects(game).AddCounters(golem.InstanceId, "stun", 1);
                var thrull = game.Put(0, Real("Thrull Parasite"));
                game.Use(0, thrull, "Remove", On(golem));
                game.ResolveStack();
                Assert.That(string.Join(" ", game.Options), Is.EqualTo("Remove a charge counter Remove a stun counter"));
                Finish(game, "stun");
                Assert.That((golem.GetCounters("charge"), golem.GetCounters("stun")), Is.EqualTo((1, 0)));
            }
        }

        [Test]
        public void OonaCreatesAllFaeriesAtOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever one or more creature tokens you control enter, you gain 1 life."));
            var oona = game.Put(0, Real("Oona, Queen of the Fae"));
            foreach (var color in new[] { "B", "R", "UB", "G" }) game.PutOnTop(1, Colored(color));
            game.GiveMana(0, "UCCC");
            game.Submit(new ActivateAbility(0, oona.InstanceId, 0, targets: new[] { At(1) }, x: 3));
            Finish(game, "Black");
            // Green, blue and black, and red are exiled. One of them is black.
            Assert.That((game.Player(1).Exile.Count, Tokens(game, 0, "Faerie Rogue"), game.Player(0).Life), Is.EqualTo((3, 1, 41)));
            foreach (var _ in new[] { 1, 2, 3 }) game.PutOnTop(1, Colored("U"));
            game.GiveMana(0, "UCCC");
            game.Submit(new ActivateAbility(0, oona.InstanceId, 0, targets: new[] { At(1) }, x: 3));
            Finish(game, "Blue");
            Assert.That((game.Player(1).Exile.Count, Tokens(game, 0, "Faerie Rogue"), game.Player(0).Life), Is.EqualTo((6, 4, 42)));
        }

        [Test]
        public void InventoryManagementMovesEverythingAfterAllChoices()
        {
            var game = new TestGame().Main();
            var (cub, ogre) = (game.Put(0, Named("Cub", 1, 1)), game.Put(0, Named("Ogre", 3, 3)));
            var sword = Equip(game, 0, MockDecks.Card("Sword", "{1}", "Artifact \u2014 Equipment", "Equipped creature gets +1/+0.\nEquip {1}"), cub);
            var axe = Equip(game, 0, MockDecks.Card("Axe", "{1}", "Artifact \u2014 Equipment", "Equipped creature gets +1/+0.\nEquip {1}"), ogre);
            game.Resolve(0, Real("Inventory Management"), "RW");
            Assert.That(string.Join(" ", game.Options), Is.EqualTo("Attach it to Ogre Leave it"));
            game.Choose(0);
            Assert.That(sword.AttachedToId, Is.EqualTo((int?)cub.InstanceId));
            Finish(game, "Attach it to Cub");
            Assert.That((sword.AttachedToId.Value, axe.AttachedToId.Value), Is.EqualTo((ogre.InstanceId, cub.InstanceId)));
        }

        /// <summary>"First the opponent whose turn it is chooses which to pay for ... Then all spells and abilities that weren't paid for are countered at the same time."</summary>
        [Test]
        public void WhirlwindDenialAsksInTurnOrderAndCountersEverythingAtOnce()
        {
            var game = new TestGame().Main(2);
            var charm = Instant("You gain 3 life.");
            var (first, second) = (MockDecks.Card("First", "{G}", "Instant", "You gain 3 life."), MockDecks.Card("Second", "{G}", "Instant", "You gain 5 life."));
            game.Cast(2, first, "G");
            game.GiveMana(2, "CCCC");
            HandOver(game, 3);
            game.Cast(3, second, "G");
            HandOver(game, 0);
            var denial = game.Put(0, Real("Whirlwind Denial"), ZoneType.Hand);
            game.GiveMana(0, "UCC");
            for (var i = 0; i < 4; i++) game.Put(3, MockDecks.BasicLand('W'));
            game.Submit(new CastSpell(0, denial.InstanceId));
            HandOver(game, 2);
            game.GiveMana(2, "CCCC");
            for (var i = 0; i < 9 && game.State.PendingChoice == null; i++) game.Pass();
            // Player 2 is the active player and decides first, although the spell of player 3 is above that one.
            Assert.That((game.State.DecisionPlayerId, game.State.PendingChoice.Prompt.Contains("for First? Otherwise it is countered.")), Is.EqualTo((2, true)));
            game.Say("Don't");
            Assert.That((game.State.DecisionPlayerId, game.State.PendingChoice.Prompt.Contains("for Second?"), game.State.Stack.Count(i => i.Name == "First")), Is.EqualTo((3, true, 1)));
            game.Choose(0);
            Finish(game);
            Assert.That((game.Player(2).Life, game.Player(3).Life), Is.EqualTo((40, 45)));
        }

        [Test]
        public void DisorientingChoiceGoesInTurnOrder()
        {
            var game = new TestGame().Main(1);
            var (mine, stone, ring) = (game.Put(3, Artifact("Mine")), game.Put(0, Artifact("Stone")), game.Put(2, Artifact("Ring")));
            foreach (var _ in new[] { 1, 2, 3 }) game.PutOnTop(1, Forest);
            var choice = game.Put(1, Real("Disorienting Choice"), ZoneType.Hand);
            game.GiveMana(1, "GCCC");
            game.Submit(new CastSpell(1, choice.InstanceId, targets: new[] { On(ring), On(mine), On(stone) }));
            game.ResolveStack();
            var asked = new List<int>();
            for (var i = 0; i < 3; i++)
            {
                asked.Add(game.State.DecisionPlayerId);
                Assert.That(ring.Zone, Is.EqualTo(ZoneType.Battlefield), "all of them are exiled at the same time");
                game.Choose(i == 0 ? 0 : 1);
            }
            Assert.That(string.Join(" ", asked), Is.EqualTo("2 3 0"));
            Assert.That((ring.Zone, mine.Zone, stone.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, ZoneType.Battlefield)));
            Finish(game, "Forest");
            Assert.That(game.Player(1).Battlefield.Count(c => c.Name == "Forest" && c.IsTapped), Is.EqualTo(2));
        }

        [Test]
        public void UnfinishedBusinessPutsEquipmentIntoPlayAlsoWithoutTheCreature()
        {
            var ward = Aura("Enchant creature\nEnchanted creature gets +1/+1.");
            var sword = MockDecks.Card("Sword", "{1}", "Artifact \u2014 Equipment", "Equipped creature gets +1/+0.\nEquip {1}");
            foreach (var isGone in new[] { false, true })
            {
                var game = new TestGame().Main();
                game.Put(0, Enchantment("Whenever one or more artifacts and/or enchantments you control enter, you gain 1 life."));
                game.Put(0, Named("Other", 4, 4));
                var (bear, aura, equipment) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, ward, ZoneType.Graveyard), game.Put(0, sword, ZoneType.Graveyard));
                game.Cast(0, Real("Unfinished Business"), "WWCCC", On(bear), On(aura), On(equipment));
                if (isGone) Effects(game).MoveCards(new[] { bear.InstanceId }, ZoneType.Exile);
                Finish(game);
                // The Aura stays where it is, and the Equipment is attached to nothing.
                Assert.That((aura.Zone, equipment.Zone), Is.EqualTo((isGone ? ZoneType.Graveyard : ZoneType.Battlefield, ZoneType.Battlefield)));
                Assert.That((equipment.AttachedToId ?? 0, aura.AttachedToId ?? 0), Is.EqualTo(isGone ? (0, 0) : (bear.InstanceId, bear.InstanceId)));
                Assert.That(game.Player(0).Life, Is.EqualTo(41), "both enter at the same time");
            }
        }

        [Test]
        public void RetetherReturnsAllAurasAtOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever one or more enchantments you control enter, you gain 1 life."));
            var bear = game.Put(0, Bear);
            var strength = game.Put(0, MockDecks.Card("Strength", "{W}", "Enchantment \u2014 Aura", "Enchant creature\nEnchanted creature gets +1/+1."), ZoneType.Graveyard);
            var ward = game.Put(0, MockDecks.Card("Ward", "{W}", "Enchantment \u2014 Aura", "Enchant creature\nEnchanted creature gets +1/+2."), ZoneType.Graveyard);
            game.Resolve(0, Real("Retether"), "WCCC");
            Finish(game);
            Assert.That((bear.Power, bear.Toughness, strength.Zone, ward.Zone, game.Player(0).Life), Is.EqualTo((4, 5, ZoneType.Battlefield, ZoneType.Battlefield, 41)));
        }
        [Test]
        public void TokensThatAttackEveryOpponentAreCreatedTogether()
        {
            foreach (var isDoubled in new[] { false, true })
            {
                var game = new TestGame().Main();
                game.Put(0, Enchantment("Whenever one or more creature tokens you control enter, you gain 1 life."));
                if (isDoubled) game.Put(0, Real("Doubling Season"));
                var cub = game.Put(0, Named("Cub", 1, 1));
                var siege = game.Cast(0, Real("Mardu Siegebreaker"), "CRWB");
                Finish(game, "Cub");
                Assert.That(cub.Zone, Is.EqualTo(ZoneType.Exile));
                game.Attack((siege, At(2)));
                game.ResolveStack();
                var attacks = game.State.Combat.Attackers.Where(a => game.State.GetCard(a.CardId).IsToken).Select(a => a.Target.PlayerId.Value).OrderBy(n => n);
                Assert.That((string.Join(" ", attacks), game.Player(0).Life), Is.EqualTo((isDoubled ? "1 1 2 2 3 3" : "1 2 3", 41)));
                Assert.That(Tokens(game, 0, "Cub"), Is.EqualTo(isDoubled ? 6 : 3));
                game.AdvanceTo(TurnStep.EndStep, 0);
                Finish(game);
                Assert.That(Tokens(game, 0, "Cub"), Is.EqualTo(0));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Enchantment("Whenever one or more creature tokens you control enter, you gain 1 life."));
                var shredder = game.Put(0, Real("Shredder, Shadow Master"));
                game.Attack((shredder, At(2)));
                game.ResolveStack();
                var attacks = game.State.Combat.Attackers.Where(a => game.State.GetCard(a.CardId).IsToken).Select(a => a.Target.PlayerId.Value).OrderBy(n => n);
                Assert.That((string.Join(" ", attacks), game.Player(0).Life), Is.EqualTo(("1 3", 41)));
            }
        }

        /// <summary>"If you would flip a coin, instead flip two coins and ignore one."</summary>
        [Test]
        public void KrarksThumbLetsYouChooseWhichCoinCounts()
        {
            foreach (var wins in new[] { true, false })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Krark's Thumb"));
                game.Put(0, Real("Krark, the Thumbless"));
                var charm = game.Cast(0, Instant("You gain 3 life."), "G");
                game.LoadDice(2, 1, 2);
                game.PassAround();
                Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo($"Krark, the Thumbless: Krark's Thumb gives you one coin that wins and one that loses for {charm.Name}. Which one counts?"));
                Assert.That(string.Join(", ", game.Options), Is.EqualTo("The one that wins, The one that loses"));
                game.Choose(wins ? 0 : 1);
                Assert.That((charm.Zone, game.State.Stack.Count), Is.EqualTo(wins ? (ZoneType.Stack, 2) : (ZoneType.Hand, 0)));
            }
            {
                // Nobody is asked when both coins are the same.
                var game = new TestGame().Main();
                game.Put(0, Real("Krark's Thumb"));
                game.Put(0, Real("Krark, the Thumbless"));
                var charm = game.Cast(0, Instant("You gain 3 life."), "G");
                game.LoadDice(2, 2, 2);
                game.PassAround();
                Assert.That((charm.Zone, game.State.PendingChoice == null), Is.EqualTo((ZoneType.Hand, true)));
            }
        }

        /// <summary>"If an effect tells you to flip two coins ... you flip two coins, flip two coins, and then ignore one flip from each pair of flips."</summary>
        [Test]
        public void KrarksThumbCountsForEachOfSeveralCoins()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Krark's Thumb"));
            var goblin = game.Put(0, Real("Goblin Traprunner"));
            game.Attack((goblin, At(1)));
            // Two wins, one of each, and one of each.
            game.LoadDice(2, 1, 1, 1, 2, 2, 1);
            game.PassAround();
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Goblin Traprunner: Krark's Thumb lets you choose. How many of the 3 flips do you win?"));
            Assert.That(string.Join(", ", game.Options), Is.EqualTo("Win 3, Win 2, Win 1"));
            game.Choose(1);
            Assert.That(Tokens(game, 0, "Goblin"), Is.EqualTo(2));
        }

        /// <summary>"No one wins or loses these flips." (705.2)</summary>
        [Test]
        public void NobodyWinsAFlipForHeadsOrTails()
        {
            const string luck = "Whenever you win a coin flip, you gain 1 life.\nWhenever you lose a coin flip, you gain 100 life.";
            {
                var game = new TestGame().Main();
                game.Put(0, Enchantment(luck));
                var (cub, ogre, devil) = (game.Put(0, Named("Cub", 1, 1)), game.Put(1, Named("Ogre", 3, 3)), game.Put(1, Named("Devil", 1, 1, "Devil")));
                game.Cast(0, Real("Rakdos, the Showstopper"), "BRCCCC");
                game.PassAround();
                game.LoadDice(2, 1, 2);
                game.ResolveStack();
                Assert.That((cub.Zone, ogre.Zone, devil.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield, 40)));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Enchantment(luck));
                game.Put(1, Real("Okaun, Eye of Chaos"));
                game.LoadDice(2, 2, 1, 1, 1);
                game.Cast(0, Real("Mana Clash"), "R", At(1));
                Finish(game);
                Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((39, 40)));
            }
            {
                var game = new TestGame().Main();
                game.Put(0, Enchantment(luck));
                var ral = game.Put(0, Real("Ral Zarek, Guest Lecturer"));
                Effects(game).AddCounters(ral.InstanceId, CounterType.Loyalty, 7);
                game.LoadDice(2, 1, 2, 2, 1, 2);
                game.Use(0, ral, "Flip five coins", At(1));
                Finish(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(40));
                var turns = new List<int>();
                for (var i = 0; i < 8; i++)
                {
                    for (var turn = game.State.TurnNumber; game.State.TurnNumber == turn;)
                    {
                        if (game.State.PendingChoice != null) game.Choose(0);
                        else game.Pass();
                    }
                    turns.Add(game.State.ActivePlayerId);
                }
                Assert.That(string.Join(" ", turns), Is.EqualTo("2 3 0 2 3 0 1 2"), "two heads, so two turns are skipped");
            }
        }

        [Test]
        public void KrarksThumbChoosesForEachCreatureThatRakdosFlipsFor()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Krark's Thumb"));
            var (cub, ogre) = (game.Put(0, Named("Cub", 1, 1)), game.Put(1, Named("Ogre", 3, 3)));
            game.Cast(0, Real("Rakdos, the Showstopper"), "BRCCCC");
            game.PassAround();
            game.LoadDice(2, 1, 2, 2, 1);
            game.PassAround();
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Rakdos, the Showstopper: Krark's Thumb gives you one coin with heads and one with tails for Cub. Which one counts?"));
            game.Say("Heads");
            Assert.That(ogre.Zone, Is.EqualTo(ZoneType.Battlefield), "All of them are destroyed at the same time.");
            game.Say("Tails");
            Assert.That((cub.Zone, ogre.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        /// <summary>"Edgar's last ability will apply to each of those five flips."</summary>
        [Test]
        public void EdgarWinsAllCoinsThatAreFlippedTogether()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Edgar, King of Figaro"));
            var goblin = game.Put(0, Real("Goblin Traprunner"));
            game.Attack((goblin, At(1)));
            game.LoadDice(2, 2, 2, 2);
            game.PassAround();
            Assert.That(Tokens(game, 0, "Goblin"), Is.EqualTo(3));
            // The coins of a second effect are ordinary ones.
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.LoadDice(2, 2);
            game.Resolve(0, Sorcery("Flip a coin. If you win the flip, you gain 1 life.", "{0}"), "");
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void MutalithVortexBeastFlipsForEveryOpponentAtOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you win a coin flip, you gain 1 life."));
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Mutalith Vortex Beast"), "RUCCCCC");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.LoadDice(2, 2, 1, 2);
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(3).Life, game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((37, 40, 37, 1, 41)));
        }

        /// <summary>119.7: a player who can't gain life can't get to a higher life total in an exchange, so nothing is exchanged.</summary>
        [Test]
        public void ProfaneTransfusionExchangesBothOrNothing()
        {
            foreach (var canGain in new[] { true, false })
            {
                var game = new TestGame().Main();
                if (!canGain) game.Put(2, Enchantment("Your opponents can't gain life."));
                Effects(game).ChangeLife(1, -30);
                Effects(game).ChangeLife(2, -5);
                game.Cast(0, Real("Profane Transfusion"), "BBBCCCCCC", At(1), At(2));
                Finish(game);
                var horror = game.State.Battlefield.Single(o => o.IsToken);
                Assert.That((game.Player(1).Life, game.Player(2).Life, horror.Power), Is.EqualTo(canGain ? (35, 10, 25) : (10, 35, 25)));
            }
        }
        /// <summary>"If an Aura token ... can't be attached to the appropriate creature, that token isn't created. If an Equipment token ... that token enters the battlefield unattached."</summary>
        [Test]
        public void ArnaCreatesAllCopiesAttachedAndTogether()
        {
            foreach (var isDoubled in new[] { false, true })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("Arna Kennerüd, Skycaptain"));
                game.Put(0, Enchantment("Whenever one or more tokens you control enter, you gain 1 life."));
                if (isDoubled) game.Put(0, Real("Doubling Season"));
                var (cub, ogre) = (game.Put(0, Named("Cub", 1, 1)), game.Put(0, Named("Ogre", 3, 3)));
                Equip(game, 0, MockDecks.Card("Sword", "{1}", "Artifact \u2014 Equipment", "Equipped creature gets +1/+0.\nEquip {1}"), cub);
                var (glory, curse) = (game.Put(0, MockDecks.Card("Glory", "{W}", "Enchantment \u2014 Aura", "Enchant creature\nEnchanted creature gets +0/+1.")),
                    game.Put(1, MockDecks.Card("Curse", "{B}", "Enchantment \u2014 Aura", "Enchant creature an opponent controls\nEnchanted creature gets -0/-1.")));
                foreach (var aura in new[] { glory, curse }) Effects(game).Attach(aura.InstanceId, cub.InstanceId);
                game.Attack((cub, At(1)));
                game.ResolveStack();
                Assert.That(game.State.PendingChoice, Is.Null, "Nobody chooses what the Aura enchants.");
                var made = game.State.Battlefield.Where(o => o.IsToken).ToList();
                Assert.That(string.Join(" ", made.Select(o => o.Name).OrderBy(n => n)), Is.EqualTo(isDoubled ? "Glory Glory Sword Sword" : "Glory Sword"));
                Assert.That(made.All(o => o.AttachedToId == cub.InstanceId), Is.True);
                Assert.That((game.Player(0).Life, cub.Power, ogre.Power), Is.EqualTo((41, isDoubled ? 4 : 3, 3)));
            }
        }

        [Test]
        public void CardsThatEnterFaceDownAsCybermenEnterTogether()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever one or more creatures you control enter, you gain 1 life."));
            var ship = game.Put(0, Real("Cybership"));
            foreach (var card in new[] { Forest, Bear }) game.PutOnTop(1, card);
            var crew = game.Put(0, Named("Giant", 5, 5));
            game.Use(0, ship, "Crew");
            Finish(game);
            game.Attack((ship, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Finish(game);
            var men = game.Player(0).Battlefield.Where(o => o.IsFaceDown).ToList();
            Assert.That((men.Count, men.All(o => o.Effective.HasType("Cyberman") && o.Power == 2 && !o.IsManifested), game.Player(0).Life), Is.EqualTo((2, true, 41)));
            Assert.That(crew.IsTapped, Is.True);
        }

        /// <summary>A token is a creature that its owner owns, so it can be the other creature.</summary>
        [Test]
        public void ThisIsHowItEndsTakesATokenAsTheOtherCreature()
        {
            var game = new TestGame().Main();
            var ogre = game.Put(1, Named("Ogre", 3, 3));
            HandOver(game, 1);
            game.Resolve(1, Instant("Create a 1/1 green Squirrel creature token."), "G");
            HandOver(game, 0);
            game.Cast(0, Real("This Is How It Ends"), "BCCC", On(ogre));
            Finish(game, "shuffle");
            Assert.That((ogre.Zone, Tokens(game, 1, "Squirrel"), game.Player(1).Life), Is.EqualTo((ZoneType.Library, 0, 40)));
        }

        /// <summary>119.8: a player whose life total can't change can't pay life.</summary>
        [Test]
        public void PlagueOfVerminAsksOnlyThoseWhoCanPayLife()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Enchantment("Your life total can't change."));
            game.Cast(0, Real("Plague of Vermin"), "BCCCCCC");
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("3");
            game.Say("0");
            Assert.That((Tokens(game, 0, "Rat"), Tokens(game, 1, "Rat"), game.Player(1).Life), Is.EqualTo((0, 3, 37)));
        }

        /// <summary>400.7: a card that has left the graveyard and come back is a new object.</summary>
        [Test]
        public void KozileksReturnIsOnlyExiledIfItStayedInTheGraveyard()
        {
            foreach (var hasMoved in new[] { false, true })
            {
                var game = new TestGame().Main();
                var (back, cub) = (game.Put(0, Real("Kozilek's Return"), ZoneType.Graveyard), game.Put(1, Named("Cub", 1, 1)));
                game.Cast(0, MockDecks.Card("Titan", "{8}", "Creature \u2014 Eldrazi", "", 8, 8), "CCCCCCCC");
                if (hasMoved)
                {
                    Effects(game).MoveCard(back.InstanceId, ZoneType.Hand);
                    Effects(game).MoveCard(back.InstanceId, ZoneType.Graveyard);
                }
                Finish(game, "Exile it");
                Assert.That((back.Zone, cub.Zone), Is.EqualTo(hasMoved ? (ZoneType.Graveyard, ZoneType.Battlefield) : (ZoneType.Exile, ZoneType.Graveyard)));
            }
        }
        /// <summary>"If the enchanted creature was enchanted by any Auras with bestow ..., those cards will return to the battlefield unattached as creatures." The Auras come back together, under their owners' control.</summary>
        [Test]
        public void FlickerformReturnsAurasTogetherAndBestowCardsAsCreatures()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever one or more enchantments you control enter, you gain 1 life."));
            var bear = game.Put(0, Bear);
            var form = game.Put(0, Real("Flickerform"));
            var own = game.Put(0, MockDecks.Card("Glory", "{W}", "Enchantment \u2014 Aura", "Enchant creature you control\nEnchanted creature gets +1/+1."));
            var theirs = game.Put(1, MockDecks.Card("Curse", "{B}", "Enchantment \u2014 Aura", "Enchant creature you don't control\nEnchanted creature gets +2/+0."));
            foreach (var aura in new[] { form, own, theirs }) Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            var satyr = game.Put(0, MockDecks.Card("Satyr", "{G}", "Enchantment Creature \u2014 Satyr", "Bestow {1}{G}\nEnchanted creature gets +3/+3.", 3, 3), ZoneType.Hand);
            PlayFace(game, 0, satyr, satyr.PlayableFaces.Last(), "CG", null, null, On(bear));
            Finish(game);
            Assert.That((satyr.AttachedToId.Value == bear.InstanceId, game.Player(0).Life), Is.EqualTo((true, 41)));
            game.GiveMana(0, "CCWW");
            game.Use(0, form, "Exile");
            Finish(game);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((satyr.Zone, satyr.IsCreature, satyr.AttachedToId == null), Is.EqualTo((ZoneType.Battlefield, true, true)));
            Assert.That(new[] { form, own, theirs }.All(o => o.Zone == ZoneType.Battlefield && o.AttachedToId == bear.InstanceId), Is.True);
            Assert.That((theirs.ControllerId, bear.Power, game.Player(0).Life), Is.EqualTo((1, 5, 42)));
        }

        /// <summary>400.7: what was a creature only on the battlefield is no creature card in the graveyard.</summary>
        [Test]
        public void DanseMacabreReturnsOnlyCreatureCards()
        {
            foreach (var isAnimated in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var golem = isAnimated ? game.Put(1, Artifact("Statue", 1)) : game.Put(1, ArtifactCreature("Statue", 2, 2));
                if (isAnimated)
                {
                    HandOver(game, 1);
                    game.Resolve(1, Instant("Target artifact becomes a 2/2 artifact creature until end of turn."), "G", On(golem));
                    HandOver(game, 0);
                }
                game.LoadDice(20, 10);
                Play(game, 0, Real("Danse Macabre"), "BBCCC");
                Finish(game);
                Assert.That((golem.Zone, golem.ControllerId), Is.EqualTo(isAnimated ? (ZoneType.Graveyard, 1) : (ZoneType.Battlefield, 0)));
            }
        }

        /// <summary>"Each player creates a ... token and puts a number of +1/+1 counters on it": everybody puts their own.</summary>
        [Test]
        public void EverybodyPutsTheirOwnCountersOnAFractal()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Enchantment("If you would put one or more counters on a permanent or player, put twice that many of each of those kinds of counters on that permanent or player instead."));
            foreach (var player in new[] { 0, 1 }) game.Put(player, Named("Ogre", 3, 3));
            game.Resolve(0, Real("Oversimplify"), "CCCGU");
            Finish(game);
            var powers = game.State.Battlefield.Where(o => o.IsToken).OrderBy(o => o.ControllerId).Select(o => o.Power.ToString());
            Assert.That(string.Join(" ", powers), Is.EqualTo("6 3"));
        }
        /// <summary>The same as Battle, also when it is somebody else's turn.</summary>
        private static CardInstance Siege(TestGame game, int player, int protector)
        {
            var battle = game.Put(player, Two("Invasion of Zendikar"));
            battle.ProtectorId = protector;
            Effects(game).AddCounters(battle.InstanceId, "defense", 3);
            return battle;
        }

        private static bool CanAttack(TestGame game, CardInstance creature, GameTarget target) => ActionRules.GetAttackerError(game.State, creature.ControllerId, new AttackDeclaration(creature.InstanceId, target)) == null;

        /// <summary>"This creature can't attack those players or planeswalkers they control this combat": not in the next one, and a battle is neither.</summary>
        [Test]
        public void ChaosDragonsRollCountsForOneCombat()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Chaos Dragon"));
            var (walker, siege) = (game.Put(1, Walker("Walker")), Battle(game, 0, 1));
            game.LoadDice(20, 3, 18, 5, 7);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Finish(game);
            Assert.That((CanAttack(game, dragon, At(1)), CanAttack(game, dragon, On(walker)), CanAttack(game, dragon, On(siege)), CanAttack(game, dragon, At(2))), Is.EqualTo((false, false, true, true)));
            Effects(game).AddExtraPhases(TurnStep.BeginningOfCombat);
            game.LoadDice(20, 18, 3, 5, 7);
            game.Attack((dragon, At(2)));
            Finish(game);
            dragon.IsTapped = false;
            while (game.State.CombatsThisTurn < 2 || game.State.Step != TurnStep.DeclareAttackers) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            Assert.That((CanAttack(game, dragon, At(1)), CanAttack(game, dragon, On(walker))), Is.EqualTo((true, true)));
        }

        /// <summary>"Can't attack its owner or planeswalkers its owner controls" and "may attack only ...": a battle is no planeswalker, and its protector does not control it.</summary>
        [Test]
        public void BattlesAreNotPlaneswalkersOfTheirProtector()
        {
            var game = new TestGame().Main();
            var (xantcha, siege) = (game.Put(1, Real("Xantcha, Sleeper Agent")), Siege(game, 1, 2));
            var own = Siege(game, 1, 0);
            Take(game, 2, xantcha);
            GoTo(game, TurnStep.DeclareAttackers, 2);
            Assert.That((CanAttack(game, xantcha, At(1)), CanAttack(game, xantcha, At(0)), CanAttack(game, xantcha, On(own)), CanAttack(game, xantcha, On(siege))), Is.EqualTo((false, true, true, false)));

            game = new TestGame().Main();
            var pramikon = game.Cast(0, Real("Pramikon, Sky Rampart"), "URW");
            Finish(game, "Left");
            var (cub, near, far) = (game.Put(0, Named("Cub", 1, 1)), Battle(game, 0, 1), Battle(game, 0, 2));
            var (walker, other) = (game.Put(1, Walker("Walker")), game.Put(2, Walker("Other")));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((CanAttack(game, cub, At(1)), CanAttack(game, cub, On(walker)), CanAttack(game, cub, At(2)), CanAttack(game, cub, On(other))), Is.EqualTo((true, true, false, false)));
            Assert.That((CanAttack(game, cub, On(near)), CanAttack(game, cub, On(far)), pramikon.Zone), Is.EqualTo((false, false, ZoneType.Battlefield)));
        }

        /// <summary>"Each opponent who does can't attack you or permanents you control": that includes a battle that you control, whoever protects it.</summary>
        [Test]
        public void TheSecondDoctorProtectsYourBattles()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Second Doctor"));
            var (yours, theirs, cub) = (Battle(game, 0, 2), Siege(game, 1, 0), game.Put(1, Named("Cub", 1, 1)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Draw");
            GoTo(game, TurnStep.DeclareAttackers, 1);
            Assert.That((CanAttack(game, cub, At(0)), CanAttack(game, cub, On(yours)), CanAttack(game, cub, On(theirs)), CanAttack(game, cub, At(2))), Is.EqualTo((false, false, true, true)));
        }
        /// <summary>712.9: whoever may play a card in the middle of an effect may also play the side of it that is a land.</summary>
        [Test]
        public void GixPlaysEitherSideThatIsALand()
        {
            var game = new TestGame().Main();
            var gix = game.Put(0, Real("Gix, Yawgmoth Praetor"));
            foreach (var card in new[] { Two("Bala Ged Recovery"), Two("Branchloft Pathway") }) game.PutOnTop(1, card);
            EmptyHand(game, 0);
            FillHand(game, 0, 2);
            foreach (var name in new[] { "Boulderloft Pathway", "Bala Ged Sanctuary" })
            {
                game.GiveMana(0, "BBBCCCC");
                Spend(game, gix, "Exile", "", At(1), "1", "Play " + name);
                Assert.That((game.Named(0, name).Count, game.State.GetPlayer(0).LandPlaysRemaining), Is.EqualTo((1, 0)), name);
                game.State.GetPlayer(0).LandsPlayedThisTurn = 0;
            }
        }

        /// <summary>The same for hideaway. The front of the card can be cast instead.</summary>
        [TestCase("Play Bala Ged Sanctuary", 1, 1)]
        [TestCase("Don't play it|Cast Bala Ged Recovery", 0, 0)]
        public void MosswortBridgeHidesACardWithALandOnItsBack(string answers, int lands, int inGraveyard)
        {
            var game = new TestGame().Main();
            var (bridge, bear) = (game.Put(0, Real("Mosswort Bridge"), ZoneType.Hand), game.Put(0, Bear, ZoneType.Graveyard));
            foreach (var card in new[] { Forest, Forest, Forest, Two("Bala Ged Recovery") }) game.PutOnTop(0, card);
            game.Submit(new PlayLand(0, bridge.InstanceId));
            Finish(game, "Bala Ged Recovery");
            (bridge.IsTapped, game.State.GetPlayer(0).LandsPlayedThisTurn) = (false, 0);
            game.Put(0, Named("Giant", 10, 10));
            game.GiveMana(0, "G");
            game.Use(0, bridge, "play the exiled card");
            Finish(game, answers.Split('|').Append("Bear").ToArray());
            Assert.That((game.Named(0, "Bala Ged Sanctuary").Count, bear.Zone == ZoneType.Graveyard ? 1 : 0), Is.EqualTo((lands, inGraveyard)));
        }

        /// <summary>The two spells are compared and not the cards, so what counts is the part of the card that is cast.</summary>
        [TestCase("{3}{G}", "Frogmyr Enforcer", "Prototype", true)]
        [TestCase("{2}{G}", "Frogmyr Enforcer", "Prototype", false)]
        [TestCase("{1}{G}", "Wear", "Wear", true)]
        [TestCase("{G}", "Wear", "Tear", true)]
        [TestCase("{2}{G}", "Wear", "Wear", false)]
        public void PowerbalanceComparesTheTwoSpells(string cost, string top, string way, bool isCast)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Powerbalance"));
            var (relic, aura) = (game.Put(1, Artifact("Relic", 1)), game.Put(1, Enchantment("You have hexproof.")));
            var card = game.PutOnTop(0, top == "Wear" ? Two(top) : Real(top));
            HandOver(game, 1);
            game.Cast(1, MockDecks.Card("Spell", cost, "Instant", "You gain 1 life."), "GGGG");
            Finish(game, "Reveal it", "Cast " + top, way, aura.Name);
            var isOnTop = game.State.GetPlayer(0).Library.FirstOrDefault() == card;
            Assert.That(isOnTop, Is.EqualTo(!isCast));
            if (!isCast) return;
            if (top == "Wear") Assert.That((relic.Zone, aura.Zone), Is.EqualTo(way == "Wear" ? (ZoneType.Graveyard, ZoneType.Battlefield) : (ZoneType.Battlefield, ZoneType.Graveyard)));
            else Assert.That((card.Zone, Stats(card)), Is.EqualTo((ZoneType.Battlefield, (2, 2))));
        }

        /// <summary>Counterbalance looks at the revealed card, and a split card has the mana value of both halves there.</summary>
        [TestCase("{2}{G}", true)]
        [TestCase("{1}{G}", false)]
        public void CounterbalanceCountsBothHalves(string cost, bool isCountered)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Counterbalance"));
            game.PutOnTop(0, Two("Wear"));
            HandOver(game, 1);
            game.Cast(1, MockDecks.Card("Spell", cost, "Instant", "You gain 1 life."), "GGGG");
            Finish(game, "Reveal it");
            Assert.That(game.State.GetPlayer(1).Life, Is.EqualTo(isCountered ? 40 : 41));
        }

        /// <summary>A spell from the hand may be cast with fuse or as a prototype while something resolves. Both halves count together for its mana value.</summary>
        [Test]
        public void ExpertisesCastPrototypesAndBothHalves()
        {
            var game = new TestGame().Main();
            var (enforcer, wear) = (game.Put(0, Real("Frogmyr Enforcer"), ZoneType.Hand), game.Put(0, Two("Wear"), ZoneType.Hand));
            Play(game, 0, Real("Baral's Expertise"), "UUCCC");
            Finish(game, "Cast Frogmyr Enforcer");
            Assert.That((enforcer.Zone, Stats(enforcer), enforcer.ManaValue), Is.EqualTo((ZoneType.Battlefield, (2, 2), 4)));
            var (relic, aura) = (game.Put(1, Artifact("Relic", 1)), game.Put(1, Enchantment("You have shroud.")));
            Play(game, 0, Real("Yahenni's Expertise"), "BBCC");
            Finish(game, "Cast Wear // Tear", "Wear // Tear", "Relic", "Test");
            Assert.That((relic.Zone, aura.Zone, wear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        /// <summary>Nobody knows what a card is that is exiled face down, so Oblivion Sower leaves it there.</summary>
        [Test]
        public void OblivionSowerLeavesFaceDownCards()
        {
            var game = new TestGame().Main();
            var (hidden, open) = (game.Put(1, Forest, ZoneType.Exile), game.Put(1, MockDecks.BasicLand('R'), ZoneType.Exile));
            hidden.IsHidden = true;
            game.Cast(0, Real("Oblivion Sower"), "CCCCCC");
            game.Say("P1");
            while (game.State.PendingChoice != null || game.State.Stack.Count > 1)
            {
                Assert.That(game.State.PendingChoice?.Options.Any(o => o.CardId == hidden.InstanceId), Is.Not.True);
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            Assert.That((hidden.Zone, open.Zone, open.ControllerId), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, 0)));
        }

        /// <summary>"They put two +1/+1 counters on a creature they control": Vorinclex doubles what the chosen player puts, and halves what others do.</summary>
        [TestCase(0, 1, 1)]
        [TestCase(1, 1, 4)]
        public void GluntchLetsTheChosenPlayerPutTheCounters(int holder, int chosen, int counters)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Gluntch, the Bestower"));
            game.Put(holder, Real("Vorinclex, Monstrous Raider"));
            var cub = game.Put(chosen, Named("Cub", 1, 1));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "P1", "Cub", "P2", "P3");
            Assert.That(Counters(cub), Is.EqualTo(counters));
        }

        /// <summary>"Cast the copies if able": only the order is up to the player.</summary>
        [Test]
        public void SpelltwineHasToCastBothCopies()
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Instant("You gain 5 life."), ZoneType.Graveyard), game.Put(1, Instant("You lose 3 life."), ZoneType.Graveyard));
            game.Cast(0, Real("Spelltwine"), "UCCCCC", On(mine), On(theirs));
            game.PassAround();
            Assert.That(game.Options.Count, Is.EqualTo(2), string.Join(" | ", game.Options));
            Finish(game);
            Assert.That(game.State.GetPlayer(0).Life, Is.EqualTo(42));
        }

        /// <summary>Everybody can pay 0 life (119.4b), and what follows still happens. Where nothing would follow, nobody is asked.</summary>
        [Test]
        public void GrahaTiaMakesAHeroForNothing()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("G'raha Tia, Scion Reborn"));
            game.Cast(0, Artifact("Mox", 0), "");
            Finish(game, "Yes");
            Assert.That((Stats(game.Named(0, "Hero").Single()), game.State.GetPlayer(0).Life), Is.EqualTo(((1, 1), 40)));
            game = new TestGame().Main();
            game.Put(0, Real("Tymna the Weaver"));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            while (game.State.Stack.Count > 0)
            {
                Assert.That(game.State.PendingChoice, Is.Null);
                game.Pass();
            }
        }

        /// <summary>"They put a -1/-1 counter": whoever blights puts it, so what looks at the counters that you put does not see it.</summary>
        [Test]
        public void WhoeverBlightsPutsTheCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you put one or more -1/-1 counters on a creature, you gain 1 life."));
            var (mine, theirs) = (game.Put(0, Named("Mine", 3, 3)), game.Put(1, Named("Theirs", 3, 3)));
            game.Resolve(0, Sorcery("Each player blights 1."), "G");
            Finish(game);
            Assert.That((mine.GetCounters("-1/-1"), theirs.GetCounters("-1/-1"), game.State.GetPlayer(0).Life), Is.EqualTo((1, 1, 41)));
        }

        /// <summary>"Exile it, then return it": Ifrit is not found once it is in the graveyard.</summary>
        [TestCase(true, ZoneType.Battlefield)]
        [TestCase(false, ZoneType.Graveyard)]
        public void IfritOnlyComesBackFromTheBattlefield(bool stays, ZoneType expected)
        {
            var game = new TestGame().Main();
            var clive = game.Put(0, Two("Clive, Ifrit's Dominant"));
            game.GiveMana(0, "RRCCCC");
            game.Use(0, clive, "transformed");
            Finish(game);
            Assert.That(clive.Name, Is.EqualTo("Ifrit, Warden of Inferno"));
            Effects(game).AddCounters(clive.InstanceId, "lore", 1);
            Finish(game);
            Effects(game).AddCounters(clive.InstanceId, "lore", 1);
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            if (!stays) Effects(game).MoveCards(new[] { clive.InstanceId }, ZoneType.Graveyard);
            Finish(game, "Stay", "Leave");
            Assert.That((clive.Zone, clive.Name), Is.EqualTo((expected, "Clive, Ifrit's Dominant")));
        }

        /// <summary>"That much damage" is one for each card that was put into a graveyard, and none for what is exiled instead.</summary>
        [TestCase(false, 38)]
        [TestCase(true, 40)]
        public void ValakutExplorationCountsWhatReachesTheGraveyard(bool isExiled, int life)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Valakut Exploration"));
            if (isExiled) game.Put(2, Real("Rest in Peace"));
            foreach (var card in new[] { Bear, Bear }) game.PutOnTop(0, card);
            for (var i = 0; i < 2; i++)
            {
                game.State.GetPlayer(0).LandsPlayedThisTurn = 0;
                game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
                Finish(game);
            }
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(game.State.GetPlayer(1).Life, Is.EqualTo(life));
        }

        // ---------------------------------------------------------------- Tokens that are created together

        /// <summary>Encore creates all of its tokens at once, so each of them sees the other two enter (603.6a).</summary>
        [Test]
        public void EncoreTokensSeeEachOtherEnter()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Creature(1, 1, "Whenever another creature you control enters, you gain 1 life.\nEncore {1} ({1}, Exile this card from your graveyard: For each opponent, create a token copy that attacks that opponent this turn if able. They gain haste. Sacrifice them at the beginning of the next end step. Activate only as a sorcery.)"), ZoneType.Graveyard);
            game.Put(0, Real("Peregrin Took"));
            game.GiveMana(0, "C");
            game.Use(0, card, "Encore");
            Finish(game);
            Assert.That((game.State.GetPlayer(0).Life, Tokens(game, 0, card.Name), Tokens(game, 0, "Food")), Is.EqualTo((46, 3, 1)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.AssertRejected(new DeclareAttackers(0), "");
            game.Attack(game.Named(0, card.Name).Select((t, i) => (t, GameTarget.Player(i + 1))).ToArray());
            Finish(game);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((Tokens(game, 0, card.Name), Tokens(game, 0, "Food")), Is.EqualTo((0, 0)), "What the effect says about its tokens counts for the Food, too.");
        }

        [Test]
        public void FurygaleFlockingSendsTwoToEachOpponent()
        {
            var game = new TestGame().Main();
            foreach (var name in new[] { "Peregrin Took", "Mondrak, Glory Dominus" }) game.Put(0, Real(name));
            game.Resolve(0, Real("Furygale Flocking"), "CCCCCCCCRR");
            Finish(game);
            var tokens = game.Named(0, "Elemental");
            Assert.That((tokens.Count, Tokens(game, 0, "Food")), Is.EqualTo((12, 2)));
            Assert.That(Enumerable.Range(1, 3).Select(i => tokens.Count(t => t.HasKeyword(Keyword.MustAttackPlayer + i))), Is.EqualTo(new[] { 4, 4, 4 }));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.AssertRejected(new DeclareAttackers(0), "");
        }

        [Test]
        public void AsinineAnticsCreatesItsRolesTogether()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Peregrin Took"));
            var creatures = Enumerable.Range(1, 3).SelectMany(i => new[] { game.Put(i, Named("Big " + i, 4, 4)), game.Put(i, Named("Large " + i, 5, 5)) }).ToList();
            game.Resolve(0, Real("Asinine Antics"), "CCUU");
            Finish(game);
            Assert.That(creatures.Select(Stats), Is.All.EqualTo((1, 1)));
            Assert.That((Tokens(game, 0, "Cursed"), Tokens(game, 0, "Food")), Is.EqualTo((6, 1)));
        }

        /// <summary>With a doubler each creature gets two Roles, and only the newer one stays.</summary>
        [Test]
        public void TwistedSewerWitchGivesEachRatItsOwnRole()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mondrak, Glory Dominus"));
            game.Resolve(0, Real("Twisted Sewer-Witch"), "CCCBB");
            Finish(game);
            var rats = game.Named(0, "Rat");
            Assert.That((rats.Count, game.Named(0, "Wicked").Select(t => t.AttachedToId).Distinct().Count(), Tokens(game, 0, "Wicked")), Is.EqualTo((2, 2, 2)));
            Assert.That(rats.Select(Stats), Is.All.EqualTo((2, 2)));
        }

        /// <summary>The Food that Peregrin Took adds is tapped as well, but it is no creature and attacks nobody.</summary>
        [TestCase("create a 1/1 white Soldier creature token that's tapped and attacking.")]
        [TestCase("for each opponent, create a 1/1 white Soldier creature token that's tapped and attacking that player.")]
        public void AFoodDoesNotAttack(string text)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Peregrin Took"));
            var leader = game.Put(0, Creature(2, 2, "Whenever this creature attacks, " + text));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((leader, GameTarget.Player(1)));
            var asked = new List<string>();
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else
                {
                    asked.Add(game.State.PendingChoice.Prompt);
                    game.Choose(0);
                }
            }
            Assert.That(asked.Where(a => a.Contains("Food")), Is.Empty);
            Assert.That((IsAttacking(game, game.Named(0, "Soldier")[0]), game.Named(0, "Food").Single().IsTapped), Is.EqualTo((true, true)));
        }

        /// <summary>What a token devours is gone before it enters, and it enters with its counters.</summary>
        [Test]
        public void ADevouringTokenEntersWithItsCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Dragon Broodmother"));
            game.Put(0, Enchantment("Whenever a creature you control with power 3 or greater enters, you gain 1 life."));
            var bear = game.Put(0, Creature(2, 2, "Whenever another creature you control enters, you gain 10 life."));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack(bear.Name, "nothing more");
            Finish(game);
            Assert.That((bear.Zone, Stats(game.Named(0, "Dragon").Single()), game.State.GetPlayer(0).Life), Is.EqualTo((ZoneType.Graveyard, (3, 3), 41)));
        }

        /// <summary>"Return them to the battlefield" is about whoever controlled them. They are an artifact from the start, and no creature.</summary>
        [TestCase(0)]
        [TestCase(1)]
        public void TomBertAndWilliamReturnAsAnArtifact(int controller)
        {
            var game = new TestGame().Main(controller);
            var trolls = game.Put(0, Real("Tom, Bert, and William"));
            if (controller != 0) game.Resolve(controller, Sorcery("Gain control of target creature."), "G", GameTarget.Card(trolls.InstanceId));
            game.Put(controller, Enchantment("Whenever a creature you control enters, you gain 1 life."));
            game.Put(controller, Enchantment("Whenever an artifact you control enters, you gain 10 life."));
            Kill(game, trolls);
            Finish(game);
            Assert.That((trolls.Zone, trolls.ControllerId, trolls.IsCreature, trolls.Effective.HasType("Artifact"), trolls.Effective.HasType("Troll")), Is.EqualTo((ZoneType.Battlefield, controller, false, true, false)));
            Assert.That(game.State.GetPlayer(controller).Life, Is.EqualTo(50));
        }

        /// <summary>The cards go into the library together, but nobody needs to put them in order before it is shuffled.</summary>
        [Test]
        public void MordenkainenAsksForNoOrder()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Real("Mordenkainen"));
            Effects(game).AddCounters(walker.InstanceId, "loyalty", 10);
            EmptyHand(game, 0);
            FillHand(game, 0, 3);
            var library = game.State.GetPlayer(0).Library.Count;
            game.Use(0, walker, "-10");
            while (game.State.Stack.Count > 0)
            {
                Assert.That(game.State.PendingChoice?.Prompt, Is.Null);
                game.Pass();
            }
            Assert.That((game.State.GetPlayer(0).Hand.Count, game.State.GetPlayer(0).Library.Count), Is.EqualTo((library, 3)));
        }
        // ---------------------------------------------------------------- Cards that come back with their other side

        /// <summary>"Under his owner's control", also when somebody else has borrowed the creature and uses its ability.</summary>
        [Test]
        public void ABorrowedNicolBolasGoesBackToItsOwner()
        {
            var game = new TestGame().Main(1);
            var dragon = game.Put(0, Two("Nicol Bolas, the Ravager"));
            game.Resolve(1, Sorcery("Gain control of target creature."), "G", GameTarget.Card(dragon.InstanceId));
            game.GiveMana(1, "CCCCUBR");
            game.Use(1, dragon, "Exile");
            Finish(game);
            Assert.That((dragon.Zone, dragon.ControllerId, dragon.Name, dragon.GetCounters("loyalty")), Is.EqualTo((ZoneType.Battlefield, 0, "Nicol Bolas, the Arisen", 7)));
        }

        /// <summary>712.11a: a card without another side stays in exile, and one with another side has its own.</summary>
        [TestCase("Brazen Borrower", ZoneType.Exile, "Brazen Borrower")]
        [TestCase("Glasspool Mimic", ZoneType.Battlefield, "Glasspool Shore")]
        [TestCase("Malakir Rebirth", ZoneType.Battlefield, "Malakir Mire")]
        [TestCase("Beanstalk Giant", ZoneType.Exile, "Beanstalk Giant")]
        public void ACopyOfNicolBolasReturnsWithItsOwnOtherSide(string name, ZoneType where, string becomes)
        {
            var game = new TestGame().Main();
            var original = game.Put(1, Two("Nicol Bolas, the Ravager"));
            var copy = game.Put(0, Two(name));
            Effects(game).BecomeCopy(copy.InstanceId, original.FaceToCopy, Duration.Permanent, 0);
            game.GiveMana(0, "CCCCUBR");
            game.Use(0, copy, "Exile");
            Finish(game);
            Assert.That((copy.Zone, copy.Name), Is.EqualTo((where, becomes)));
        }
        // ---------------------------------------------------------------- What happens for each card

        /// <summary>Whoever loses several creatures searches once, and all of the lands enter at the same time (608.2f).</summary>
        [Test]
        public void WindsOfAbandonSearchesOnceForAllLands()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ob Nixilis, Unshackled"));
            game.Put(2, Enchantment("Whenever one or more lands you control enter, you gain 1 life."));
            foreach (var player in new[] { 2, 1, 2, 2 }) game.Put(player, Bear);
            for (var player = 1; player <= 3; player++) for (var i = 0; i < 4; i++) game.PutOnTop(player, Forest);
            PlayFace(game, 0, game.Put(0, Real("Winds of Abandon"), ZoneType.Hand), 0, "CCCCWW", "Overload");
            var askedPlayers = new List<int>();
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else
                {
                    if (game.State.PendingChoice.Prompt.Contains("Winds")) askedPlayers.Add(game.State.PendingChoice.PlayerId);
                    game.Choose(0);
                }
            }
            Assert.That(Enumerable.Range(1, 3).Select(i => game.Named(i, "Forest").Count(f => f.IsTapped)), Is.EqualTo(new[] { 1, 3, 0 }));
            Assert.That(askedPlayers, Is.EqualTo(new[] { 1, 2, 2, 2 }), "In turn order, and not in the order of the creatures.");
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 30, 31, 40 }));
        }

        [TestCase("Curse of the Swine")]
        [TestCase("Rampage of the Clans")]
        public void TokensForEachLostPermanentAreCreatedTogether(string name)
        {
            var game = new TestGame().Main();
            var things = Enumerable.Range(0, 3).Select(i => game.Put(1, ArtifactCreature("Thing " + i, 1, 1))).Append(game.Put(2, ArtifactCreature("Other", 1, 1))).ToList();
            game.Put(1, Creature(2, 2, "If one or more tokens would be created under your control, those tokens plus an additional Food token are created instead."));
            var isSwine = name == "Curse of the Swine";
            Play(game, 0, game.Put(0, Real(name), ZoneType.Hand), isSwine ? "CCCCUU" : "CCCG", null, isSwine ? (int?)4 : null, isSwine ? things.Select(On).ToArray() : new GameTarget[0]);
            Finish(game);
            var token = isSwine ? "Boar" : "Centaur";
            Assert.That((Tokens(game, 1, token), Tokens(game, 1, "Food"), Tokens(game, 2, token), Tokens(game, 0, token)), Is.EqualTo((3, 1, 1, 0)));
        }

        /// <summary>Two cards that go back together can be put in any order.</summary>
        [Test]
        public void SylvanLibraryPutsTwoCardsBackInAnyOrder()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sylvan Library"));
            foreach (var name in new[] { "Third", "Second", "First" }) game.PutOnTop(0, Named(name, 1, 1));
            game.AdvanceTo(TurnStep.Draw, 0);
            Finish(game, "Draw two cards", "Choose First", "Choose Third", "on top");
            var library = game.State.GetPlayer(0).Library.Take(2).Select(c => c.Name).ToList();
            Assert.That(library, Is.EquivalentTo(new[] { "First", "Third" }));
            Assert.That((game.State.GetPlayer(0).Life, game.State.GetPlayer(0).Hand.Any(c => c.Name == "Second")), Is.EqualTo((40, true)));
        }

        /// <summary>101.4: the active player goes first, whoever controls the spell.</summary>
        [Test]
        public void TheActivePlayerActsBeforeWhoeverControlsTheSpell()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) FillHand(game, i, 3);
            HandOver(game, 1);
            game.Cast(1, Instant("You and target opponent each discard a card."), "G", At(0));
            var asked = new List<int>();
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else
                {
                    asked.Add(game.State.PendingChoice.PlayerId);
                    game.Choose(0);
                }
            }
            Assert.That(asked, Is.EqualTo(new[] { 0, 1 }));
        }
        // ---------------------------------------------------------------- Small steps of an effect

        /// <summary>It enters attached, so nobody chooses something else for it first.</summary>
        [TestCase("Gryff's Boon")]
        [TestCase("Smoke Shroud")]
        public void AnAuraThatReturnsAttachedEntersThatWay(string name)
        {
            var game = new TestGame().Main();
            var (aura, other) = (game.Put(0, Real(name), ZoneType.Graveyard), game.Put(0, Bear));
            game.Put(0, Enchantment("Whenever an Aura you control becomes attached to a creature you control, you gain 1 life."));
            var ninja = game.Put(0, Named("Kunoichi", 1, 1, "Ninja"), ZoneType.Hand);
            Play(game, 0, ninja, "CCG");
            Finish(game, "Yes");
            if (name == "Gryff's Boon")
            {
                game.GiveMana(0, "CCCW");
                game.Use(0, aura, "to the battlefield attached", On(ninja));
                Finish(game);
            }
            Assert.That((aura.Zone, aura.AttachedToId == ninja.InstanceId, game.State.Battlefield.Any(o => o.AttachedToId == other.InstanceId), game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, true, false, 41)));
        }

        /// <summary>The rest goes to the bottom in any order, and not in a random one.</summary>
        [Test]
        public void VivienPutsTheRestOnTheBottomInAnyOrder()
        {
            var game = new TestGame().Main();
            var vivien = game.Put(0, Real("Vivien, Champion of the Wilds"));
            foreach (var name in new[] { "Third", "Second", "First" }) game.PutOnTop(0, Named(name, 1, 1));
            game.Use(0, vivien, "-2");
            game.ResolveStack();
            game.Say("Exile Second");
            Assert.That(game.State.PendingChoice?.Type, Is.EqualTo(ChoiceType.CardOrder));
            Finish(game);
            Assert.That(game.Player(0).Library.Skip(game.Player(0).Library.Count - 2).Select(c => c.Name), Is.EquivalentTo(new[] { "First", "Third" }));
        }

        /// <summary>Who has no more than that keeps everything, and is not asked.</summary>
        [Test]
        public void PlanetaryAnnihilationAsksOnlyWhoeverHasTooManyLands()
        {
            var game = new TestGame().Main();
            foreach (var (player, lands) in new[] { (0, 6), (1, 8), (2, 3) }) for (var i = 0; i < lands; i++) game.Put(player, Forest);
            var asked = new List<int>();
            Play(game, 0, Real("Planetary Annihilation"), "CCCRR");
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else
                {
                    asked.Add(game.State.PendingChoice.PlayerId);
                    game.Choose(0);
                }
            }
            Assert.That(asked.Distinct(), Is.EqualTo(new[] { 1 }));
            Assert.That(Enumerable.Range(0, 3).Select(i => game.Named(i, "Forest").Count()), Is.EqualTo(new[] { 6, 6, 3 }));
        }

        /// <summary>Any amount of life is more than the library has cards, too: with Laboratory Maniac that wins the game.</summary>
        [Test]
        public void NecrodominanceDrawsMoreCardsThanThereAre()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Necrodominance"));
            game.Put(0, Real("Laboratory Maniac"));
            var cards = game.Player(0).Library.Count;
            Effects(game).ChangeLife(0, cards + 10 - game.Player(0).Life);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            game.Say($"Pay {cards + 1} life");
            game.Notice();
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((true, (int?)0)));
        }

        /// <summary>Whoever returns it controls it, as it does not say "under its owner's control" (110.2a).</summary>
        [Test]
        public void ABorrowedNineLivesFamiliarComesBackToWhoeverBorrowedIt()
        {
            var game = new TestGame().Main();
            var familiar = game.Put(1, Real("Nine-Lives Familiar"));
            Effects(game).AddCounters(familiar.InstanceId, "revival", 3);
            Take(game, 0, familiar);
            Kill(game, familiar);
            Finish(game);
            Assert.That(familiar.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That((familiar.Zone, familiar.ControllerId, familiar.OwnerId, familiar.GetCounters("revival")), Is.EqualTo((ZoneType.Battlefield, 0, 1, 2)));
        }

        /// <summary>A token ceases to exist in any library, so nobody has to say where it goes.</summary>
        [Test]
        public void AetherspoutsAsksOnlyAboutCards()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Effects(game).CreateTokens(0, Named("Cub", 2, 2), 1, false);
            var token = game.State.Battlefield.Single(o => o.IsToken);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Attack((bear, GameTarget.Player(1)), (token, GameTarget.Player(1)));
            HandOver(game, 1);
            Play(game, 1, Real("Aetherspouts"), "CCCUU");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.CardId, Is.EqualTo(bear.InstanceId));
            game.Choose(0);
            Assert.That((game.State.PendingChoice == null, bear.Zone, game.State.Battlefield.Any(o => o.IsToken)), Is.EqualTo((true, ZoneType.Library, false)));
        }

        /// <summary>Counters that others put on their creatures are not put by whoever controls the ability.</summary>
        [Test]
        public void OrzhovAdvokistLetsEverybodyPutTheirOwnCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Orzhov Advokist"));
            game.Put(0, Enchantment("Whenever you put one or more +1/+1 counters on a creature, you gain 1 life."));
            var bears = Enumerable.Range(0, 3).Select(i => game.Put(i, Bear)).ToList();
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Grizzly Bears", "Bear");
            Assert.That(bears.Select(Counters), Is.EqualTo(new[] { 2, 2, 2 }));
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 41, 40, 40, 40 }));
        }
        // ---------------------------------------------------------------- The top card

        private static string Question(TestGame game) => game.State.PendingChoice is PendingChoice ask ? $"{ask.Prompt} [{string.Join(" | ", ask.Options.Select(o => o.Label))}]" : "";

        /// <summary>One question says which card it is, and all that can happen to it.</summary>
        [Test]
        public void RisenReefSaysWhatHappensToTheTopCard()
        {
            var game = new TestGame().Main();
            game.PutOnTop(0, Forest);
            Play(game, 0, Real("Risen Reef"), "CGU");
            game.ResolveStack();
            Assert.That(Question(game), Is.EqualTo("Risen Reef: Forest is on top of your library. [Put it onto the battlefield tapped | Put it into your hand]"));
            game.Choose(0);
            game.PutOnTop(0, Bear);
            Play(game, 0, Named("Spark", 1, 1, "Elemental"), "G");
            game.ResolveStack();
            Assert.That((Question(game), game.Named(0, "Forest").Single().IsTapped, game.Player(0).Hand.Last().Name), Is.EqualTo(("", true, "Bear")));
        }

        /// <summary>Whoever looks at the top card gets to see it, also when nothing happens to it.</summary>
        [Test]
        public void ExplorersScopeShowsACardThatStaysThere()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Equip(game, 0, Real("Explorer's Scope"), bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.PutOnTop(0, Artifact("Relic"));
            game.PutOnTop(0, Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Attack((bear, GameTarget.Player(1)));
            game.ResolveStack();
            Assert.That(Question(game), Is.EqualTo("Explorer's Scope: Relic is on top of your library. [Leave it on top]"));
            game.Choose(0);
            Assert.That((Question(game), game.Player(0).Library[0].Name), Is.EqualTo(("", "Relic")));
        }

        /// <summary>Two things that you may do with the card are one question. What you take is revealed to everybody.</summary>
        [TestCase("Reveal it and put it into your hand", ZoneType.Hand, true)]
        [TestCase("Put it into your graveyard", ZoneType.Graveyard, false)]
        [TestCase("Leave it on top", ZoneType.Library, false)]
        public void GatheringStoneAsksOnceWhatHappensToTheCard(string answer, ZoneType zone, bool isRevealed)
        {
            var game = new TestGame().Main();
            var scout = game.PutOnTop(0, Named("Scout", 1, 1, "Elf"));
            Play(game, 0, Real("Gathering Stone"), "CCCC");
            game.ResolveStack();
            game.Say("Elf");
            game.ResolveStack();
            Assert.That(Question(game), Is.EqualTo("Gathering Stone: Scout is on top of your library. [Reveal it and put it into your hand | Put it into your graveyard | Leave it on top]"));
            game.Say(answer);
            Assert.That((scout.Zone, game.Engine.Log.Any(l => l.Contains("reveals Scout")), Question(game)), Is.EqualTo((zone, isRevealed, "")));
        }

        [Test]
        public void GatheringStoneMayAlsoBuryAnyOtherCard()
        {
            var game = new TestGame().Main();
            var relic = game.PutOnTop(0, Artifact("Relic"));
            Play(game, 0, Real("Gathering Stone"), "CCCC");
            game.ResolveStack();
            game.Say("Elf");
            game.ResolveStack();
            Assert.That(Question(game), Is.EqualTo("Gathering Stone: Relic is on top of your library. [Put it into your graveyard | Leave it on top]"));
            game.Choose(0);
            Assert.That(relic.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        /// <summary>A land may also go into the hand, and another card has to (ruling of 2024-07-26).</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void FecundGreenshellPutsALandWhereYouWant(bool ontoBattlefield)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Fecund Greenshell"));
            var (relic, forest) = (game.PutOnTop(0, Artifact("Relic")), game.PutOnTop(0, Forest));
            foreach (var name in new[] { "First", "Second" })
            {
                game.Resolve(0, Named(name, 1, 3), "G");
                Finish(game, ontoBattlefield ? "onto the battlefield" : "into your hand");
            }
            Assert.That((forest.Zone, relic.Zone), Is.EqualTo((ontoBattlefield ? ZoneType.Battlefield : ZoneType.Hand, ZoneType.Hand)));
        }

        /// <summary>What does not fit can go to the bottom, and that is not more than one question either.</summary>
        [Test]
        public void LurkingPredatorsAsksWhetherTheCardGoesToTheBottom()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Lurking Predators"));
            var (bear, relic) = (game.PutOnTop(0, Bear), game.PutOnTop(0, Artifact("Relic")));
            HandOver(game, 1);
            for (var i = 0; i < 2; i++)
            {
                game.Cast(1, Instant("You gain 1 life."), "G");
                game.ResolveStack();
                if (i > 0) break;
                Assert.That(Question(game), Is.EqualTo("Lurking Predators: Relic is on top of your library. [Put that card on the bottom of your library | Leave it on top]"));
                game.Choose(0);
                game.ResolveStack();
                HandOver(game, 1);
            }
            Assert.That((bear.Zone, game.Player(0).Library.Last().InstanceId), Is.EqualTo((ZoneType.Battlefield, relic.InstanceId)));
        }

        /// <summary>Kinds in a list are kinds like others, and looking is no question of its own.</summary>
        [Test]
        public void KenessosAndTheQuestAskTheSameWay()
        {
            var game = new TestGame().Main();
            var kraken = game.PutOnTop(0, Named("Deep One", 8, 8, "Kraken"));
            game.GiveMana(0, "CCCG");
            game.Use(0, game.Put(0, Real("Kenessos, Priest of Thassa")), "Look at the top card");
            game.ResolveStack();
            Assert.That(Question(game), Is.EqualTo("Kenessos, Priest of Thassa: Deep One is on top of your library. [Put it onto the battlefield | Put it on the bottom of your library | Leave it on top]"));
            game.Choose(1);
            Assert.That(game.Player(0).Library.Last(), Is.SameAs(kraken));

            game = new TestGame().Main();
            var quest = game.Put(0, Real("Quest for Ula's Temple"));
            game.AdvanceTo(TurnStep.PrecombatMain, 3);
            game.PutOnTop(0, Bear);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(Question(game), Is.EqualTo("Quest for Ula's Temple: Bear is on top of your library. [Reveal it and put a quest counter on Quest for Ula's Temple | Leave it on top]"));
            game.Choose(0);
            Assert.That((quest.GetCounters("quest"), game.Player(0).Library[0].Name), Is.EqualTo((1, "Bear")));
        }

        /// <summary>A bot takes what is good, and does not bury its cards.</summary>
        [Test]
        public void ABotTakesTheTopCardAndBuriesNothing()
        {
            var game = new TestGame().Main();
            game.PutOnTop(0, Named("Scout", 1, 1, "Elf"));
            game.PutOnTop(0, Artifact("Relic"));
            var forest = game.PutOnTop(0, Forest);
            var bot = new BasicBot(0);
            Play(game, 0, Real("Sarinth Steelseeker"), "CG");
            game.ResolveStack();
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, Artifact("Rock " + i), "C");
                game.ResolveStack();
                game.Submit(bot.Choose(game.State));
            }
            Assert.That((forest.Zone, game.Player(0).Library[0].Name, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Hand, "Relic", 0)));
        }
        /// <summary>"Up to two" may also be fewer, for whoever wants something to die.</summary>
        [Test]
        public void ArchfiendOfDepravityLetsYouKeepFewer()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Archfiend of Depravity"));
            var bears = Enumerable.Range(0, 3).Select(i => game.Put(1, Named("Bear " + i, 2, 2))).ToList();
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.ResolveStack();
            Assert.That(Question(game), Is.EqualTo("Archfiend of Depravity: which do you keep? [Keep Bear 0 | Keep Bear 1 | Keep Bear 2 | Keep no more]"));
            game.Choose(1);
            Assert.That(game.Options.Last(), Is.EqualTo("Keep no more"));
            game.Say("Keep Bear 2");
            Assert.That(bears.Select(b => b.Zone == ZoneType.Battlefield), Is.EqualTo(new[] { false, true, true }));

            var wall = game.Put(2, Named("Wall", 0, 4));
            game.AdvanceTo(TurnStep.EndStep, 2);
            game.ResolveStack();
            Assert.That(Question(game), Is.EqualTo("Archfiend of Depravity: you may keep Wall. [Keep it | Sacrifice it]"));
            game.Choose(1);
            Assert.That((wall.Zone, Question(game)), Is.EqualTo((ZoneType.Graveyard, "")));

            game.AdvanceTo(TurnStep.EndStep, 3);
            game.ResolveStack();
            Assert.That(Question(game), Is.EqualTo(""), "Whoever has no creature is not asked.");

            game.AdvanceTo(TurnStep.EndStep, 1);
            game.ResolveStack();
            Assert.That(Question(game), Is.EqualTo("Archfiend of Depravity: you may keep Bear 1 and Bear 2. [Keep them all | Sacrifice some]"));
            game.Choose(0);
            Assert.That((game.Named(1, "Bear 1").Count, game.Named(1, "Bear 2").Count), Is.EqualTo((1, 1)));
        }

        // ------------------------------------------------------------ Extra turns, and turns without an untap step

        /// <summary>The official ruling: "If you end up skipping the extra turn that is gained, you do not lose the game."</summary>
        [Test]
        public void FinalFortuneOnlyEndsItsOwnExtraTurn()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Stranglehold"));
            game.Resolve(0, Real("Final Fortune"), "RR");
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.State.IsExtraTurn, Is.False);
            GoTo(game, TurnStep.PrecombatMain, 0);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((game.State.IsGameOver, game.Player(0).HasLost), Is.EqualTo((false, false)), "The extra turn was skipped, and it is the only one that ends badly.");
        }

        [Test]
        public void FinalFortuneIsHarmlessWhenItsTurnEndsEarly()
        {
            var game = new TestGame(2).Main();
            var sundial = game.Put(0, Real("Sundial of the Infinite"));
            game.Resolve(0, Real("Final Fortune"), "RR");
            GoTo(game, TurnStep.PostcombatMain, 0);
            GoTo(game, TurnStep.Upkeep, 0);
            Assert.That(game.State.IsExtraTurn, Is.True);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Spend(game, sundial, "End the turn", "C");
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).HasLost, Is.False);
        }

        /// <summary>The most recently created extra turn is taken first.</summary>
        [Test]
        public void FinalFortuneWaitsForItsTurnBehindAnother()
        {
            var game = new TestGame(2).Main();
            game.Resolve(0, Real("Final Fortune"), "RR");
            game.Resolve(0, Real("Time Warp"), "CCCUU", At(0));
            var first = game.State.TurnNumber;
            GoTo(game, TurnStep.EndStep, 0);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((game.State.TurnNumber, game.State.IsExtraTurn), Is.EqualTo((first + 1, true)));
            GoTo(game, TurnStep.EndStep, 0);
            Assert.That(game.Player(0).HasLost, Is.False, "This is the turn of Time Warp.");
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((game.State.TurnNumber, game.State.IsExtraTurn, game.Player(0).HasLost), Is.EqualTo((first + 2, true, false)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void SavorTheMomentSkipsTheUntapStepOfItsOwnTurn()
        {
            var game = new TestGame(2).Main();
            var land = game.Put(0, Forest);
            game.Resolve(0, Real("Savor the Moment"), "CUU");
            game.Resolve(0, Real("Time Warp"), "CCCUU", At(0));
            Effects(game).SetTapped(land.InstanceId, true);
            GoTo(game, TurnStep.EndStep, 0);
            GoTo(game, TurnStep.Upkeep, 0);
            Assert.That(land.IsTapped, Is.False, "The turn of Time Warp comes first, and has an untap step.");
            Effects(game).SetTapped(land.InstanceId, true);
            var bear = game.Put(0, Bear);
            bear.SummoningSickness = true;
            GoTo(game, TurnStep.EndStep, 0);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((game.State.IsExtraTurn, land.IsTapped, CanAttack(game, bear, At(1))), Is.EqualTo((true, true, true)), "Nothing untaps, but the creature is there since the turn began (302.6).");
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.Upkeep, 0);
            Assert.That(land.IsTapped, Is.False);
        }

        /// <summary>A creature can attack once its controller has had it since their turn began (302.6), and that has nothing to do with the untap step.</summary>
        [Test]
        public void CreaturesAttackUnderStasis()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Enchantment("Players skip their untap steps."));
            var bear = game.Resolve(0, Bear, "CG");
            Assert.That(CanAttack(game, bear, At(1)), Is.False);
            var mox = game.Put(0, Artifact("Mox"));
            Effects(game).SetTapped(mox.InstanceId, true);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((CanAttack(game, bear, At(1)), mox.IsTapped), Is.EqualTo((true, true)));
        }

        [Test]
        public void EchoAsksForItsCostUnderStasis()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Enchantment("Players skip their untap steps."));
            var card = game.Resolve(0, Real("Karmic Guide"), "CCCWW");
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Graveyard), "Nobody can pay for it.");
        }

        // ------------------------------------------------------------ What counts, and for whom

        /// <summary>First strike is for the creatures that are there. Who may block them is a rule for all of yours in this turn (611.2c).</summary>
        [Test]
        public void LegionLoyalistsRuleAlsoCountsForThoseThatComeLater()
        {
            var game = new TestGame(2).Main();
            var loyalist = game.Put(0, Real("Legion Loyalist"));
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            Effects(game).CreateTokens(1, Named("Guard", 2, 2), 1, false);
            var guard = game.Named(1, "Guard").Single();
            var wall = game.Put(1, Named("Wall", 0, 4));
            game.Attack((loyalist, At(1)), (one, At(1)), (two, At(1)));
            game.ResolveStack();
            var later = game.Put(0, Bear);
            Assert.That((one.HasKeyword(Keyword.FirstStrike), later.HasKeyword(Keyword.FirstStrike)), Is.EqualTo((true, false)));
            Assert.That(ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(guard.InstanceId, one.InstanceId)), Is.Not.Null);
            Effects(game).PutIntoAttack(later.InstanceId, At(1));
            Assert.That((CanBlock(game, guard, one), CanBlock(game, wall, one), CanBlock(game, guard, later), CanBlock(game, wall, later)), Is.EqualTo((false, true, false, true)));
        }

        /// <summary>"They can't attack you this combat" is over with that combat.</summary>
        [Test]
        public void ChampionsOfMinasTirithAskForEachCombat()
        {
            var game = new TestGame(2).Main();
            game.Resolve(0, Real("Champions of Minas Tirith"), "WCCCCC");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bear = game.Put(1, Bear);
            game.Put(1, Forest);
            FillHand(game, 1, 1);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Champions of Minas Tirith: Pay {1}?"));
            game.Say("Don't pay");
            Assert.That(CanAttack(game, bear, At(0)), Is.False);
            game.AdvanceTo(TurnStep.PostcombatMain, 1);
            game.Resolve(1, Real("Relentless Assault"), "RRCC");
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            game.Say("Pay {1}");
            Assert.That(CanAttack(game, bear, At(0)), Is.True, "They have paid for this one.");
        }

        /// <summary>The copy is made of a spell that targets a permanent or a player. For any other one you draw a card.</summary>
        [Test]
        public void ShikoAndNarsetCopyWhatTargetsAPermanentOrPlayer()
        {
            foreach (var kind in new[] { "player", "permanent", "permanent that left", "spell", "card in a graveyard", "nothing" })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Shiko and Narset, Unified"));
                var (bear, old) = (game.Put(1, Bear), game.Put(0, Forest, ZoneType.Graveyard));
                var first = Play(game, 0, Instant("You gain 1 life."), "G");
                var hand = game.Player(0).Hand.Count;
                switch (kind)
                {
                    case "player": Play(game, 0, Real("Lightning Bolt"), "R", At(1)); break;
                    case "permanent": case "permanent that left": Play(game, 0, Real("Lightning Bolt"), "R", On(bear)); break;
                    case "spell": Play(game, 0, Real("Counterspell"), "UU", On(first)); break;
                    case "card in a graveyard": game.ResolveStack(); Play(game, 0, Real("Regrowth"), "CG", On(old)); break;
                    default: Play(game, 0, Instant("You gain 1 life."), "G"); break;
                }
                if (kind == "permanent that left") Effects(game).MoveCard(bear.InstanceId, ZoneType.Hand);
                var isCopied = kind == "player" || kind.StartsWith("permanent");
                var stack = game.State.Stack.Count;
                for (var i = 0; i < 2 && game.State.PendingChoice == null && game.State.Stack.Count >= stack; i++) game.Pass();
                Answer(game, "Keep");
                Assert.That(game.State.Stack.Any(i => i.IsCopy), Is.EqualTo(isCopied), kind);
                Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(isCopied ? 0 : 1), kind);
            }
        }

        /// <summary>It is the mana value of the spell that counts: Stomp costs {1}{R}, although Bonecrusher Giant costs {2}{R}.</summary>
        [Test]
        public void GlamdringLooksAtTheSpellAndNotAtTheCard()
        {
            foreach (var damage in new[] { 1, 2, 3 })
            {
                var game = new TestGame(2).Main();
                var fighter = game.Put(0, Named("Fighter", damage, 4));
                Equip(game, 0, Real("Glamdring"), fighter);
                EmptyHand(game, 0);
                game.Put(0, Two("Bonecrusher Giant"), ZoneType.Hand);
                Strike(game, fighter, 1);
                Assert.That(Question(game), Is.EqualTo(damage < 2 ? "" : "Glamdring: cast a spell without paying its mana cost? [Cast Stomp | Cast nothing]"), damage.ToString());
            }
        }

        /// <summary>A card with two faces can be cast with either one, if that is a permanent spell with the right mana value.</summary>
        [Test]
        public void InSearchOfGreatnessLooksAtTheSideThatIsCast()
        {
            foreach (var (greatest, offered) in new[] { (0, ""), (1, "Cast Sword of the Realms"), (2, ""), (3, "Cast Halvar, God of Battle") })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("In Search of Greatness"));
                game.Put(0, MockDecks.Card("Rock", greatest == 0 ? "" : "{" + greatest + "}", "Artifact", ""));
                GoTo(game, TurnStep.EndStep, 1);
                EmptyHand(game, 0);
                EmptyHand(game, 1);
                game.Put(0, Two("Halvar, God of Battle"), ZoneType.Hand);
                while (game.State.Step != TurnStep.Upkeep) game.Pass();
                game.ResolveStack();
                Assert.That(Question(game), offered.Length > 0 ? Does.EndWith("[" + offered + " | Cast nothing]") : Does.Contain("top"), greatest.ToString());
            }
        }

        // ------------------------------------------------------------ Questions that say what they are about

        /// <summary>What the first question says after the name of the card, without the answers.</summary>
        private static string WhatIsAsked(TestGame game, params string[] answers)
        {
            game.Notice();
            for (var i = 0; i < 20 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else if (game.Options.FirstOrDefault(o => answers.Any(o.Contains)) is string answer) game.Say(answer);
                else break;
            }
            var prompt = game.State.PendingChoice?.Prompt ?? "";
            return prompt.Substring(prompt.IndexOf(": ") + 2);
        }

        /// <summary>One creature attacks this player, and everything happens until somebody is asked something or the combat is over.</summary>
        private static void Strike(TestGame game, CardInstance attacker, int player)
        {
            attacker.SummoningSickness = false;
            game.Attack((attacker, At(player)));
            while (game.State.PendingChoice == null && game.State.Step.IsCombat())
            {
                if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId));
                else game.Pass();
            }
        }

        /// <summary>The spell that is cast has a mana value, and not the card: Stomp costs 2 energy, and Bonecrusher Giant 3.</summary>
        [Test]
        public void AmpedRaptorNamesWhatItCosts()
        {
            foreach (var energy in new[] { 2, 3 })
            {
                var game = new TestGame(2).Main();
                Effects(game).AddPlayerCounters(0, "energy", energy - 2);
                game.PutOnTop(0, Two("Bonecrusher Giant"));
                game.Resolve(0, Real("Amped Raptor"), "RC");
                game.ResolveStack();
                Assert.That(Question(game), Is.EqualTo($"Amped Raptor: cast {(energy == 2 ? "" : "Bonecrusher Giant for 3 energy or ")}Stomp for 2 energy? [Cast it | Don't cast it]"));
                game.Choose(0);
                Answer(game, "Stomp", "P1");
                Assert.That((game.Player(0).GetCounters("energy"), game.State.Stack.Single().Name), Is.EqualTo((energy - 2, "Stomp")));
            }
        }

        [Test]
        public void BismuthMindrenderNamesWhatItCosts()
        {
            var game = new TestGame(2).Main();
            var mind = game.Put(0, Real("Bismuth Mindrender"));
            game.PutOnTop(1, Two("Bonecrusher Giant"));
            Strike(game, mind, 1);
            Assert.That(Question(game), Is.EqualTo("Bismuth Mindrender: cast Bonecrusher Giant for 3 life or Stomp for 2 life? [Cast it | Don't cast it]"));
            var life = game.Player(0).Life;
            game.Choose(0);
            Answer(game, "Stomp", "P1");
            Assert.That((life - game.Player(0).Life, game.State.Stack.Single().Name), Is.EqualTo((2, "Stomp")));
        }

        /// <summary>"Copy it?" and "Draw that many cards?" do not say what they mean. These do.</summary>
        [Test]
        public void QuestionsNameSpellsAndNumbers()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Swarm Intelligence"));
            Play(game, 0, Real("Lightning Bolt"), "R", At(1));
            Assert.That(WhatIsAsked(game), Is.EqualTo("Copy Lightning Bolt?"));

            foreach (var power in new[] { 1, 2 })
            {
                game = new TestGame(2).Main();
                var selkie = game.Put(0, Real("Cold-Eyed Selkie"));
                Effects(game).AddCounters(selkie.InstanceId, "+1/+1", power - 1);
                Strike(game, selkie, 1);
                Assert.That(WhatIsAsked(game), Is.EqualTo(power == 1 ? "Draw 1 card?" : "Draw 2 cards?"));

                game = new TestGame(2).Main();
                game.Put(0, Real("Kresh the Bloodbraided"));
                Effects(game).Destroy(new[] { game.Put(1, Named("Ox", power, 4)).InstanceId });
                Assert.That(WhatIsAsked(game), Is.EqualTo($"Put {power} +1/+1 counter{(power == 1 ? "" : "s")} on Kresh the Bloodbraided?"));
            }

            game = new TestGame(2).Main();
            var goyf = game.Put(0, Real("Barrowgoyf"));
            game.Put(1, Bear, ZoneType.Graveyard);
            game.Put(1, Forest, ZoneType.Graveyard);
            Strike(game, goyf, 1);
            Assert.That(WhatIsAsked(game), Is.EqualTo("Mill 2 cards?"));

            game = new TestGame(2).Main();
            game.Put(0, Real("Cream of the Crop"));
            game.Resolve(0, Bear, "CG");
            Assert.That(WhatIsAsked(game), Is.EqualTo("Look at the top 2 cards of your library?"));

            game = new TestGame(2).Main();
            game.Resolve(0, Real("Pantlaza, Sun-Favored"), "CCRGW");
            Assert.That(WhatIsAsked(game), Is.EqualTo("Discover 4?"));

            game = new TestGame(2).Main();
            Play(game, 0, game.Put(0, Real("Rocco, Cabaretti Caterer"), ZoneType.Hand), "RGWCC", null, 2);
            Assert.That(WhatIsAsked(game), Is.EqualTo("Search your library for a creature card with mana value 2 or less, put it onto the battlefield, then shuffle?"));

            game = new TestGame(2).Main();
            var vessel = game.Put(0, Real("Eternity Vessel"));
            Effects(game).AddCounters(vessel.InstanceId, "charge", 35);
            game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            Assert.That(WhatIsAsked(game), Is.EqualTo("Have your life total become 35?"));

            game = new TestGame(2).Main();
            Strike(game, game.Put(0, Real("Hordewing Skaab")), 1);
            Assert.That(WhatIsAsked(game), Is.EqualTo("Draw 1 card and then discard as many?"));

            game = new TestGame(2).Main();
            game.Put(0, Bear, ZoneType.Hand);
            Strike(game, game.Put(0, Real("Broodcaller Scourge")), 1);
            Assert.That(WhatIsAsked(game), Is.EqualTo("Put a permanent card with mana value less than or equal to 5 from your hand onto the battlefield?"));
        }

        [Test]
        public void QuestionsNamePlayersAndPermanents()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Suture Priest"));
            Effects(game).CreateTokens(2, Named("Guard", 2, 2), 1, false);
            Assert.That(WhatIsAsked(game), Is.EqualTo("Have P2 lose 1 life?"));

            game = new TestGame().Main();
            var warden = game.Put(0, Real("Greenwarden of Murasa"));
            Effects(game).Destroy(new[] { warden.InstanceId });
            Assert.That(WhatIsAsked(game), Is.EqualTo("Exile Greenwarden of Murasa?"));

            game = new TestGame(2).Main();
            game.Put(1, Bear);
            game.Resolve(0, Real("Noxious Gearhulk"), "CCCCBB");
            Assert.That(WhatIsAsked(game), Is.EqualTo("Destroy Bear?"));

            game = new TestGame(2).Main();
            game.Put(1, Named("Cow", 1, 1));
            game.Put(1, Named("Ox", 4, 4));
            game.Resolve(0, Real("Angel of Serenity"), "CCCCWWW");
            Assert.That(WhatIsAsked(game, "Cow", "Ox"), Is.EqualTo("Exile Cow and Ox?"));

            game = new TestGame(2).Main();
            game.Resolve(0, Real("Mister Negative"), "CCCCCWB");
            Assert.That(WhatIsAsked(game), Is.EqualTo("Exchange life totals with P1?"));

            game = new TestGame(2).Main();
            var suited = game.Put(0, Bear);
            Equip(game, 0, Real("Assault Suit"), suited);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(WhatIsAsked(game), Is.EqualTo("Have P1 gain control of Bear until end of turn?"));

            foreach (var counters in new[] { 0, 3 })
            {
                game = new TestGame(2).Main();
                Effects(game).AddCounters(game.Put(0, Real("Gatewatch Beacon")).InstanceId, "loyalty", counters);
                game.Resolve(0, Walker("Teferi"), "GG");
                Assert.That(game.State.PendingChoice == null && game.State.Stack.Count == 0, Is.EqualTo(counters == 0));
                if (counters > 0) Assert.That(WhatIsAsked(game), Is.EqualTo("Move a loyalty counter from Gatewatch Beacon onto Teferi?"));
            }

            game = new TestGame(2).Main();
            game.Put(0, Real("Lucy MacLean, Positively Armed"));
            Effects(game).CreateTokens(1, Named("Guard", 2, 2), 1, false);
            Assert.That(WhatIsAsked(game), Is.EqualTo("Have P0 create a copy of Guard?"));

            game = new TestGame(2).Main();
            game.Put(0, Bear);
            game.Put(0, Real("Iroh, Tea Master"));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(WhatIsAsked(game, "Bear"), Is.EqualTo("Have P1 gain control of Bear?"));

            game = new TestGame(2).Main();
            game.Put(0, Real("Mana Echoes"));
            game.Resolve(0, Bear, "CG");
            Assert.That(WhatIsAsked(game), Is.EqualTo("Add an amount of {C} equal to the number of creatures you control that share a creature type with Bear?"));

            game = new TestGame(2).Main();
            var (holder, ox) = (game.Put(0, Bear), game.Put(0, Named("Ox", 4, 4)));
            Equip(game, 0, Real("Grappling Hook"), holder);
            game.Put(0, Two("Halvar, God of Battle"));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(WhatIsAsked(game, "Ox"), Is.EqualTo("Attach Grappling Hook to Ox?"));
            game.Choose(1);
            var guard = game.Put(1, Named("Guard", 2, 2));
            game.Attack((holder, At(1)));
            Assert.That(WhatIsAsked(game, "Guard"), Is.EqualTo("Have Guard block Bear this turn?"));

            game = new TestGame(2).Main();
            game.PutOnTop(1, Bear);
            var jace = game.Put(0, Real("Jace, the Mind Sculptor"));
            Effects(game).AddCounters(jace.InstanceId, "loyalty", 3);
            game.Use(0, jace, "+2", At(1));
            Assert.That(WhatIsAsked(game), Is.EqualTo("Put Bear on the bottom of P1's library?"));

            game = new TestGame(2).Main();
            Play(game, 0, Bear, "CG");
            game.Resolve(0, Real("Subtlety"), "CCUU");
            Assert.That(WhatIsAsked(game, "Bear"), Is.EqualTo("Where in your library does Bear go?"));

            game = new TestGame(2).Main();
            var ravager = game.Put(0, Real("Arcbound Ravager"));
            Effects(game).AddCounters(ravager.InstanceId, "+1/+1", 2);
            game.Put(0, ArtifactCreature("Golem", 2, 2));
            Effects(game).Destroy(new[] { ravager.InstanceId });
            Assert.That(WhatIsAsked(game), Is.EqualTo("Put Arcbound Ravager's +1/+1 counters on Golem?"));
        }

        [Test]
        public void QuestionsNameWhatComesBackAndWhatIsCopied()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Bear, ZoneType.Graveyard);
            Strike(game, game.Put(0, Real("Venerable Warsinger")), 1);
            Assert.That(WhatIsAsked(game), Is.EqualTo("Return Bear to the battlefield?"));

            game = new TestGame(2).Main();
            game.Put(0, Real("Puca's Covenant"));
            game.Put(0, Named("Cow", 1, 1), ZoneType.Graveyard);
            var marked = game.Put(0, Bear);
            Effects(game).AddCounters(marked.InstanceId, "+1/+1", 1);
            Effects(game).Destroy(new[] { marked.InstanceId });
            Assert.That(WhatIsAsked(game, "Cow"), Is.EqualTo("Return Cow to your hand?"));

            game = new TestGame(2).Main();
            game.Put(0, Real("Aboleth Spawn"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Real("Elvish Visionary"), "GC");
            Assert.That(WhatIsAsked(game), Is.EqualTo("Copy Elvish Visionary's ability?"));

            game = new TestGame(2).Main();
            Play(game, 0, Real("Lightning Bolt"), "R", At(1));
            game.Resolve(0, Two("Hydroelectric Specimen"), "CCU");
            Assert.That(WhatIsAsked(game), Is.EqualTo("Change the target of Lightning Bolt to Hydroelectric Specimen?"));

            game = new TestGame(2).Main();
            var kefnet = game.Put(0, Real("God-Eternal Kefnet"));
            Effects(game).Destroy(new[] { kefnet.InstanceId });
            Assert.That(WhatIsAsked(game), Is.EqualTo("Put God-Eternal Kefnet into its owner's library third from the top?"));

            game = new TestGame(2).Main();
            game.Put(1, Bear);
            game.Put(0, Real("Puca's Mischief"));
            GoTo(game, TurnStep.EndStep, 1);
            EmptyHand(game, 1);
            while (game.State.Step != TurnStep.Upkeep) game.Pass();
            Assert.That(WhatIsAsked(game), Is.EqualTo("Exchange control of Puca's Mischief and Bear?"));

            game = new TestGame(2).Main();
            game.Put(1, Named("Ox", 4, 4));
            game.Attack((game.Put(0, Real("Combustion Man")), At(1)));
            Assert.That(WhatIsAsked(game, "Ox"), Is.EqualTo("Take 4 damage, or let Ox be destroyed?"));
        }

        // ------------------------------------------------------------ Sources of damage that are gone, and creatures that attacked together

        /// <summary>113.7a: what has left the battlefield counts as it was when it left. That also says whose source of damage it was.</summary>
        [Test]
        public void DamageBelongsToWhoeverControlledItsSourceLast()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Niv-Mizzet, Visionary"));
            game.Put(1, Real("Niv-Mizzet, Visionary"));
            var fanatic = game.Put(1, Creature(1, 1, "Sacrifice this creature: It deals 1 damage to any target."));
            Take(game, 0, fanatic);
            var (own, theirs) = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            game.Use(0, fanatic, "1 damage", At(2));
            Finish(game);
            Assert.That((fanatic.Zone, game.Player(2).Life), Is.EqualTo((ZoneType.Graveyard, 39)));
            Assert.That((game.Player(0).Hand.Count - own, game.Player(1).Hand.Count - theirs), Is.EqualTo((1, 0)), "It was P0's creature when it was sacrificed.");
        }

        /// <summary>The ruling of Archfiend of Spite: "If the source is no longer in the zone it was in as it dealt damage, the source's last known information is used to determine who controlled it."</summary>
        [TestCase("Phyrexian Obliterator")]
        [TestCase("Archfiend of Spite")]
        public void WhoeverControlledTheSourceLastPays(string name)
        {
            var game = new TestGame(3).Main();
            var fiend = game.Put(1, Real(name));
            var thief = game.Put(2, Named("Thief", 1, 1));
            for (var i = 0; i < 2; i++)
            {
                game.Put(0, Forest);
                game.Put(2, Forest);
            }
            Take(game, 0, thief);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            // Archfiend of Spite flies, so it blocks and is not blocked.
            game.Fight(thief, At(1), fiend);
            for (var i = 0; i < 20 && game.State.PendingChoice == null; i++) game.Pass();
            Assert.That((thief.Zone, game.State.PendingChoice.PlayerId), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void ACreatureThatIsGoneDoesNotTriggerForItsOwnDamage()
        {
            foreach (var isGone in new[] { false, true })
            {
                var game = new TestGame(2).Main();
                var guests = game.Put(0, Real("Olivia's Attendants"));
                game.GiveMana(0, "CCR");
                game.Use(0, guests, "1 damage", At(1));
                if (isGone)
                {
                    Effects(game).Destroy(new[] { guests.InstanceId });
                    game.Notice();
                }
                Finish(game);
                Assert.That((game.Player(1).Life, Tokens(game, 0, "Blood")), Is.EqualTo((39, isGone ? 0 : 1)));
            }
        }

        /// <summary>"A Spider you controlled": when it dealt the damage, whoever has it now and whatever became of it.</summary>
        [Test]
        public void ShelobRemembersWhoseSpiderDealtTheDamage()
        {
            foreach (var isMine in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Shelob, Child of Ungoliant"));
                var spider = game.Put(1, Named("Spinner", 1, 1, "Spider"));
                var victim = game.Put(1, Named("Victim", 0, 4));
                if (isMine) Take(game, 0, spider);
                Effects(game).DealDamage(new[] { (spider.InstanceId, On(victim), 1) });
                game.Notice();
                Effects(game).MoveCards(new[] { spider.InstanceId }, ZoneType.Hand);
                Kill(game, victim);
                Assert.That(Tokens(game, 0, "Victim"), Is.EqualTo(isMine ? 1 : 0));
            }
        }

        /// <summary>400.7: a creature that left and came back is another one, and has not dealt any damage.</summary>
        [Test]
        public void ACreatureThatCameBackHasDealtNoDamage()
        {
            foreach (var isBack in new[] { false, true })
            {
                var game = new TestGame(2).Main();
                var ooze = game.Put(0, Real("Predator Ooze"));
                var wolverine = game.Put(0, Real("Wolverine, Best There Is"));
                var victim = game.Put(1, Named("Victim", 0, 9));
                Effects(game).DealDamage(new[] { (ooze.InstanceId, On(victim), 1), (wolverine.InstanceId, On(victim), 1) });
                game.Notice();
                if (isBack)
                {
                    Flicker(game, ooze);
                    Flicker(game, wolverine);
                }
                Kill(game, victim);
                Assert.That(Counters(ooze), Is.EqualTo(isBack ? 0 : 1));
                GoTo(game, TurnStep.Cleanup, 0);
                Assert.That(Counters(wolverine), Is.EqualTo(isBack ? 0 : 1));
            }
        }

        [Test]
        public void BarrowBladeOnlyMeansTheCreatureThatBlocked()
        {
            foreach (var isBack in new[] { false, true })
            {
                var game = new TestGame(2).Main();
                var bearer = game.Put(0, Named("Bearer", 2, 2));
                Equip(game, 0, Real("Barrow-Blade"), bearer);
                var bird = game.Put(1, Creature(1, 5, "Flying"));
                game.Fight(bearer, At(1), bird);
                Assert.That(game.State.Stack.Count, Is.EqualTo(1));
                if (isBack) game.Resolve(0, Blink, "W", On(bird));
                Finish(game);
                Assert.That(bird.HasKeyword(Keyword.Flying), Is.EqualTo(isBack), "What has come back never blocked.");
            }
        }

        [Test]
        public void JinSakaiLooksForOtherCreatures()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Jin Sakai, Ghost of Tsushima"));
            var (lone, later) = (game.Put(0, Bear), game.Put(0, Named("Later", 3, 3)));
            game.Attack((lone, At(1)));
            game.Say("double strike");
            Effects(game).RemoveFromCombat(lone.InstanceId);
            Effects(game).PutIntoAttack(later.InstanceId, At(1));
            Finish(game);
            Assert.That(lone.HasKeyword(Keyword.DoubleStrike), Is.False, "Another creature attacks that player now.");
        }

        /// <summary>"Those creatures" are the ones that attacked, also when they have left combat, and not what joins the attack.</summary>
        [Test]
        public void ThoseCreaturesAreTheOnesThatAttacked()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Champions from Beyond"));
            var eight = Enumerable.Range(0, 8).Select(_ => game.Put(0, Bear)).ToList();
            game.Attack(eight.Select(c => (c, At(1))).ToArray());
            var later = game.Put(0, Named("Later", 1, 1));
            Effects(game).PutIntoAttack(later.InstanceId, At(1));
            Effects(game).RemoveFromCombat(eight[0].InstanceId);
            Finish(game);
            Assert.That((Stats(eight[0]), Stats(eight[7]), Stats(later)), Is.EqualTo(((6, 6), (6, 6), (1, 1))));

            game = new TestGame(3).Main();
            game.Put(2, Real("Frontier Warmonger"));
            var (one, other) = (game.Put(0, Bear), game.Put(0, Bear));
            later = game.Put(0, Named("Later", 1, 1));
            game.Attack((one, At(1)), (other, At(2)));
            Effects(game).PutIntoAttack(later.InstanceId, At(1));
            Finish(game);
            Assert.That((one.HasKeyword(Keyword.Menace), other.HasKeyword(Keyword.Menace), later.HasKeyword(Keyword.Menace)), Is.EqualTo((true, false, false)), "Only P1 is an opponent of P2 who was attacked.");
        }

        [Test]
        public void VarinaCountsTheZombiesThatAttacked()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Varina, Lich Queen"));
            var (one, other) = (game.Put(0, Named("One", 2, 2, "Zombie")), game.Put(0, Named("Other", 2, 2, "Zombie")));
            game.Attack((one, At(1)), (other, At(1)));
            Effects(game).MoveCards(new[] { one.InstanceId }, ZoneType.Hand);
            var life = game.Player(0).Life;
            Finish(game);
            Assert.That(game.Player(0).Life - life, Is.EqualTo(2));
        }

        [Test]
        public void TinderWallHurtsOnlyWhatItBlocksNow()
        {
            var game = new TestGame(2).Main();
            var wall = game.Put(1, Real("Tinder Wall"));
            var attacker = game.Put(0, Named("Attacker", 1, 4));
            game.Fight(attacker, At(1), wall);
            Assert.That(CanTarget(game, wall, attacker), Is.True);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Assert.That(CanTarget(game, wall, attacker), Is.False);
            game.Resolve(0, Real("Relentless Assault"), "CCRR");
            GoTo(game, TurnStep.DeclareAttackers, 0);
            game.Fight(attacker, At(1));
            Assert.That((IsAttacking(game, attacker), CanTarget(game, wall, attacker)), Is.EqualTo((true, false)), "It did not block this time.");

            // It is sacrificed to pay for the ability, and still hurts what it was blocking.
            game = new TestGame(2).Main();
            wall = game.Put(1, Real("Tinder Wall"));
            attacker = game.Put(0, Named("Attacker", 1, 2));
            game.Fight(attacker, At(1), wall);
            HandOver(game, 1);
            game.GiveMana(1, "R");
            game.Use(1, wall, "2 damage", On(attacker));
            Finish(game);
            Assert.That((wall.Zone, attacker.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        private static bool CanTarget(TestGame game, CardInstance wall, CardInstance attacker)
        {
            var spec = wall.Effective.Activated.First(a => a.Text.Contains("2 damage")).Modes[0].Targets[0];
            return spec.Cards.Matches(attacker, new EffectContext(game.State, wall, wall.ControllerId));
        }

        [Test]
        public void AuroraPhoenixAlsoSeesCascadeThatIsGiven()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Maelstrom Nexus"));
            var phoenix = game.Put(0, Real("Aurora Phoenix"), ZoneType.Graveyard);
            game.Cast(0, Bear, "CG");
            Finish(game);
            Assert.That(phoenix.Zone, Is.EqualTo(ZoneType.Hand), "The first spell of each turn has cascade.");
            Effects(game).MoveCards(new[] { phoenix.InstanceId }, ZoneType.Graveyard);
            game.Cast(0, Bear, "CG");
            Finish(game);
            Assert.That(phoenix.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        /// <summary>Combat damage is what attacking and blocking creatures deal by themselves. All other damage is noncombat damage, also that of an attacking creature.</summary>
        [TestCase("Niv-Mizzet, Visionary")]
        [TestCase("Chandra's Incinerator")]
        [TestCase("Virtue of Courage")]
        [TestCase("Fear of Burning Alive")]
        [TestCase("Taii Wakeen, Perfect Shot")]
        public void CombatDamageIsNotNoncombatDamage(string name)
        {
            foreach (var isCombat in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                foreach (var type in new[] { "Land", "Instant", "Sorcery", "Artifact" }) game.Put(0, MockDecks.Card("Old " + type, "{1}", type, ""), ZoneType.Graveyard);
                var card = game.Put(0, name == "Virtue of Courage" ? Two(name) : Real(name));
                var bear = game.Put(0, Named("Biter", 2, 2));
                // Two damage is also exactly what it takes to kill it.
                var victim = game.Put(1, Named("Victim", 0, 2));
                GoTo(game, TurnStep.PrecombatMain, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
                var hand = game.Player(0).Hand.Count;
                game.Attack((bear, At(1)));
                if (!isCombat)
                {
                    Effects(game).DealDamage(new[] { (bear.InstanceId, name == "Taii Wakeen, Perfect Shot" ? On(victim) : At(1), 2) });
                    game.Notice();
                    Assert.That(game.State.Stack.Count + (game.State.PendingChoice == null ? 0 : 1), Is.GreaterThan(0), "An attacking creature can deal other damage, too.");
                    continue;
                }
                var triggered = false;
                for (var i = 0; i < 20 && game.State.Step != TurnStep.PostcombatMain; i++)
                {
                    if (game.State.Decision == DecisionType.DeclareBlockers)
                    {
                        game.Submit(name == "Taii Wakeen, Perfect Shot" ? new DeclareBlockers(1, new BlockDeclaration(victim.InstanceId, bear.InstanceId)) : new DeclareBlockers(1));
                        continue;
                    }
                    triggered |= game.State.Stack.Count > 0 || game.State.PendingChoice != null;
                    if (game.State.PendingChoice != null) game.Choose(0);
                    else game.Pass();
                }
                Assert.That((triggered, game.State.Step, game.Player(0).Hand.Count - hand), Is.EqualTo((false, TurnStep.PostcombatMain, 0)));
                Assert.That(name == "Taii Wakeen, Perfect Shot" ? victim.Zone == ZoneType.Graveyard : game.Player(1).Life == 38, Is.True, "The damage was dealt.");
                Assert.That(card.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
        }
    }
}

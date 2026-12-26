using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Copies of cards that have two sets of characteristics: double-faced cards (707.8 and 712), flip cards (710), Rooms (709.5) and preparation cards (723).
    /// </summary>
    public sealed class CopiedFacesTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static GameTarget On(CardInstance card) => GameTarget.Card(card.InstanceId);
        private static CardInstance Token(TestGame game, int player = 0) => game.Player(player).Battlefield.Single(c => c.IsToken);

        private static CardDefinition Wolf => TestCards.TwoFaced("transform", MockDecks.Creature("Villager", "{1}{G}", "Human", 1, 1, "{G}: Transform this creature."),
            MockDecks.Card("Howler", "", "Legendary Creature — Werewolf", "Trample\n{G}: Transform this creature.", 4, 4));

        private static CardDefinition Rat => TestCards.TwoFaced("flip", MockDecks.Creature("Robber", "{1}{B}", "Rat", 2, 1, "{B}: Flip this creature."),
            MockDecks.Creature("Desecrator", "{1}{B}", "Rat Wizard", 4, 2, "Menace"));

        private static void Turn(TestGame game, CardInstance card, string mana = "G", string what = "Transform")
        {
            game.GiveMana(card.ControllerId, mana);
            game.Use(card.ControllerId, card, what);
            game.ResolveStack();
        }

        /// <summary>Answers the question of the legend rule.</summary>
        private static void Keep(TestGame game, CardInstance card)
        {
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.LegendRule));
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == card.InstanceId));
        }

        private static CardInstance CopyWithKiki(TestGame game, CardInstance original)
        {
            var kiki = game.Put(0, Real("Kiki-Jiki, Mirror Breaker"));
            game.Use(0, kiki, "Create a token", On(original));
            game.ResolveStack();
            return Token(game);
        }

        // ---------------------------------------------------------------- Double-faced cards

        [Test]
        public void ATokenWithAnExceptionHasBothFacesAndTheExceptionOnEach()
        {
            var game = new TestGame().Main();
            var token = CopyWithKiki(game, game.Put(0, Wolf));
            Assert.That((token.Name, token.Power, token.HasKeyword(Keyword.Haste)), Is.EqualTo(("Villager", 1, true)));
            Turn(game, token);
            Assert.That((token.Name, token.Power, token.HasKeyword(Keyword.Trample), token.HasKeyword(Keyword.Haste)), Is.EqualTo(("Howler", 4, true, true)));
            Assert.That(token.ManaValue, Is.EqualTo(2), "The back has the mana value of the front (202.3b).");
            Turn(game, token);
            Assert.That(token.Name, Is.EqualTo("Villager"));
        }

        [Test]
        public void ATokenEntersWithTheFaceUpThatTheOriginalHas()
        {
            var game = new TestGame().Main();
            var wolf = game.Put(0, Wolf);
            Turn(game, wolf);
            game.Resolve(0, Real("Quasiduplicate"), "UUUU", On(wolf));
            Assert.That((Token(game).CurrentFaceIndex, Token(game).Name, Token(game).ManaValue), Is.EqualTo((1, "Howler", 2)));
            Keep(game, Token(game));
            Turn(game, Token(game));
            Assert.That(Token(game).Name, Is.EqualTo("Villager"));
        }

        /// <summary>The front of a werewolf is not legendary here, but its back is, and Helm of the Host makes tokens that are not.</summary>
        [Test]
        public void TheExceptionThatItIsNotLegendaryCountsForTheOtherFaceToo()
        {
            var game = new TestGame().Main();
            var wolf = game.Put(0, Wolf);
            var helm = game.Put(0, Real("Helm of the Host"));
            game.GiveMana(0, "CCCCC");
            game.Use(0, helm, "Equip", On(wolf));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            var token = Token(game);
            Turn(game, token);
            Turn(game, wolf);
            Assert.That((token.Name, wolf.Name, token.Effective.HasType("Legendary"), wolf.Effective.HasType("Legendary")), Is.EqualTo(("Howler", "Howler", false, true)));
        }

        [Test]
        public void ACopyThatIsNoDoubleFacedCardCannotTransform()
        {
            var game = new TestGame().Main();
            Turn(game, game.Put(0, Wolf));
            game.Resolve(0, Real("Clone"), "CCCU");
            game.Say("Copy Howler");
            var clone = game.Player(0).Battlefield.Last();
            Keep(game, clone);
            Assert.That((clone.Name, clone.ManaValue), Is.EqualTo(("Howler", 0)), "A copy of a back has a mana value of 0 (202.3b).");
            Turn(game, clone);
            Assert.That(clone.Name, Is.EqualTo("Howler"));

            // Neither can a token that copies the Clone, with or without an exception.
            var helm = game.Put(0, Real("Helm of the Host"));
            game.GiveMana(0, "CCCCC");
            game.Use(0, helm, "Equip", On(clone));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            var token = Token(game);
            Turn(game, token);
            Assert.That((token.Name, token.ManaValue), Is.EqualTo(("Howler", 0)));
        }

        [Test]
        public void ADoubleFacedCardThatIsACopyMakesATokenThatStaysThatCopy()
        {
            var game = new TestGame().Main();
            var wolf = game.Put(0, Wolf);
            var bear = game.Put(0, TestGame.Bear);
            ((IGameEffects)game.Engine).BecomeCopy(wolf.InstanceId, bear.Face);
            game.Resolve(0, Real("Quasiduplicate"), "UUUU", On(wolf));
            var token = Token(game);
            foreach (var card in new[] { wolf, token })
            {
                ((IGameEffects)game.Engine).Transform(card.InstanceId);
                Assert.That((card.Name, card.TimesTurnedOver), Is.EqualTo(("Bear", 1)), "It turns over, and goes on being a copy of Bear (701.27c).");
            }
        }

        [Test]
        public void ACopyOfADoubleFacedSpellBecomesATokenWithBothFaces()
        {
            var game = new TestGame().Main();
            var front = MockDecks.Card("Captain", "{1}{G}", "Legendary Creature — Human", "{G}: Transform this creature.", 1, 1);
            var spell = game.Cast(0, TestCards.TwoFaced("transform", front, MockDecks.Card("Beast", "", "Legendary Creature — Werewolf", "", 5, 5)), "GC");
            game.Resolve(0, Real("Double Major"), "GU", On(spell));
            game.ResolveStack();
            var token = Token(game);
            Turn(game, token);
            Assert.That((token.Name, token.Power, token.Effective.HasType("Legendary"), token.ManaValue), Is.EqualTo(("Beast", 5, false, 2)));
            Turn(game, spell);
            Assert.That((spell.Name, spell.Effective.HasType("Legendary")), Is.EqualTo(("Beast", true)));
            Assert.That(game.State.PendingChoice, Is.Null, "Only one of them is legendary.");
        }

        // ---------------------------------------------------------------- Flip cards

        [Test]
        public void ACopyOfAFlippedCardIsNotFlippedAndCanFlipForItself()
        {
            var game = new TestGame().Main();
            var rat = game.Put(1, Rat);
            game.GiveMana(1, "B");
            game.Pass();
            game.Use(1, rat, "Flip");
            game.ResolveStack();
            Assert.That((rat.Name, rat.IsFlipped, rat.ManaValue), Is.EqualTo(("Desecrator", true, 2)));

            game.Main(0).Resolve(0, Real("Clone"), "CCCU");
            game.Say("Copy Desecrator");
            var clone = game.Player(0).Battlefield.Single();
            Assert.That((clone.Name, clone.Power, clone.HasKeyword(Keyword.Menace)), Is.EqualTo(("Robber", 2, false)));
            Turn(game, clone, "B", "Flip");
            Assert.That((clone.Name, clone.Power, clone.HasKeyword(Keyword.Menace)), Is.EqualTo(("Desecrator", 4, true)));
        }

        [Test]
        public void ATokenCopyOfAFlippedCardCanFlipWithItsException()
        {
            var game = new TestGame().Main();
            var rat = game.Put(0, Rat);
            Turn(game, rat, "B", "Flip");
            var token = CopyWithKiki(game, rat);
            Assert.That((token.Name, token.HasKeyword(Keyword.Haste)), Is.EqualTo(("Robber", true)));
            Turn(game, token, "B", "Flip");
            Assert.That((token.Name, token.HasKeyword(Keyword.Haste)), Is.EqualTo(("Desecrator", true)));
        }

        /// <summary>Being flipped belongs to the permanent and not to what it copies (110.5c and 707.3).</summary>
        [Test]
        public void AFlippedPermanentStaysFlippedAndShowsThatHalfOfTheNextFlipCardThatItCopies()
        {
            var game = new TestGame().Main();
            var rat = game.Put(0, Rat);
            var mirror = game.Put(0, Real("Mirage Mirror"));
            void Copy()
            {
                game.GiveMana(0, "CC");
                game.Use(0, mirror, "becomes a copy", On(rat));
                game.ResolveStack();
            }
            Copy();
            Assert.That(mirror.Name, Is.EqualTo("Robber"));
            Turn(game, mirror, "B", "Flip");
            Assert.That((mirror.Name, rat.Name), Is.EqualTo(("Desecrator", "Robber")));
            game.Main(1);
            Assert.That((mirror.Name, mirror.IsFlipped), Is.EqualTo(("Mirage Mirror", true)));
            game.Main(0);
            Copy();
            Assert.That((mirror.Name, rat.Name), Is.EqualTo(("Desecrator", "Robber")));
            game.Engine.MoveCard(mirror, ZoneType.Hand);
            Assert.That(mirror.IsFlipped, Is.False);
        }

        // ---------------------------------------------------------------- Rooms

        /// <summary>A Room with both doors unlocked. Its abilities are done.</summary>
        private static CardInstance PutOpenRoom(TestGame game)
        {
            game.Resolve(0, Two("Bottomless Pool"), "U");
            game.ResolveStack();
            var room = game.Player(0).Battlefield.Single(c => c.IsRoom);
            game.GiveMana(0, "UCCCC");
            game.Use(0, room, "Unlock Locker Room");
            game.ResolveStack();
            Assert.That((room.Name, room.ManaValue), Is.EqualTo(("Bottomless Pool // Locker Room", 6)));
            return room;
        }

        [Test]
        public void ATokenCopyOfARoomHasBothDoorsLockedAndEitherCanBeUnlocked()
        {
            var game = new TestGame().Main();
            var room = PutOpenRoom(game);
            var yenna = game.Put(0, Real("Yenna, Redtooth Regent"));
            var bear = game.Put(1, TestGame.Bear);
            game.GiveMana(0, "CC");
            game.Use(0, yenna, "Choose target enchantment", On(room));
            game.ResolveStack();
            var token = Token(game);
            Assert.That((token.Name, token.ManaValue, token.IsRoom, token.Effective.HasType("Room")), Is.EqualTo(("Bottomless Pool // Locker Room (locked)", 0, true, true)));
            Assert.That(token.Names, Is.Empty);
            Assert.That(token.Effective.Triggers, Is.Empty, "Nothing behind a locked door exists (709.5).");
            Assert.That(room.ManaValue, Is.EqualTo(6));

            game.GiveMana(0, "U");
            game.Use(0, token, "Unlock Bottomless Pool");
            game.ResolveStack("Bear");
            Assert.That((token.Name, token.ManaValue, bear.Zone), Is.EqualTo(("Bottomless Pool", 1, ZoneType.Hand)));
            game.GiveMana(0, "UCCCC");
            game.Use(0, token, "Unlock Locker Room");
            game.ResolveStack();
            Assert.That((token.Name, token.ManaValue), Is.EqualTo(("Bottomless Pool // Locker Room", 6)));
        }

        [Test]
        public void ACardThatEntersAsACopyOfARoomHasItsDoorsAndKeepsTheException()
        {
            var game = new TestGame().Main();
            PutOpenRoom(game);
            game.Resolve(0, Real("Estrid's Invocation"), "CCU");
            game.Say("Copy Bottomless Pool // Locker Room");
            var copy = game.Player(0).Battlefield.Last();
            Assert.That((copy.Name, copy.ManaValue, copy.IsRoom), Is.EqualTo(("Bottomless Pool // Locker Room (locked)", 0, true)));
            Assert.That(copy.Effective.Triggers.Single().Text, Does.Contain("upkeep"));

            game.GiveMana(0, "UCCCC");
            game.Use(0, copy, "Unlock Locker Room");
            game.ResolveStack();
            Assert.That((copy.Name, copy.ManaValue, copy.Effective.Triggers.Count), Is.EqualTo(("Locker Room", 5, 2)));
            game.GiveMana(0, "U");
            game.Use(0, copy, "Unlock Bottomless Pool");
            game.ResolveStack();
            Assert.That((copy.Name, copy.Effective.Triggers.Count), Is.EqualTo(("Bottomless Pool // Locker Room", 3)));
        }

        /// <summary>Unlocked is a designation of the permanent, and not something that is copied (709.5c).</summary>
        [Test]
        public void APermanentKeepsItsUnlockedDoorsWhileItIsSomethingElse()
        {
            var game = new TestGame().Main();
            var room = PutOpenRoom(game);
            var mirror = game.Put(0, Real("Mirage Mirror"));
            void Copy()
            {
                game.GiveMana(0, "CC");
                game.Use(0, mirror, "becomes a copy", On(room));
                game.ResolveStack();
            }
            Copy();
            Assert.That((mirror.Name, mirror.IsRoom), Is.EqualTo(("Bottomless Pool // Locker Room (locked)", true)));
            game.GiveMana(0, "UCCCC");
            game.Use(0, mirror, "Unlock Locker Room");
            game.ResolveStack();
            Assert.That(mirror.Name, Is.EqualTo("Locker Room"));
            game.Main(1);
            Assert.That((mirror.Name, mirror.IsRoom), Is.EqualTo(("Mirage Mirror", false)));
            game.Main(0);
            Copy();
            Assert.That(mirror.Name, Is.EqualTo("Locker Room"));
        }

        /// <summary>"The token it becomes will enter with the appropriate door unlocked." (ruling)</summary>
        [Test]
        public void ACopyOfARoomSpellEntersWithTheSameDoorUnlocked()
        {
            var game = new TestGame().Main();
            var engine = game.Put(0, Real("Lithoform Engine"));
            var (one, two) = (game.Put(1, TestGame.Bear), game.Put(1, MockDecks.Creature("Ox", "{W}", "Ox", 2, 4)));
            var spell = game.Cast(0, Two("Bottomless Pool"), "U");
            game.GiveMana(0, "CCCC");
            game.Use(0, engine, "Copy target permanent spell", On(spell));
            game.ResolveStack("Bear", "Ox");
            var token = Token(game);
            Assert.That((token.Name, token.ManaValue, spell.Name), Is.EqualTo(("Bottomless Pool", 1, "Bottomless Pool")));
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));
        }

        // ---------------------------------------------------------------- Preparation cards

        [Test]
        public void ACopyOfAPreparationCardCanBePreparedToo()
        {
            var game = new TestGame().Main();
            game.Put(0, Two("Goblin Glasswright"));
            game.Resolve(0, Real("Clone"), "CCCU");
            game.Say("Copy Goblin Glasswright");
            var clone = game.Player(0).Battlefield.Last();
            Assert.That((clone.IsPrepared, game.Player(0).Exile.Single().Name), Is.EqualTo((true, "Craft with Pride")));
            var token = CopyWithKiki(game, clone);
            Assert.That((token.IsPrepared, game.Player(0).Exile.Count), Is.EqualTo((true, 2)));
        }

        /// <summary>"As a permanent with a prepare spell ... phases in prepared, its controller creates a copy" (723.3c).</summary>
        [Test]
        public void ThePreparedCopyIsBackWhenItsCreaturePhasesIn()
        {
            var game = new TestGame().Main();
            var goblin = game.Resolve(0, Two("Goblin Glasswright"), "RC");
            game.ResolveStack();
            ((IGameEffects)game.Engine).PhaseOut(new[] { goblin.InstanceId });
            game.Notice();
            Assert.That(game.Player(0).Exile, Is.Empty);
            game.Main(0);
            Assert.That((goblin.Zone, goblin.IsPrepared), Is.EqualTo((ZoneType.Battlefield, true)));
            var copy = game.Player(0).Exile.Single();
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, copy.InstanceId, faceIndex: 1));
            Assert.That(goblin.IsPrepared, Is.False);
        }

        // ---------------------------------------------------------------- Merged permanents

        private static CardInstance Mutate(TestGame game, CardInstance onto, string answer)
        {
            var card = game.Put(0, Real("Gemrazer"), ZoneType.Hand);
            game.GiveMana(0, "CGG");
            game.Submit(new CastSpell(0, card.InstanceId, card.PlayableFaces.Last(), new[] { On(onto) }));
            game.ResolveStack(answer);
            return card;
        }

        /// <summary>"Transforming or converting that permanent causes each of those double-faced components to turn so that its other face is up" (731.2i).</summary>
        [Test]
        public void AMergedCreatureTurnsOverTheDoubleFacedCardInIt()
        {
            var game = new TestGame().Main();
            var wolf = game.Put(0, Wolf);
            Turn(game, wolf);
            Mutate(game, wolf, "Gemrazer on top");
            Assert.That((wolf.Name, wolf.Effective.Activated.Count), Is.EqualTo(("Gemrazer", 1)));
            Turn(game, wolf);
            Assert.That((wolf.Name, wolf.HasKeyword(Keyword.Trample), wolf.CurrentFaceIndex), Is.EqualTo(("Gemrazer", true, 0)), "Trample is Gemrazer's own.");
            Assert.That(wolf.Face.OracleText, Does.Not.Contain("Howler").And.EndsWith("{G}: Transform this creature."));

            var under = game.Put(0, Wolf);
            Turn(game, under);
            Mutate(game, under, "Howler on top");
            Assert.That((under.Name, under.Power, under.HasKeyword(Keyword.Reach)), Is.EqualTo(("Howler", 4, true)));
            Turn(game, under);
            Assert.That((under.Name, under.Power, under.HasKeyword(Keyword.Reach)), Is.EqualTo(("Villager", 1, true)));
        }

        [Test]
        public void ATokenCopyOfAMergedCreatureIsNotDoubleFaced()
        {
            var game = new TestGame().Main();
            var wolf = game.Put(0, Wolf);
            Turn(game, wolf);
            Mutate(game, wolf, "Gemrazer on top");
            var token = CopyWithKiki(game, wolf);
            Turn(game, token);
            Assert.That((token.Name, token.HasKeyword(Keyword.Haste), token.TimesTurnedOver), Is.EqualTo(("Gemrazer", true, 0)));
        }

        /// <summary>731.2j and 731.2h.</summary>
        [Test]
        public void AMergedCreatureWithADoubleFacedCardIsNotTurnedFaceDownAndOneWithAFlipCardIsFlipped()
        {
            var game = new TestGame().Main();
            var (wolf, rat) = (game.Put(0, Wolf), game.Put(0, Rat));
            Turn(game, wolf);
            Mutate(game, wolf, "Gemrazer on top");
            Mutate(game, rat, "Robber on top");
            ((IGameEffects)game.Engine).TurnFaceDown(wolf.InstanceId);
            Assert.That(wolf.IsFaceDown, Is.False);
            Turn(game, rat, "B", "Flip");
            Assert.That((rat.Name, rat.Power, rat.HasKeyword(Keyword.Menace), rat.HasKeyword(Keyword.Reach)), Is.EqualTo(("Desecrator", 4, true, true)));
        }

        // ---------------------------------------------------------------- Bestow, colors of a copied spell, and pictures

        /// <summary>That it was cast bestowed is not copied, so the copy is a creature (702.103b and 707.2).</summary>
        [Test]
        public void ACopyOfABestowedAuraIsACreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var eidolon = game.Put(0, Real("Eidolon of Countless Battles"), ZoneType.Hand);
            game.GiveMana(0, "CCWW");
            game.Submit(new CastSpell(0, eidolon.InstanceId, eidolon.PlayableFaces.Last(), new[] { On(bear) }));
            game.ResolveStack();
            Assert.That((eidolon.IsCreature, eidolon.IsAura, eidolon.AttachedToId, bear.Power), Is.EqualTo((false, true, (int?)bear.InstanceId, 4)));

            game.Resolve(0, Real("Estrid's Invocation"), "CCU");
            game.Say("Copy Eidolon of Countless Battles");
            var copy = game.Player(0).Battlefield.Last();
            Assert.That((copy.Name, copy.IsCreature, copy.IsAura, copy.AttachedToId), Is.EqualTo(("Eidolon of Countless Battles", true, false, (int?)null)));
            Assert.That((copy.Power, bear.Power), Is.EqualTo((3, 5)), "Two creatures and one Aura.");
            Assert.That(copy.Effective.Triggers.Single().Text, Does.Contain("upkeep"));
        }

        /// <summary>X is copied with the spell, and so is what depends on it.</summary>
        [Test]
        public void AForkedBanefireCannotBeCounteredEither()
        {
            var game = new TestGame().Main();
            var banefire = game.Put(0, Real("Banefire"), ZoneType.Hand);
            game.GiveMana(0, "RCCCCC");
            game.Submit(new CastSpell(0, banefire.InstanceId, 0, new[] { GameTarget.Player(1) }, x: 5));
            game.Cast(0, Real("Fork"), "RR", On(banefire));
            while (!game.State.Stack.Any(i => i.IsCopy))
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            var copy = game.State.GetCard(game.State.Stack.Single(i => i.IsCopy).SourceCardId);
            Assert.That((copy.Name, copy.Effective.Colors.Single()), Is.EqualTo(("Banefire", ManaType.R)));
            while (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            while (game.State.PriorityPlayerId != 1) game.Pass();
            game.Cast(1, MockDecks.Card("Counterspell", "{U}{U}", "Instant", "Counter target spell."), "UU", On(copy));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(30));
        }

        /// <summary>What a permanent is now is on the picture, and the reasons say which card it really is.</summary>
        [Test]
        public void TheTableShowsACopyWithThePictureOfWhatItCopies()
        {
            var game = new TestGame().Main();
            var wolf = game.Put(0, Wolf);
            Turn(game, wolf);
            var clone = game.Put(0, Real("Clone"), ZoneType.Hand);
            game.GiveMana(0, "CCCU");
            game.Submit(new CastSpell(0, clone.InstanceId));
            game.ResolveStack("Copy Howler");
            // The legend rule takes one of them.
            Keep(game, clone);
            var shown = new TableView(game.State, 1).Seats[0].FrontRow.Single(c => c.CardIds.Contains(clone.InstanceId));
            Assert.That((shown.Name, shown.Definition.Name, shown.ImageIndex), Is.EqualTo(("Howler", wolf.Definition.Name, wolf.Definition.ImageCount > 1 ? 1 : 0)));
            Assert.That(shown.Reasons, Has.Some.EqualTo("A copy. The card itself is Clone."));
            game.Engine.MoveCard(clone, ZoneType.Graveyard);
            Assert.That(new TableView(game.State, 1).Seats[0].Graveyard.Definition.Name, Is.EqualTo("Clone"));
        }

        // ---------------------------------------------------------------- What a copy with exceptions keeps

        /// <summary>A new property of <see cref="CardBehavior"/> has to be in its method With, or else copies with exceptions lose it.</summary>
        [Test]
        public void ACopyWithExceptionsKeepsEverythingTheCardDoes()
        {
            foreach (var property in typeof(CardBehavior).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var behavior = new CardBehavior();
                var isSettable = property.GetSetMethod(true) != null;
                if (isSettable) property.SetValue(behavior, MakeValue(property.PropertyType));
                else if (property.GetValue(behavior) is IList list && !list.IsReadOnly) list.Add(MakeValue(property.PropertyType.GetGenericArguments()[0]));
                else continue;
                Assert.That(property.GetValue(behavior.With(new CardBehavior())), Is.EqualTo(property.GetValue(behavior)), property.Name);
            }
        }

        /// <summary>Anything that is not the default of its type. Nothing looks inside it.</summary>
        private static object MakeValue(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type == typeof(string)) return "something";
            if (type == typeof(bool)) return true;
            if (type == typeof(int)) return 7;
            if (type.IsEnum) return Enum.ToObject(type, 1);
            if (type.IsValueType) return Activator.CreateInstance(type);
            if (typeof(Delegate).IsAssignableFrom(type))
            {
                var method = type.GetMethod("Invoke");
                return Expression.Lambda(type, Expression.Default(method.ReturnType), method.GetParameters().Select(p => Expression.Parameter(p.ParameterType))).Compile();
            }
            if (typeof(IEnumerable).IsAssignableFrom(type) && type.IsGenericType)
            {
                var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type.GetGenericArguments()[0]));
                list.Add(MakeValue(type.GetGenericArguments()[0]));
                return list;
            }
            return RuntimeHelpers.GetUninitializedObject(type.IsAbstract ? type.Assembly.GetTypes().First(t => !t.IsAbstract && type.IsAssignableFrom(t)) : type);
        }
    }
}

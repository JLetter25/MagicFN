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
    /// <summary>
    /// "Prevent the next 3 damage" (615.7), "the next time ..., prevent that damage" (615.8), a source of your choice (609.7) and what follows from
    /// prevented damage (615.5), with real cards. The expected results are from the official rulings of these cards.
    /// </summary>
    public sealed class DamageShieldTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Named(string name, int power, int toughness, string text = "") => MockDecks.Creature(name, "{G}", "Beast", power, toughness, text);
        private static CardDefinition Pinger(int damage = 1) => Named("Pinger", 1, 1, $"{{0}}: This creature deals {damage} damage to any target.");
        private static CardDefinition Shock => Instant("~ deals 2 damage to any target.");
        private static CardDefinition Bolt => TestCards.LightningBolt;
        private static CardDefinition DestroyIt => Instant("Destroy target permanent.");
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        /// <summary>The others pass until this player may act.</summary>
        private static TestGame For(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
            return game;
        }

        private static void Activate(TestGame game, int player, CardInstance card, string text, params GameTarget[] targets)
        {
            For(game, player).Use(player, card, text, targets);
            game.ResolveStack();
        }

        private static void Resolve(TestGame game, int player, CardDefinition card, string mana, params GameTarget[] targets) => For(game, player).Resolve(player, card, mana, targets);

        /// <summary>For spells that ask for X first.</summary>
        private static void ResolveX(TestGame game, int player, CardDefinition card, int x, string mana, params GameTarget[] targets)
        {
            For(game, player).GiveMana(player, mana);
            var instance = game.Put(player, card, ZoneType.Hand);
            game.Submit(new CastSpell(player, instance.InstanceId, x: x, targets: targets));
            game.PassAround();
        }

        /// <summary>All of these attack player 0, who blocks nothing. The damage has not been dealt yet.</summary>
        private static void AttackMe(TestGame game, params CardInstance[] attackers)
        {
            game.Attack(attackers.Select(a => (a, At(0))).ToArray());
            game.PassAround();
            if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(0));
        }

        // ---------------------------------------------------------------- The next so much

        [Test]
        public void AShieldGoesOnUntilItIsUsedUp()
        {
            // Vengeful Archon: "If X is 4 and you'd be dealt 3 damage by Lightning Bolt, that 3 damage is prevented and Vengeful Archon deals 3 damage to the targeted player.
            // The prevention effect will still apply to the next 1 damage you'd be dealt that turn."
            var game = new TestGame().Main();
            var archon = game.Put(0, Real("Vengeful Archon"));
            game.GiveMana(0, "CCCC");
            game.Submit(new ActivateAbility(0, archon.InstanceId, 0, new[] { At(2) }, x: 4));
            game.ResolveStack();
            Resolve(game, 1, Bolt, "R", At(0));
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((40, 37)));
            Resolve(game, 1, Bolt, "R", At(0));
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((38, 36)));
        }

        [Test]
        public void YouDivideAShieldAmongAttackers()
        {
            // Vengeful Archon: "If X is 3 and you'd be dealt combat damage by a 1/3 Scroll Thief and a 3/5 Siege Mastodon, you might choose to prevent 1 damage from the Scroll Thief and
            // 2 damage from the Siege Mastodon. You don't decide until the point at which the creatures would deal their damage."
            var game = new TestGame().Main(1);
            var archon = game.Put(0, Real("Vengeful Archon"));
            var thief = game.Put(1, Named("Thief", 1, 3, "Whenever this creature deals combat damage to a player, draw a card."));
            var mastodon = game.Put(1, Named("Mastodon", 3, 5));
            For(game, 0).GiveMana(0, "CCC");
            game.Submit(new ActivateAbility(0, archon.InstanceId, 0, new[] { At(2) }, x: 3));
            game.ResolveStack();
            AttackMe(game, thief, mastodon);
            var hand = game.Player(1).Hand.Count;
            game.PassAround();
            Assert.That(game.Options, Is.EqualTo(new[] { "1 from Thief", "3 from Mastodon", "Divide it" }));
            game.Choose(0);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(2).Life, game.Player(1).Hand.Count), Is.EqualTo((39, 37, hand)), "The damage of both creatures is 4, and 3 of it are prevented.");
        }

        [Test]
        public void EffectsApplyInTheOrderThatYouChoose()
        {
            // Vengeful Archon: "Say you've activated Vengeful Archon's ability with X = 3 targeting Player A, and with X = 1 targeting Player B. You're dealt 2 damage. You can apply the first
            // prevention effect (dealing 2 damage to Player A), or you can apply the second prevention effect (dealing 1 damage to Player B) followed by the first (dealing 1 damage to Player A)."
            var results = new System.Collections.Generic.HashSet<(int, int)>();
            for (var option = 0; option < 2; option++)
            {
                var game = new TestGame().Main();
                var archon = game.Put(0, Real("Vengeful Archon"));
                game.GiveMana(0, "CCCC");
                game.Submit(new ActivateAbility(0, archon.InstanceId, 0, new[] { At(1) }, x: 3));
                game.ResolveStack();
                game.Submit(new ActivateAbility(0, archon.InstanceId, 0, new[] { At(2) }, x: 1));
                game.ResolveStack();
                Resolve(game, 3, Shock, "G", At(0));
                Assert.That((game.State.PendingChoice.Type, game.Options.Count), Is.EqualTo((ChoiceType.InsteadOfDamage, 2)), string.Join(" / ", game.Options));
                game.Choose(option);
                Assert.That(game.Player(0).Life, Is.EqualTo(40));
                results.Add((game.Player(1).Life, game.Player(2).Life));
            }
            Assert.That(results, Is.EquivalentTo(new[] { (38, 40), (39, 39) }));
        }

        [Test]
        public void DamageThatCannotBePreventedDoesNotUseUpAShield()
        {
            // 615.12, and Vengeful Archon: "If Vengeful Archon's ability doesn't prevent any damage (perhaps [...] because the damage is unpreventable), Vengeful Archon won't deal any damage itself."
            var game = new TestGame().Main();
            var archon = game.Put(0, Real("Vengeful Archon"));
            game.GiveMana(0, "CCC");
            game.Submit(new ActivateAbility(0, archon.InstanceId, 0, new[] { At(2) }, x: 3));
            game.ResolveStack();
            Resolve(game, 1, Instant("~ deals 3 damage to any target. The damage can't be prevented."), "G", At(0));
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((37, 40)));
            Resolve(game, 1, Bolt, "R", At(0));
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((37, 37)), "The shield was still there.");
        }

        [Test]
        public void DivineDeflectionIsOneShieldForYouAndYourPermanents()
        {
            // Divine Deflection: "If 3 damage would be dealt to you and to each of two creatures you control, and Divine Deflection will prevent the next 3 damage, you might choose to prevent the
            // next 2 damage it would deal to you and the next 1 damage it would deal to one of the creatures, among other choices."
            var game = new TestGame().Main(1);
            var (one, two) = (game.Put(0, Named("One", 1, 9)), game.Put(0, Named("Two", 1, 9)));
            ResolveX(game, 0, Real("Divine Deflection"), 3, "CCCW", At(2));
            For(game, 1).Cast(1, Sorcery("~ deals 3 damage to each creature and each player."), "G");
            game.PassAround();
            Assert.That(game.Options.Count, Is.EqualTo(4), string.Join(" / ", game.Options));
            game.Choose(ChoiceType.ShieldedDamage, "Divide it", 0);
            // How much of each of them is asked one by one.
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.IndexOf(game.State.PendingChoice.Prompt.Contains("to you") ? "2" : game.State.PendingChoice.Prompt.Contains("to One") ? "1" : "0")));
            Assert.That((game.Player(0).Life, one.DamageMarked + two.DamageMarked), Is.EqualTo((39, 5)));
            Assert.That(game.Player(2).Life, Is.EqualTo(34), "3 from the sorcery, and 3 from Divine Deflection.");
        }

        [Test]
        public void TheDamageOfDivineDeflectionIsItsOwn()
        {
            // Divine Deflection: "Divine Deflection is the source of the new damage, so the characteristics of the original source (such as its color, or whether it had lifelink or deathtouch) don't
            // affect this damage. The new damage is not combat damage, even if the prevented damage was."
            var game = new TestGame().Main(1);
            var snake = game.Put(1, Named("Snake", 2, 2, "Deathtouch, lifelink"));
            var giant = game.Put(1, Named("Giant", 5, 5, "Whenever this creature is dealt combat damage, you gain 10 life."));
            ResolveX(game, 0, Real("Divine Deflection"), 2, "CCW", On(giant));
            AttackMe(game, snake);
            game.PassAround();
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life, giant.Zone, giant.DamageMarked), Is.EqualTo((40, 40, ZoneType.Battlefield, 2)));
        }

        [Test]
        public void ItHappensBeforeTheRestOfTheSpell()
        {
            // Divine Deflection: "Immediately afterward, as part of that same prevention effect, Divine Deflection deals its damage. This happens before state-based actions are checked, and before the
            // spell or ability that caused damage to be dealt resumes its resolution."
            var game = new TestGame().Main(1);
            var pinger = game.Put(1, Named("Shrinking", 3, 3, "{0}: This creature deals 2 damage to target player. Then you gain life equal to the number of creatures you control."));
            ResolveX(game, 0, Real("Divine Deflection"), 3, "CCCW", On(pinger));
            Activate(game, 1, pinger, "deals 2 damage", At(0));
            Assert.That((pinger.DamageMarked, game.Player(1).Life), Is.EqualTo((2, 41)));
        }

        [Test]
        public void WithoutTheTargetTheDamageIsStillPrevented()
        {
            // Divine Deflection: "If Divine Deflection can't deal damage to the targeted permanent or player [...], it will still prevent damage. It just won't deal any damage itself."
            // "If the targeted permanent or player is an illegal target by the time Divine Deflection resolves, the entire spell doesn't resolve. No damage will be prevented."
            var game = new TestGame().Main(1);
            var bear = game.Put(1, Bear);
            ResolveX(game, 0, Real("Divine Deflection"), 3, "CCCW", On(bear));
            Resolve(game, 1, DestroyIt, "G", On(bear));
            Resolve(game, 1, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));

            var next = game.Put(1, Bear);
            For(game, 0).GiveMana(0, "CCCW");
            var spell = game.Put(0, Real("Divine Deflection"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId, x: 3, targets: new[] { On(next) }));
            For(game, 1).Cast(1, DestroyIt, "G", On(next));
            game.ResolveStack();
            Resolve(game, 1, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void AcolytesRewardLooksAtDevotionOnlyOnce()
        {
            // Acolyte's Reward: "The amount of damage the prevention shield will prevent is based on your devotion to white as Acolyte's Reward resolves."
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Named("Mine", 2, 9)), game.Put(1, Named("Theirs", 2, 9)));
            var white = game.Put(0, MockDecks.Creature("White", "{W}{W}{W}", "Knight", 3, 3));
            Resolve(game, 0, Real("Acolyte's Reward"), "CW", On(mine), On(theirs));
            Resolve(game, 0, DestroyIt, "G", On(white));
            Resolve(game, 1, Instant("~ deals 5 damage to any target."), "G", On(mine));
            Assert.That((mine.DamageMarked, theirs.DamageMarked), Is.EqualTo((2, 3)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OneOfTheTargetsOfAcolytesRewardCanBeGone(bool isFirst)
        {
            // Acolyte's Reward: "If only the first target is illegal, Acolyte's Reward won't prevent any damage that would be dealt to that creature and, because of this, Acolyte's Reward won't deal
            // damage to the second target. If only the second target is illegal, damage that would be dealt to the first target will be prevented, but Acolyte's Reward won't deal damage."
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Named("Mine", 2, 9)), game.Put(1, Named("Theirs", 2, 9)));
            game.Put(0, MockDecks.Creature("White", "{W}{W}{W}", "Knight", 3, 3));
            For(game, 0).Cast(0, Real("Acolyte's Reward"), "CW", On(mine), On(theirs));
            For(game, 1).Cast(1, Instant("Target creature gains protection from white until end of turn."), "G", On(isFirst ? mine : theirs));
            game.ResolveStack();
            Resolve(game, 1, Bolt, "R", On(mine));
            Assert.That((mine.DamageMarked, theirs.DamageMarked), Is.EqualTo((isFirst ? 3 : 0, 0)));
        }

        [Test]
        public void TestOfFaithPutsTheCountersOnAtTheSameTime()
        {
            // Test of Faith: "If a 1/1 creature would be dealt 6 damage, 3 damage is prevented and three +1/+1 counters are put on the creature. The creature ends up as a 4/4 creature with 3 damage
            // marked on it."
            var game = new TestGame().Main();
            var small = game.Put(0, Named("Small", 1, 1));
            Resolve(game, 0, Real("Test of Faith"), "CW", On(small));
            Resolve(game, 1, Instant("~ deals 6 damage to any target."), "G", On(small));
            Assert.That((small.Zone, small.Power, small.Toughness, small.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 4, 4, 3)));
        }

        [Test]
        public void TemperGivesCountersOnlyForWhatWasPrevented()
        {
            // Temper: "You can make X be larger than the amount of damage, but you only get one counter for each actual point of damage prevented."
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            ResolveX(game, 0, Real("Temper"), 5, "CCCCCCW", On(bear));
            Resolve(game, 1, Shock, "G", On(bear));
            Assert.That((Counters(bear), bear.DamageMarked), Is.EqualTo((2, 0)));
        }

        [Test]
        public void EachCreatureHasAShieldOfItsOwn()
        {
            // Samite Censer-Bearer: "This ability sets up a separate 1-point damage prevention shield on each creature you control at the time the ability resolves."
            var game = new TestGame().Main(1);
            var (bearer, one, two) = (game.Put(0, Real("Samite Censer-Bearer")), game.Put(0, Named("One", 1, 9)), game.Put(0, Named("Two", 1, 9)));
            For(game, 0).GiveMana(0, "W");
            Activate(game, 0, bearer, "each creature you control");
            var later = game.Put(0, Named("Later", 1, 9));
            Resolve(game, 1, Real("Pyroclasm"), "CR");
            Assert.That((one.DamageMarked, two.DamageMarked, later.DamageMarked), Is.EqualTo((1, 1, 2)));
        }

        [Test]
        public void KitsunePalliatorProtectsEveryone()
        {
            var game = new TestGame().Main(1);
            var (palliator, theirs) = (game.Put(0, Real("Kitsune Palliator")), game.Put(1, Named("Theirs", 1, 9)));
            Activate(game, 0, palliator, "each creature and each player");
            Resolve(game, 1, Sorcery("~ deals 3 damage to each creature and each player."), "G");
            Assert.That((game.Player(0).Life, game.Player(3).Life, theirs.DamageMarked), Is.EqualTo((38, 38, 2)));
        }

        [Test]
        public void RemedyIsDividedAsItIsCast()
        {
            // 601.2d. Remedy: "If multiple sources would deal damage to an affected target at once, that target or that target's controller chooses which source's damage to prevent for each 'shield'."
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Named("Mine", 2, 9)), game.Put(1, Named("Theirs", 2, 9)));
            For(game, 0).GiveMana(0, "CW");
            var spell = game.Put(0, Real("Remedy"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(mine), On(theirs), At(3) }));
            Assert.That((game.State.PendingChoice.Type, game.Options.First()), Is.EqualTo((ChoiceType.Division, "1 for Mine")));
            game.Choose(ChoiceType.Division, "2 for Mine");
            game.Choose(ChoiceType.Division, "1 for Theirs");
            game.PassAround();
            foreach (var target in new[] { On(mine), On(theirs), At(3) }) Resolve(game, 1, Bolt, "R", target);
            Assert.That((mine.DamageMarked, theirs.DamageMarked, game.Player(3).Life), Is.EqualTo((1, 2, 39)));
        }

        [Test]
        public void EiganjoCastleAsksWhichOfTwoBlockers()
        {
            // "If the target would be dealt damage by multiple sources at once, that player or that permanent's controller chooses one of those sources" (Benevolent Ancestor).
            var game = new TestGame().Main();
            var (castle, legend) = (game.Put(1, Real("Eiganjo Castle")), game.Put(0, MockDecks.Card("Legend", "{G}", "Legendary Creature — Elf", "", 3, 9)));
            var (one, two) = (game.Put(1, Named("One", 3, 9, "Whenever this creature deals damage, you gain 10 life.")), game.Put(1, Named("Two", 4, 9)));
            game.Fight(legend, At(1), one, two);
            For(game, 1).GiveMana(1, "W");
            Activate(game, 1, castle, "Prevent the next 2 damage", On(legend));
            game.PassAround();
            Assert.That((game.State.PendingChoice.PlayerId, game.Options[0], game.Options[1]), Is.EqualTo((0, "2 from One", "2 from Two")), "Its controller decides, and not who has used the Castle.");
            game.Choose(1);
            game.ResolveStack();
            Assert.That((legend.DamageMarked, game.Player(1).Life), Is.EqualTo((5, 50)));
        }

        [Test]
        public void MendingHandsComesBeforeDoublingWhenThatIsBetter()
        {
            // 616.1: the player who would be dealt the damage chooses. Furnace of Rath doubles, Mending Hands prevents 4. (5 - 4) x 2 = 2, but 5 x 2 - 4 = 6.
            var game = new TestGame().Main();
            game.Put(1, Real("Furnace of Rath"));
            Resolve(game, 0, Real("Mending Hands"), "W", At(0));
            Resolve(game, 1, Instant("~ deals 5 damage to any target."), "G", At(0));
            Assert.That((game.State.PendingChoice, game.Player(0).Life), Is.EqualTo(((PendingChoice)null, 38)), "Nobody would want more damage, so nobody is asked.");
        }

        [Test]
        public void VigorComesAfterDoublingWhenThatIsBetter()
        {
            // 616.1: Vigor puts a counter on the creature for each damage that it prevents, so its controller wants the damage doubled first.
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(0, Real("Vigor"));
            game.Put(1, Real("Furnace of Rath"));
            Resolve(game, 1, Bolt, "R", On(bear));
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((Counters(bear), bear.DamageMarked), Is.EqualTo((6, 0)));
        }

        // ---------------------------------------------------------------- A source of your choice

        [Test]
        public void ACircleOfProtectionNeedsARedSource()
        {
            // Circle of Protection: Red: "A source of damage is a permanent, a spell on the stack (including one that creates a permanent), or any object referred to by an object on the stack.
            // A source doesn't need to be capable of dealing damage to be a legal choice."
            var game = new TestGame().Main();
            var circle = game.Put(0, Real("Circle of Protection: Red"));
            var red = game.Put(1, MockDecks.Card("Red Rock", "{R}", "Artifact", ""));
            game.Put(1, Bear);
            var bolt = For(game, 1).Cast(1, Bolt, "R", At(0));
            For(game, 0).GiveMana(0, "C");
            game.Use(0, circle, "red source");
            game.PassAround();
            Assert.That(game.State.PendingChoice.Options.Select(o => o.CardId.Value), Is.EqualTo(new[] { bolt.InstanceId, red.InstanceId }), "What is about to deal damage comes first.");
            game.Choose(ChoiceType.DamageSource, "Lightning Bolt", 0);
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            Resolve(game, 1, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37), "Another Lightning Bolt is another source.");
        }

        [Test]
        public void TheCircleIsUsedWithoutAnyDamage()
        {
            // Circle of Protection: "Can be used even when there is no damage to prevent. It prevents the next damage (if any) from the source this turn."
            var game = new TestGame().Main();
            var circle = game.Put(0, Real("Circle of Protection: Red"));
            var pinger = game.Put(1, MockDecks.Creature("Red Pinger", "{R}", "Goblin", 1, 1, "{0}: This creature deals 1 damage to any target."));
            game.GiveMana(0, "C");
            Activate(game, 0, circle, "red source");
            Activate(game, 1, pinger, "deals 1 damage", At(0));
            Activate(game, 1, pinger, "deals 1 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(39));
        }

        [Test]
        public void TheColorIsCheckedAgainWhenTheDamageIsDealt()
        {
            // Burrenton Forge-Tender: "If the red source you chose changes colors before it deals damage, the damage-prevention effect doesn't apply." (609.7b)
            var game = new TestGame().Main();
            var tender = game.Put(0, Real("Burrenton Forge-Tender"));
            var pinger = game.Put(1, MockDecks.Creature("Red Pinger", "{R}", "Goblin", 1, 1, "{0}: This creature deals 1 damage to any target."));
            Activate(game, 0, tender, "Prevent all damage");
            Activate(game, 1, pinger, "deals 1 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            Resolve(game, 1, Instant("Target creature becomes blue until end of turn."), "G", On(pinger));
            Activate(game, 1, pinger, "deals 1 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(39));
        }

        [Test]
        public void APermanentSpellIsAlsoThePermanentThatItBecomes()
        {
            // Pay No Heed: "If the chosen source is a permanent spell, damage dealt later in the turn by the permanent it becomes will also be prevented."
            var game = new TestGame().Main(1);
            game.Cast(1, Named("Hasty", 3, 3, "Haste"), "G");
            For(game, 0).Resolve(0, Real("Pay No Heed"), "W");
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.DamageSource, "Hasty", 0);
            game.PassAround();
            var hasty = game.Named(1, "Hasty").Single();
            AttackMe(game, hasty);
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void ACardThatComesBackIsAnotherSource()
        {
            // 400.7: it is a new object.
            var game = new TestGame().Main();
            var pinger = game.Put(1, Pinger());
            Resolve(game, 0, Real("Pay No Heed"), "W");
            Resolve(game, 1, Instant("Exile target creature, then return it to the battlefield under its owner's control."), "G", On(pinger));
            Activate(game, 1, pinger, "deals 1 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(39));
        }

        [Test]
        public void ASourceThatIsGoneCanBeChosenWhileItsAbilityWaits()
        {
            // 609.7a: "... any object referred to by an object on the stack ... (even if that object is no longer in the zone it used to be in)".
            var game = new TestGame().Main();
            var bomb = game.Put(1, Named("Bomb", 1, 1, "When this creature dies, it deals 4 damage to target player."));
            game.Put(1, Bear);
            For(game, 1).Cast(1, DestroyIt, "G", On(bomb));
            game.PassAround();
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.Target, game.Player(0).Name);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            For(game, 0).Cast(0, Real("Pay No Heed"), "W");
            game.PassAround();
            Assert.That(game.State.PendingChoice.Options.Single(o => o.Label.Contains("Bomb")).CardId, Is.Null, "Its card in the graveyard is something else.");
            game.Choose(ChoiceType.DamageSource, "Bomb", 0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void OnlyTheDamageToYouIsPrevented()
        {
            // Auriok Replica: "If the chosen source would deal damage to you and to other creatures, players, and/or planeswalkers, only the damage that would be dealt to you is prevented."
            var game = new TestGame().Main(1);
            var (replica, mine) = (game.Put(0, Real("Auriok Replica")), game.Put(0, Named("Mine", 1, 9)));
            For(game, 1).Cast(1, Sorcery("~ deals 3 damage to each creature and each player."), "G");
            For(game, 0).GiveMana(0, "W");
            game.Use(0, replica, "Prevent all damage");
            game.PassAround();
            game.Choose(ChoiceType.DamageSource, "Sorcery", 0);
            game.PassAround();
            Assert.That((game.Player(0).Life, mine.DamageMarked, game.Player(2).Life), Is.EqualTo((40, 3, 37)));
        }

        [Test]
        public void HealingGraceHasOneSourceAndGainsLifeAnyway()
        {
            // Healing Grace: "You choose only one source, even if that source won't deal 3 damage." "You gain 3 life as Healing Grace resolves, even if there's no damage to prevent."
            var game = new TestGame().Main();
            var (one, two) = (game.Put(1, Pinger()), game.Put(1, Named("Other", 1, 1, "{0}: This creature deals 1 damage to any target.")));
            For(game, 0).Cast(0, Real("Healing Grace"), "W", At(0));
            game.PassAround();
            game.Choose(ChoiceType.DamageSource, "Pinger", 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            for (var i = 0; i < 4; i++) Activate(game, 1, one, "deals 1 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            Activate(game, 1, two, "deals 1 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void StoryCircleIsAboutTheChosenColor()
        {
            var game = new TestGame().Main();
            var circle = game.Put(0, Real("Story Circle"));
            circle.ChosenType = "Red";
            game.Put(1, Bear);
            For(game, 1).Cast(1, Bolt, "R", At(0));
            For(game, 0).GiveMana(0, "W");
            Activate(game, 0, circle, "of the chosen color");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, game.Player(0).Life), Is.EqualTo(((PendingChoice)null, 40)), "There was only one red source.");
        }

        [Test]
        public void CircleOfSolaceIsAboutAnyCreatureOfTheType()
        {
            var game = new TestGame().Main();
            var circle = game.Put(0, Real("Circle of Solace"));
            circle.ChosenType = "Goblin";
            const string pings = "{0}: This creature deals 1 damage to any target.";
            var (goblin, elf) = (game.Put(1, MockDecks.Creature("Goblin", "{R}", "Goblin", 1, 1, pings)), game.Put(1, MockDecks.Creature("Elf", "{G}", "Elf", 1, 1, pings)));
            game.GiveMana(0, "CW");
            Activate(game, 0, circle, "of the chosen type");
            Assert.That(game.State.PendingChoice, Is.Null);
            Activate(game, 1, elf, "deals 1 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(39));
            Activate(game, 1, goblin, "deals 1 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(39));
            Activate(game, 1, goblin, "deals 1 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void TwoDarkSpheresApplyOneAfterTheOther()
        {
            // Dark Sphere: "If the source would deal 5 damage after two of these abilities have resolved, the first one prevents 2 damage, reducing it to 3 damage, then the second one prevents a
            // further 1 damage, reducing the total damage dealt to 2."
            var game = new TestGame().Main();
            var pinger = game.Put(1, Pinger(5));
            var spheres = new[] { game.Put(0, Real("Dark Sphere")), game.Put(0, Real("Dark Sphere")) };
            foreach (var sphere in spheres)
            {
                Activate(game, 0, sphere, "prevent half");
                if (game.State.PendingChoice != null) game.Choose(ChoiceType.DamageSource, "Pinger", 0);
            }
            Activate(game, 1, pinger, "deals 5 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void ForcefieldLeavesOneDamage()
        {
            // Forcefield: "This can't be used to prevent damage caused by a blocked creature with Trample ability."
            var game = new TestGame().Main(1);
            var (field, wall) = (game.Put(0, Real("Forcefield")), game.Put(0, Named("Wall", 0, 1)));
            var (trampler, giant) = (game.Put(1, Named("Trampler", 4, 4, "Trample")), game.Put(1, Named("Giant", 6, 6)));
            game.Attack((trampler, At(0)), (giant, At(0)));
            game.PassAround();
            game.Submit(new DeclareBlockers(0, new BlockDeclaration(wall.InstanceId, trampler.InstanceId)));
            For(game, 0).GiveMana(0, "C");
            Activate(game, 0, field, "unblocked creature");
            Assert.That(game.State.PendingChoice, Is.Null, "The Giant is the only one that can be chosen.");
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(36));
        }

        [Test]
        public void RefractionTrapHasOneTargetAndAsksForTheSourceLater()
        {
            // Refraction Trap: "Refraction Trap's only target is the permanent or player it may deal damage to." "You choose that source as Refraction Trap resolves."
            // "If the chosen source is Earthquake, you might choose to prevent the next 2 damage it would deal to you and the next 1 damage it would deal to a creature you control."
            var game = new TestGame().Main(1);
            var mine = game.Put(0, Named("Mine", 1, 9));
            For(game, 1).GiveMana(1, "CCCR");
            var quake = game.Put(1, Real("Earthquake"), ZoneType.Hand);
            game.Submit(new CastSpell(1, quake.InstanceId, x: 3));
            For(game, 0).Cast(0, Real("Refraction Trap"), "CCCW", At(1));
            if (game.State.PendingChoice != null) game.Choose(0);
            game.PassAround();
            game.Choose(ChoiceType.DamageSource, "Earthquake", 0);
            game.PassAround();
            game.Choose(ChoiceType.ShieldedDamage, "Divide it", 0);
            while (game.State.PendingChoice != null) game.Choose(game.Options.IndexOf(game.State.PendingChoice.Prompt.Contains("to you") ? "2" : "1"));
            Assert.That((game.Player(0).Life, mine.DamageMarked, game.Player(1).Life), Is.EqualTo((39, 2, 34)));
        }

        // ---------------------------------------------------------------- What follows from it

        [Test]
        public void ReverseDamageIsForOneTime()
        {
            // Reverse Damage: "It only affects damage dealt by the source one time. If the source damages you a second time this turn, the damage will not be reversed."
            var game = new TestGame().Main();
            var pinger = game.Put(1, Pinger(3));
            Resolve(game, 0, Real("Reverse Damage"), "CWW", new GameTarget[0]);
            Activate(game, 1, pinger, "deals 3 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            Activate(game, 1, pinger, "deals 3 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void NewWayForwardTriggersWhenDamageIsPrevented()
        {
            // New Way Forward: "When damage is prevented this way" is a reflexive trigger, which uses the stack.
            var game = new TestGame().Main();
            var pinger = game.Put(1, Pinger(3));
            Resolve(game, 0, Real("New Way Forward"), "CCURW");
            var hand = game.Player(0).Hand.Count;
            For(game, 1).Use(1, pinger, "deals 3 damage", At(0));
            game.PassAround();
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.State.Stack.Count), Is.EqualTo((40, 40, 1)));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((37, hand + 3)));
        }

        [TestCase("{R}", 37)]
        [TestCase("{G}", 40)]
        public void HonorablePassageHurtsOnlyForRed(string cost, int life)
        {
            var game = new TestGame().Main();
            var pinger = game.Put(1, MockDecks.Creature("Pinger", cost, "Beast", 1, 1, "{0}: This creature deals 3 damage to any target."));
            Resolve(game, 0, Real("Honorable Passage"), "CW", At(2));
            Activate(game, 1, pinger, "deals 3 damage", At(2));
            Assert.That((game.Player(2).Life, game.Player(1).Life), Is.EqualTo((40, life)));
        }

        [Test]
        public void ShadowbaneIsOnlyAboutYouAndYourCreatures()
        {
            // Shadowbane: "This only prevents damage the chosen source would deal to you or a creature you control."
            var game = new TestGame().Main(1);
            var (mine, theirs) = (game.Put(0, Named("Mine", 1, 9)), game.Put(2, Named("Theirs", 1, 9)));
            For(game, 1).Cast(1, MockDecks.Card("Black Fire", "{B}", "Sorcery", "Black Fire deals 3 damage to each creature and each player."), "B");
            For(game, 0).Cast(0, Real("Shadowbane"), "CW");
            game.PassAround();
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.DamageSource, "Black Fire", 0);
            game.PassAround();
            // 3 damage to you and 3 to your creature are prevented, and it is one effect: "you gain that much life".
            Assert.That((game.Player(0).Life, mine.DamageMarked, theirs.DamageMarked, game.Player(2).Life), Is.EqualTo((46, 0, 3, 37)));
        }

        [Test]
        public void BoneMaskExilesWhatIsLeftOfTheLibrary()
        {
            // Bone Mask: "If you do not have enough cards in your library, the damage is still prevented and all the cards in your library are exiled."
            var game = new TestGame(librarySize: 9).Main();
            var (mask, pinger) = (game.Put(0, Real("Bone Mask")), game.Put(1, Pinger(5)));
            game.GiveMana(0, "CC");
            Activate(game, 0, mask, "The next time");
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.DamageSource, "Pinger", 0);
            var library = game.Player(0).Library.Count;
            Assert.That(library, Is.LessThan(5));
            Activate(game, 1, pinger, "deals 5 damage", At(0));
            Assert.That((game.Player(0).Life, game.Player(0).Library.Count, game.Player(0).Exile.Count), Is.EqualTo((40, 0, library)));
        }

        [Test]
        public void AweStrikeHasTheCreatureAsItsTarget()
        {
            var game = new TestGame().Main(1);
            var attacker = game.Put(1, Named("Attacker", 5, 5));
            Resolve(game, 0, Real("Awe Strike"), "W", On(attacker));
            AttackMe(game, attacker);
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
        }

        [Test]
        public void SelflessSquireTriggersForEachEffect()
        {
            // 615.13 and Selfless Squire: any effect that prevents damage to you counts, once for each effect that has done so at that moment.
            var game = new TestGame().Main();
            var squire = game.Put(0, Real("Selfless Squire"));
            Resolve(game, 0, Real("Mending Hands"), "W", At(0));
            Resolve(game, 0, Instant("Prevent the next 2 damage that would be dealt to any target this turn."), "G", At(0));
            Resolve(game, 1, Instant("~ deals 6 damage to any target."), "G", At(0));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.ResolveStack();
            Assert.That((Counters(squire), game.Player(0).Life), Is.EqualTo((6, 40)));
        }

        [Test]
        public void RiaIvorMakesMitesForThePreventedDamage()
        {
            var game = new TestGame().Main();
            var (ria, attacker) = (game.Put(0, Real("Ria Ivor, Bane of Bladehold")), game.Put(0, Named("Attacker", 4, 4)));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.Target, "Attacker");
            game.ResolveStack();
            game.Attack((attacker, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, game.Player(0).Battlefield.Count(c => c.Name == "Phyrexian Mite")), Is.EqualTo((40, 4)), ria.Name);
        }

        [Test]
        public void GattaAndLuzzuIsOnlyAboutThatCreature()
        {
            // "If damage would be dealt to that creature this turn, prevent that damage and put that many +1/+1 counters on it."
            var game = new TestGame().Main();
            var (mine, other) = (game.Put(0, Named("Mine", 2, 5)), game.Put(0, Named("Other", 2, 5)));
            For(game, 0).Resolve(0, Real("Gatta and Luzzu"), "CWW");
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.Target, "Mine");
            game.ResolveStack();
            foreach (var target in new[] { On(mine), On(other), At(0) }) Resolve(game, 1, Bolt, "R", target);
            Assert.That((mine.DamageMarked, Counters(mine), other.DamageMarked, game.Player(0).Life), Is.EqualTo((0, 3, 3, 37)));
        }

        [Test]
        public void NineLivesCountsEachSource()
        {
            // "If a source would deal damage to you, prevent that damage and put an incarnation counter on this enchantment."
            var game = new TestGame().Main(1);
            var lives = game.Put(0, Real("Nine Lives"));
            AttackMe(game, game.Put(1, Named("One", 2, 2)), game.Put(1, Named("Two", 3, 3)));
            game.PassAround();
            Assert.That((game.Player(0).Life, lives.GetCounters("incarnation")), Is.EqualTo((40, 2)));
        }

        // ---------------------------------------------------------------- Shield counters

        [Test]
        public void AShieldCounterIsUsedUpByDamageThatCannotBePrevented()
        {
            // 122.1c and 615.12: the damage is dealt, and a counter is still removed.
            var game = new TestGame().Main();
            var bear = game.Put(0, Named("Mine", 2, 5));
            Effects(game).AddCounters(bear.InstanceId, "shield", 2);
            Resolve(game, 1, Instant("~ deals 3 damage to any target. The damage can't be prevented."), "G", On(bear));
            Assert.That((bear.DamageMarked, bear.GetCounters("shield")), Is.EqualTo((3, 1)));
            Resolve(game, 1, Bolt, "R", On(bear));
            Assert.That((bear.DamageMarked, bear.GetCounters("shield")), Is.EqualTo((3, 0)));
        }

        [Test]
        public void OneShieldCounterStopsTheDamageOfOneMoment()
        {
            var game = new TestGame().Main();
            var mine = game.Put(0, Named("Mine", 2, 5));
            Effects(game).AddCounters(mine.InstanceId, "shield", 2);
            game.Fight(mine, At(1), game.Put(1, Named("One", 2, 9)), game.Put(1, Named("Two", 2, 9)));
            game.PassAround();
            Assert.That((mine.DamageMarked, mine.GetCounters("shield")), Is.EqualTo((0, 1)));
        }
    }
}

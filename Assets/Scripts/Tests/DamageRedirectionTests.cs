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
    /// Damage that is dealt to somebody else instead (614.9), all of it or only the next so much, with real cards. The expected results are
    /// from the official rulings of these cards.
    /// </summary>
    public sealed class DamageRedirectionTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Named(string name, int power, int toughness, string text = "") => MockDecks.Creature(name, "{G}", "Beast", power, toughness, text);
        private static CardDefinition Shock => Instant("~ deals 2 damage to any target.");
        private static CardDefinition Bolt => TestCards.LightningBolt;
        private static CardDefinition DestroyIt => Instant("Destroy target permanent.");
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        /// <summary>Everybody passes once more, so that the damage of a combat or of a spell is dealt.</summary>
        private static void Damage(TestGame game) => game.PassAround();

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

        // ---------------------------------------------------------------- The next so much damage

        [Test]
        public void OneOfTheCreaturesThatBlockHasItsDamageRedirected()
        {
            // Outrider en-Kor: "If multiple sources would deal damage to Outrider en-Kor simultaneously, you choose which source has its 1 damage redirected."
            var game = new TestGame().Main();
            var (outrider, friend) = (game.Put(0, Real("Outrider en-Kor")), game.Put(0, Named("Friend", 1, 5)));
            Effects(game).AddCounters(outrider.InstanceId, CounterType.PlusOnePlusOne, 3);
            var (one, two) = (game.Put(1, Named("One", 3, 9)), game.Put(1, Named("Two", 2, 9)));
            game.Fight(outrider, At(1), one, two);
            game.ResolveStack();
            Activate(game, 0, outrider, "The next 1 damage", On(friend));
            Damage(game);
            // Flanking has made them smaller by 1.
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.ShieldedDamage, 0)));
            Assert.That(game.Options, Is.EqualTo(new[] { "1 from One", "1 from Two" }));
            Assert.That((friend.DamageMarked, outrider.DamageMarked), Is.EqualTo((0, 0)), "Nothing is dealt before that is decided.");
            game.Choose(0);
            Assert.That((friend.DamageMarked, outrider.DamageMarked), Is.EqualTo((1, 2)));
        }

        [Test]
        public void EachUseOfTheAbilityCanBeAboutAnotherSource()
        {
            // Outrider en-Kor: "If Outrider en-Kor's ability has resolved more than once that turn, you may choose a different source for each redirection effect."
            var game = new TestGame().Main();
            var (outrider, friend) = (game.Put(0, Real("Outrider en-Kor")), game.Put(0, Named("Friend", 1, 5)));
            Effects(game).AddCounters(outrider.InstanceId, CounterType.PlusOnePlusOne, 3);
            var (one, two) = (game.Put(1, Named("One", 3, 9)), game.Put(1, Named("Two", 2, 9)));
            game.Fight(outrider, At(1), one, two);
            game.ResolveStack();
            Activate(game, 0, outrider, "The next 1 damage", On(friend));
            Activate(game, 0, outrider, "The next 1 damage", On(friend));
            Damage(game);
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("from One")));
            Assert.That((friend.DamageMarked, outrider.DamageMarked), Is.EqualTo((2, 1)));
        }

        [Test]
        public void TheOriginalSourceDealsTheDamageAndItStaysCombatDamage()
        {
            // Outrider en-Kor: "The damage dealt to the target is dealt by the original source of damage." Nomads en-Kor: "When you redirect combat damage it is still combat damage."
            var game = new TestGame().Main();
            var (nomads, friend) = (game.Put(0, Real("Nomads en-Kor")), game.Put(0, Named("Friend", 1, 5)));
            var snake = game.Put(1, Named("Snake", 1, 1, "Deathtouch\nWhenever this creature deals combat damage to a creature, you gain 5 life."));
            game.Fight(nomads, At(1), snake);
            Activate(game, 0, nomads, "The next 1 damage", On(friend));
            Damage(game);
            game.ResolveStack();
            Assert.That((friend.Zone, nomads.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 45)));
        }

        [Test]
        public void ItCanBeUsedAsOftenAsYouWant()
        {
            // Nomads en-Kor: "You can use this ability as much as you want prior to damage being dealt", and "it is possible to redirect more damage to a creature than its toughness".
            var game = new TestGame().Main();
            var (nomads, friend) = (game.Put(0, Real("Nomads en-Kor")), game.Put(0, Bear));
            for (var i = 0; i < 3; i++) Activate(game, 0, nomads, "The next 1 damage", On(friend));
            For(game, 1).Cast(1, Bolt, "R", On(nomads));
            game.ResolveStack();
            Assert.That((nomads.Zone, nomads.DamageMarked, friend.Zone), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Graveyard)));
        }

        [Test]
        public void ItCanBeRedirectedToItself()
        {
            // Nomads en-Kor: "It can redirect damage to itself."
            var game = new TestGame().Main();
            var nomads = game.Put(0, Real("Nomads en-Kor"));
            Activate(game, 0, nomads, "The next 1 damage", On(nomads));
            For(game, 1).Cast(1, Bolt, "R", On(nomads));
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, nomads.Zone), Is.EqualTo(((PendingChoice)null, ZoneType.Graveyard)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WithoutTheTargetTheDamageStaysWhereItWas(bool isGone)
        {
            // Outrider en-Kor: "If the targeted creature leaves the battlefield after the activated ability resolves [...] the damage isn't redirected. The same is true if the target is no longer a creature."
            var game = new TestGame().Main();
            var nomads = game.Put(0, Real("Nomads en-Kor"));
            var friend = game.Put(0, Bear);
            Activate(game, 0, nomads, "The next 1 damage", On(friend));
            if (isGone) For(game, 0).Resolve(0, DestroyIt, "G", On(friend));
            else game.Put(1, Real("Song of the Dryads")).AttachedToId = friend.InstanceId;
            For(game, 1).Resolve(1, Instant("~ deals 1 damage to any target."), "G", On(nomads));
            Assert.That((nomads.Zone, friend.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void TheThreeDamageOfRaziaDoNotHaveToComeAtOnce()
        {
            // Razia: "The 3 damage doesn't have to be from the same source [...]. If only 2 damage is redirected, the next 1 damage will also be redirected."
            var game = new TestGame().Main();
            var (razia, mine, theirs) = (game.Put(0, Real("Razia, Boros Archangel")), game.Put(0, Named("Mine", 2, 5)), game.Put(1, Named("Theirs", 2, 9)));
            Activate(game, 0, razia, "The next 3 damage", On(mine), On(theirs));
            For(game, 1).Resolve(1, Shock, "G", On(mine));
            Assert.That((mine.DamageMarked, theirs.DamageMarked), Is.EqualTo((0, 2)));
            // It does not matter whether Razia is still there.
            For(game, 0).Resolve(0, DestroyIt, "G", On(razia));
            For(game, 1).Resolve(1, Shock, "G", On(mine));
            Assert.That((mine.DamageMarked, theirs.DamageMarked), Is.EqualTo((1, 3)));
        }

        [Test]
        public void RaziaNeedsTwoDifferentCreatures()
        {
            var game = new TestGame().Main();
            var (razia, mine) = (game.Put(0, Real("Razia, Boros Archangel")), game.Put(0, Bear));
            var ability = razia.Effective.Activated.Single();
            Assert.That(ability.Modes[0].Targets.Count, Is.EqualTo(2));
            var actions = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == razia.InstanceId && a.Targets.Count == 2).ToList();
            Assert.That(actions.Any(a => a.Targets[0].Equals(a.Targets[1])), Is.False);
            Assert.That(mine.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void CaromDrawsWhenItResolves()
        {
            // Carom: "Carom's controller draws a card when Carom resolves, not when the damage is redirected."
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            var hand = game.Player(0).Hand.Count;
            For(game, 0).Resolve(0, Real("Carom"), "1W", On(mine), On(theirs));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
            For(game, 1).Resolve(1, Bolt, "R", On(mine));
            Assert.That((mine.Zone, theirs.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void CaptainsManeuverCanTurnDamageToAPlayer()
        {
            var game = new TestGame().Main();
            game.GiveMana(0, "CCRW");
            For(game, 0).Cast(0, Real("Captain's Maneuver"), "", At(0), At(2));
            while (game.State.PendingChoice != null) game.Choose(ChoiceType.X, "X = 2");
            game.PassAround();
            For(game, 1).Resolve(1, Bolt, "R", At(0));
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((39, 38)));
        }

        // ---------------------------------------------------------------- A source of your choice

        [Test]
        public void HarmsWayTakesDamageFromSeveral()
        {
            // Harm's Way: "If the chosen source would simultaneously deal damage to multiple permanents you control [...], Harm's Way will redirect just 2 of that damage.
            // [...] You can choose to redirect 1 damage that would be dealt by the chosen source to each of two different recipients."
            var game = new TestGame().Main(1);
            var (one, two) = (game.Put(0, Named("One", 1, 3)), game.Put(0, Named("Two", 1, 3)));
            For(game, 1).Cast(1, Real("Pyroclasm"), "1R");
            For(game, 0).Cast(0, Real("Harm's Way"), "W", At(1));
            game.PassAround();
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.DamageSource), "The source is chosen as it resolves.");
            game.Choose(ChoiceType.DamageSource, "Pyroclasm", 0);
            game.PassAround();
            Assert.That(game.Options, Is.EqualTo(new[] { "2 from Pyroclasm to One", "2 from Pyroclasm to Two", "Divide it" }));
            game.Choose(2);
            game.Choose(game.Options.IndexOf("1"));
            Assert.That((one.DamageMarked, two.DamageMarked, game.Player(1).Life), Is.EqualTo((1, 1, 38)));
        }

        [Test]
        public void HarmsWayKeepsWhatIsLeft()
        {
            // Harm's Way: "If the chosen source would deal just 1 damage [...], Harm's Way's effect will redirect that damage and still have a 'shield' left for another 1 damage from that source."
            var game = new TestGame().Main();
            var pinger = game.Put(1, Named("Pinger", 1, 1, "{0}: This creature deals 1 damage to any target."));
            game.Put(1, Bear);
            For(game, 0).Cast(0, Real("Harm's Way"), "W", At(2));
            game.PassAround();
            game.Choose(ChoiceType.DamageSource, "Pinger", 0);
            // Another source is another matter.
            For(game, 1).Resolve(1, Bolt, "R", At(0));
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((37, 40)));
            for (var i = 0; i < 3; i++) Activate(game, 1, pinger, "deals 1 damage", At(0));
            Assert.That((game.Player(0).Life, game.Player(2).Life), Is.EqualTo((36, 38)));
        }

        [Test]
        public void HarmsWayNoLongerChecksItsTarget()
        {
            // Harm's Way: "After Harm's Way resolves, it no longer checks to see if the target is a legal target."
            var game = new TestGame().Main();
            var (pinger, theirs) = (game.Put(1, Named("Pinger", 1, 1, "{0}: This creature deals 1 damage to any target.")), game.Put(1, Bear));
            For(game, 0).Cast(0, Real("Harm's Way"), "W", On(theirs));
            game.PassAround();
            game.Choose(ChoiceType.DamageSource, "Pinger", 0);
            For(game, 1).Resolve(1, Instant("Target creature gains hexproof until end of turn."), "G", On(theirs));
            Activate(game, 1, pinger, "deals 1 damage", At(0));
            Assert.That((game.Player(0).Life, theirs.DamageMarked), Is.EqualTo((40, 1)));
            // "However, if that permanent or player can't be dealt damage at the time [...], it's dealt to the original recipient."
            For(game, 0).Resolve(0, DestroyIt, "G", On(pinger));
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ShiningShoalCanBeUsedUpInTwoWays()
        {
            // Shining Shoal: "Your opponent casts a spell that deals 1 damage to you and 1 damage to two of your creatures. If you cast Shining Shoal with X = 2, you can have damage to you
            // and one creature redirected to the target, or you could have damage to both creatures redirected."
            var game = new TestGame().Main(1);
            var (one, two) = (game.Put(0, Named("One", 1, 3)), game.Put(0, Named("Two", 1, 3)));
            For(game, 1).Cast(1, Sorcery("~ deals 1 damage to each creature and each player."), "G");
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.GiveMana(0, "CCWW");
            For(game, 0).Cast(0, Real("Shining Shoal"), "", At(1));
            while (game.State.PendingChoice != null) game.Choose(game.State.PendingChoice.Type == ChoiceType.X ? game.Options.FindIndex(o => o.EndsWith("2")) : 0);
            game.PassAround();
            game.Choose(ChoiceType.DamageSource, "Sorcery", 0);
            game.PassAround();
            Assert.That(game.Options.Count, Is.EqualTo(3));
            game.Choose(ChoiceType.ShieldedDamage, "to One");
            game.Choose(ChoiceType.ShieldedDamage, "to Two");
            Assert.That((one.DamageMarked, two.DamageMarked, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((0, 0, 39, 37)));
        }

        [Test]
        public void KorChantAsksForTheSourceAsItResolves()
        {
            // Kor Chant: "You choose the two target creatures as you cast Kor Chant, but you choose the source as it resolves."
            var game = new TestGame().Main();
            var (mine, theirs, other) = (game.Put(0, Named("Mine", 2, 9)), game.Put(1, Named("Theirs", 2, 9)), game.Put(1, Named("Other", 4, 4, "{0}: This creature deals 4 damage to target creature.")));
            For(game, 0).Cast(0, Real("Kor Chant"), "CCW", On(mine), On(theirs));
            Assert.That(game.State.PendingChoice, Is.Null);
            game.PassAround();
            game.Choose(ChoiceType.DamageSource, "Other", 0);
            Activate(game, 1, other, "deals 4 damage", On(mine));
            Activate(game, 1, other, "deals 4 damage", On(mine));
            Assert.That((mine.DamageMarked, theirs.DamageMarked), Is.EqualTo((0, 8)), "All of its damage this turn.");
            For(game, 1).Resolve(1, Bolt, "R", On(mine));
            Assert.That(mine.DamageMarked, Is.EqualTo(3));
        }

        [Test]
        public void NovaPentacleLetsAnOpponentChooseTheTarget()
        {
            // Nova Pentacle: "As the ability resolves, you choose a damage source." The creature is one of an opponent's choice.
            var game = new TestGame(players: 2).Main();
            var (pentacle, mine) = (game.Put(0, Real("Nova Pentacle")), game.Put(0, Named("Mine", 2, 9)));
            game.GiveMana(0, "CCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == pentacle.InstanceId));
            Assert.That((game.State.PendingChoice?.PlayerId ?? 1, game.State.Stack.Count <= 1), Is.EqualTo((1, true)));
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.Target, "Mine", 1);
            game.PassAround();
            game.Put(1, Bear);
            game.Choose(0);
            Assert.That(mine.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void GeneralsRegaliaIsOnlyForTheNextTime()
        {
            var game = new TestGame().Main();
            var (regalia, mine) = (game.Put(0, Real("General's Regalia")), game.Put(0, Named("Mine", 2, 9)));
            var pinger = game.Put(1, Named("Pinger", 1, 1, "{0}: This creature deals 5 damage to any target."));
            game.GiveMana(0, "CCC");
            Activate(game, 0, regalia, "The next time", On(mine));
            game.Choose(ChoiceType.DamageSource, "Pinger", 0);
            Activate(game, 1, pinger, "deals 5 damage", At(0));
            Activate(game, 1, pinger, "deals 5 damage", At(0));
            Assert.That((mine.DamageMarked, game.Player(0).Life), Is.EqualTo((5, 35)));
        }

        [Test]
        public void ReflectDamageGoesBackToWhoeverControlsTheSource()
        {
            var game = new TestGame().Main();
            var mine = game.Put(0, Bear);
            For(game, 1).Cast(1, Bolt, "R", On(mine));
            For(game, 0).Cast(0, Real("Reflect Damage"), "CCCRW");
            game.PassAround();
            game.Choose(ChoiceType.DamageSource, "Lightning Bolt", 0);
            game.PassAround();
            Assert.That((mine.DamageMarked, game.Player(1).Life), Is.EqualTo((0, 37)));
        }

        // ---------------------------------------------------------------- The next time, from every source

        [Test]
        public void GlarecasterTakesAllThatWouldBeDealtAtThatMoment()
        {
            // Glarecaster: "If both you and this card would be dealt damage at the same time, or if either you or this card would be dealt damage from multiple sources at the same time,
            // the redirection will apply to both chunks of damage."
            var game = new TestGame().Main(1);
            var glarecaster = game.Put(0, Real("Glarecaster"));
            var (one, two, three) = (game.Put(1, Named("One", 2, 2)), game.Put(1, Named("Two", 3, 3)), game.Put(1, Named("Three", 4, 4)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((one, At(0)), (two, At(0)), (three, At(0)));
            game.PassAround();
            game.Submit(new DeclareBlockers(0, new BlockDeclaration(glarecaster.InstanceId, one.InstanceId)));
            game.GiveMana(0, "CCCCCW");
            Activate(game, 0, glarecaster, "The next time damage", At(1));
            Damage(game);
            Assert.That((game.Player(0).Life, glarecaster.DamageMarked, game.Player(1).Life), Is.EqualTo((40, 0, 31)));
            For(game, 1).Resolve(1, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37), "Only the next time.");
        }

        [Test]
        public void MirrorwoodTreefolkTakesTheDamageWhenTheTargetIsGone()
        {
            // Mirrorwood Treefolk: "If the target creature is not on the battlefield (or is not a creature) at the time the damage would be redirected, then the damage goes on this card."
            var game = new TestGame().Main();
            var (treefolk, theirs) = (game.Put(0, Real("Mirrorwood Treefolk")), game.Put(1, Bear));
            game.GiveMana(0, "CCRW");
            Activate(game, 0, treefolk, "The next time damage", On(theirs));
            For(game, 0).Resolve(0, DestroyIt, "G", On(theirs));
            For(game, 1).Resolve(1, Shock, "G", On(treefolk));
            Assert.That(treefolk.DamageMarked, Is.EqualTo(2));
        }

        [Test]
        public void MirrorwoodTreefolkTakesTheDamageOfAllBlockers()
        {
            // Mirrorwood Treefolk: "During combat it is possible for multiple sources to damage the Treefolk at one time, in which case damage from all of those sources is redirected."
            var game = new TestGame().Main();
            var treefolk = game.Put(0, Real("Mirrorwood Treefolk"));
            var (one, two) = (game.Put(1, Named("One", 2, 9)), game.Put(1, Named("Two", 3, 9)));
            game.Fight(treefolk, At(1), one, two);
            game.GiveMana(0, "CCRW");
            Activate(game, 0, treefolk, "The next time damage", At(2));
            Damage(game);
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((treefolk.DamageMarked, game.Player(2).Life), Is.EqualTo((0, 35)));
        }

        [Test]
        public void KaronasZealotKeepsTheSecondDamageWithoutTheTarget()
        {
            // Karona's Zealot: "If you choose a 1/1 creature, then Karona's Zealot would be dealt 3 damage, all 3 is dealt instead to the 1/1 creature, which then dies.
            // If Karona's Zealot would be dealt 3 damage again later in the turn, the 1/1 creature is no longer on the battlefield, so the damage is not redirected."
            var game = new TestGame().Main();
            var small = game.Put(1, Named("Small", 1, 1));
            var zealot = game.Put(0, Real("Karona's Zealot"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == zealot.InstanceId);
            Assert.That(cast, Is.Not.Null);
            game.Submit(cast);
            game.ResolveStack();
            Assert.That(zealot.IsFaceDown, Is.True);
            game.GiveMana(0, "CCCWW");
            game.Use(0, zealot, "morph cost");
            game.Say("Small");
            game.ResolveStack();
            For(game, 1).Resolve(1, Bolt, "R", On(zealot));
            Assert.That((small.Zone, zealot.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 0)));
            For(game, 1).Resolve(1, Bolt, "R", On(zealot));
            Assert.That(zealot.DamageMarked, Is.EqualTo(3));
        }

        [Test]
        public void WardOfPietyKeepsWhatTheDamageIs()
        {
            // Ward of Piety: "Your opponent attacks you with Slith Firewalker [...] and you block with a creature enchanted with Ward of Piety. If you activate Ward of Piety, targeting your
            // opponent, the Slith's ability triggers during the combat damage step and it gets a +1/+1 counter. It's still combat damage."
            var game = new TestGame().Main(1);
            var (blocker, ward) = (game.Put(0, Named("Blocker", 0, 4)), game.Put(0, Real("Ward of Piety")));
            ward.AttachedToId = blocker.InstanceId;
            var slith = game.Put(1, Named("Slith", 1, 1, "Haste\nWhenever this creature deals combat damage to a player, put a +1/+1 counter on it."));
            game.Fight(slith, At(0), blocker);
            game.GiveMana(0, "CW");
            Activate(game, 0, ward, "The next 1 damage", At(1));
            Damage(game);
            game.ResolveStack();
            Assert.That((blocker.DamageMarked, game.Player(1).Life, Counters(slith)), Is.EqualTo((0, 39, 1)));
        }

        // ---------------------------------------------------------------- All of the damage

        [Test]
        public void BodyguardsTakeOnlyTheDamageOfUnblockedCreatures()
        {
            // Veteran Bodyguard: "If a creature is blocked but Trample damage is still done to a player, this damage can't be redirected to the Bodyguard."
            var game = new TestGame().Main(1);
            var (guard, wall) = (game.Put(0, Real("Veteran Bodyguard")), game.Put(0, Named("Wall", 0, 1)));
            var (trampler, other) = (game.Put(1, Named("Trampler", 3, 3, "Trample")), game.Put(1, Named("Other", 2, 2)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((trampler, At(0)), (other, At(0)));
            game.PassAround();
            game.Submit(new DeclareBlockers(0, new BlockDeclaration(wall.InstanceId, trampler.InstanceId)));
            Damage(game);
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.Player(0).Life, guard.DamageMarked), Is.EqualTo((38, 2)));
        }

        [Test]
        public void ATappedBodyguardTakesNothing()
        {
            // Veteran Bodyguard: "Damage goes to the Bodyguard as long as he is untapped. This works even if he is blocking."
            foreach (var isTapped in new[] { false, true })
            {
                var game = new TestGame().Main(1);
                var guard = game.Put(0, Real("Veteran Bodyguard"));
                guard.IsTapped = isTapped;
                game.Fight(game.Put(1, Named("Attacker", 2, 2)), At(0));
                Damage(game);
                Assert.That((game.Player(0).Life, guard.DamageMarked), Is.EqualTo(isTapped ? (38, 0) : (40, 2)));
            }
        }

        [Test]
        public void TheRoyalGuardHasToStayForThat()
        {
            // Kjeldoran Royal Guard: "If you activate the ability but Kjeldoran Royal Guard leaves the battlefield before combat damage is dealt, the combat damage from unblocked creatures
            // won't be redirected."
            foreach (var stays in new[] { true, false })
            {
                var game = new TestGame().Main(1);
                var guard = game.Put(0, Real("Kjeldoran Royal Guard"));
                game.Fight(game.Put(1, Named("Attacker", 3, 3)), At(0));
                Activate(game, 0, guard, "unblocked creatures");
                if (!stays) For(game, 1).Resolve(1, DestroyIt, "G", On(guard));
                Damage(game);
                Assert.That((game.Player(0).Life, guard.DamageMarked), Is.EqualTo(stays ? (40, 3) : (37, 0)));
            }
        }

        [Test]
        public void ShimianNightStalkerIsAboutOneAttackerAndAllItsDamage()
        {
            // Shimian Night Stalker: "Can redirect damage from combat and from abilities, but the creature must be attacking before you can use this card's ability."
            var game = new TestGame().Main(1);
            var stalker = game.Put(0, Real("Shimian Night Stalker"));
            var (one, two) = (game.Put(1, Named("One", 2, 2, "{0}: This creature deals 1 damage to target player.")), game.Put(1, Named("Two", 1, 1)));
            game.Attack((one, At(0)), (two, At(0)));
            game.GiveMana(0, "B");
            Activate(game, 0, stalker, "target attacking creature", On(one));
            Activate(game, 1, one, "deals 1 damage", At(0));
            Assert.That((game.Player(0).Life, stalker.DamageMarked), Is.EqualTo((40, 1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(0).Life, stalker.DamageMarked), Is.EqualTo((39, 3)));
        }

        [Test]
        public void MirrorStrikeAndTurnTheTables()
        {
            var game = new TestGame().Main(1);
            var (one, two) = (game.Put(1, Named("One", 2, 9)), game.Put(1, Named("Two", 3, 9)));
            game.Attack((one, At(0)), (two, At(0)));
            game.PassAround();
            if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(0));
            // "All combat damage that would be dealt to you this turn is dealt to target attacking creature instead." and the damage of one of them to its controller.
            For(game, 0).Resolve(0, Real("Mirror Strike"), "CCCW", On(one));
            Damage(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((37, 38)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TurnTheTablesWorksAsLongAsTheCreatureIsThere(bool stays)
        {
            // Turn the Tables: "If the targeted creature isn't on the battlefield when the combat damage would be dealt, the damage isn't redirected.
            // If the targeted creature has been removed from combat but is still on the battlefield, the damage will be redirected."
            var game = new TestGame().Main(1);
            var (one, two) = (game.Put(1, Named("One", 2, 9)), game.Put(1, Named("Two", 3, 9)));
            game.Attack((one, At(0)), (two, At(0)));
            For(game, 0).Resolve(0, Real("Turn the Tables"), "CCCWW", On(one));
            if (stays) Effects(game).RemoveFromCombat(one.InstanceId);
            else For(game, 1).Resolve(1, DestroyIt, "G", On(one));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(0).Life, one.DamageMarked), Is.EqualTo(stays ? (40, 3) : (37, 0)));
        }

        [Test]
        public void TreacherousLinkIsAboutTheControllerOfTheCreature()
        {
            var game = new TestGame().Main();
            var (theirs, link) = (game.Put(1, Bear), game.Put(0, Real("Treacherous Link")));
            link.AttachedToId = theirs.InstanceId;
            For(game, 0).Resolve(0, Bolt, "R", On(theirs));
            Assert.That((theirs.DamageMarked, game.Player(1).Life), Is.EqualTo((0, 37)));
        }

        [Test]
        public void ReverberationAddsUpAllThatASorceryWouldDeal()
        {
            // Reverberation: "If used on a sorcery which does damage to multiple creatures and/or players, it will cause that player to take damage equal to the sum of all damage inflicted."
            var game = new TestGame().Main();
            var bears = new[] { game.Put(1, Bear), game.Put(1, Bear), game.Put(2, Bear) };
            For(game, 0).Cast(0, Real("Pyroclasm"), "1R");
            For(game, 1).Cast(1, Real("Reverberation"), "CCUU", On(game.State.GetCard(game.State.Stack.Last().SourceCardId)));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, bears.Count(b => b.Zone == ZoneType.Battlefield && b.DamageMarked == 0)), Is.EqualTo((34, 3)));
        }

        [Test]
        public void HarshJudgmentIsAboutSpellsOfTheChosenColor()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Harsh Judgment")).ChosenType = "Red";
            For(game, 1).Resolve(1, Bolt, "R", At(0));
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40, 37)));
            For(game, 1).Resolve(1, Shock, "G", At(0));
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((38, 37)), "It is green.");
        }

        [Test]
        public void AegisOfHonorIsOnlyAboutSpells()
        {
            var game = new TestGame().Main();
            var (aegis, pinger) = (game.Put(0, Real("Aegis of Honor")), game.Put(1, Named("Pinger", 1, 1, "{0}: This creature deals 1 damage to any target.")));
            game.GiveMana(0, "C");
            Activate(game, 0, aegis, "The next time");
            Activate(game, 1, pinger, "deals 1 damage", At(0));
            For(game, 1).Resolve(1, Bolt, "R", At(0));
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((39, 37)));
        }

        [Test]
        public void SoltariGuerrillasCanHitACreatureInstead()
        {
            // Soltari Guerrillas: "Regardless of when the ability is activated, it will apply to the defending player at the time Soltari Guerrillas tries to deal combat damage to them."
            var game = new TestGame().Main();
            var (soltari, theirs) = (game.Put(0, Real("Soltari Guerrillas")), game.Put(2, Bear));
            Activate(game, 0, soltari, "The next time", On(theirs));
            game.Fight(soltari, At(1));
            Damage(game);
            Assert.That((game.Player(1).Life, theirs.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void ShieldDancerTurnsTheDamageAgainstItsSource()
        {
            var game = new TestGame().Main(1);
            var (dancer, attacker) = (game.Put(0, Real("Shield Dancer")), game.Put(1, Named("Attacker", 5, 5)));
            game.Attack((attacker, At(0)));
            game.GiveMana(0, "CCWCCW");
            // "If the ability is used twice, [...] it will not result in double damage back from a single attack."
            Activate(game, 0, dancer, "The next time", On(attacker));
            Activate(game, 0, dancer, "The next time", On(attacker));
            game.PassAround();
            game.Submit(new DeclareBlockers(0, new BlockDeclaration(dancer.InstanceId, attacker.InstanceId)));
            Damage(game);
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((dancer.DamageMarked, dancer.Zone, attacker.Zone), Is.EqualTo((0, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void AscentOfTheWorthyStaysWithTheCreature()
        {
            // Ascent of the Worthy: "If another player gains control of the chosen creature after the chapter I/II ability resolves but before your next turn, damage that would be dealt to creatures
            // you control will still be dealt to that creature instead."
            var game = new TestGame().Main();
            var (chosen, other) = (game.Put(0, Named("Chosen", 2, 9)), game.Put(0, Named("Other", 2, 9)));
            For(game, 0).Resolve(0, Real("Ascent of the Worthy"), "CWB");
            game.ResolveStack();
            game.Choose(ChoiceType.Card, "Chosen", 0);
            For(game, 1).Resolve(1, Bolt, "R", On(other));
            Assert.That((chosen.DamageMarked, other.DamageMarked), Is.EqualTo((3, 0)));
            For(game, 2).Resolve(2, Instant("Gain control of target creature."), "G", On(chosen));
            For(game, 1).Resolve(1, Bolt, "R", On(other));
            Assert.That((chosen.DamageMarked, other.DamageMarked), Is.EqualTo((6, 0)));
            For(game, 1).Resolve(1, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37), "It is only about creatures.");
        }

        [Test]
        public void GoblinPsychopathHurtsYouWhenYouLoseTheFlip()
        {
            // Goblin Psychopath: the next time it would deal combat damage, also to a creature.
            for (var before = 0; before < 20; before++)
            {
                var game = new TestGame().Main();
                for (var i = 0; i < before; i++) For(game, 0).Resolve(0, Sorcery("Flip a coin. If you win the flip, scry 0."), "G");
                var (goblin, wall) = (game.Put(0, Real("Goblin Psychopath")), game.Put(1, Named("Wall", 0, 9)));
                game.Fight(goblin, At(1), wall);
                Damage(game);
                if (wall.DamageMarked == 5) continue;
                Assert.That((wall.DamageMarked, game.Player(0).Life), Is.EqualTo((0, 35)));
                return;
            }
            Assert.Fail("Every flip was won.");
        }

        // ---------------------------------------------------------------- Two of them

        [Test]
        public void OfTwoPariahsOneTakesAllOfIt()
        {
            // Pariah: "You choose which redirection effect to apply. You can't divide damage dealt by one source or combat damage dealt by multiple creatures simultaneously."
            var game = new TestGame().Main(1);
            var (one, two) = (game.Put(0, Named("One", 1, 20)), game.Put(0, Named("Two", 1, 20)));
            game.Put(0, Real("Pariah")).AttachedToId = one.InstanceId;
            game.Put(0, Real("Pariah's Shield")).AttachedToId = two.InstanceId;
            var attackers = Enumerable.Range(1, 3).Select(i => game.Put(1, Named("Attacker " + i, i, i))).ToList();
            game.Attack(attackers.Select(a => (a, At(0))).ToArray());
            game.PassAround();
            if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(0));
            Damage(game);
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Count), Is.EqualTo((0, 2)));
            Assert.That(game.State.PendingChoice.Options.Select(o => o.CardId.Value), Is.EquivalentTo(new[] { one.InstanceId, two.InstanceId }), "It is chosen on the table.");
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == two.InstanceId));
            Assert.That((game.State.PendingChoice, one.DamageMarked, two.DamageMarked, game.Player(0).Life), Is.EqualTo(((PendingChoice)null, 0, 6, 40)));
        }

        [Test]
        public void OneOfTwoGiantsGetsTheCountersOfVigor()
        {
            // 616.1: nothing is dealt in either case, but where the damage goes first decides who gets the counters.
            var game = new TestGame().Main(1);
            var (one, two) = (game.Put(0, Real("Palisade Giant")), game.Put(0, Real("Palisade Giant")));
            game.Put(0, Real("Vigor"));
            var attackers = Enumerable.Range(1, 3).Select(i => game.Put(1, Named("Attacker " + i, i, i))).ToList();
            game.Attack(attackers.Select(a => (a, At(0))).ToArray());
            game.PassAround();
            if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(0));
            Damage(game);
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.InsteadOfDamage, 0)));
            Assert.That(game.State.PendingChoice.Options.Select(o => o.CardId.Value), Is.EquivalentTo(new[] { one.InstanceId, two.InstanceId }), "It is chosen on the table.");
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == two.InstanceId));
            Assert.That((game.State.PendingChoice, one.Power, two.Power, game.Player(0).Life), Is.EqualTo(((PendingChoice)null, 2, 8, 40)), "One answer counts for all three.");
        }

        [Test]
        public void NobodyIsAskedWhenAllDamageIsPreventedAnyway()
        {
            var game = new TestGame().Main();
            var wall = game.Put(0, Named("Wall", 1, 20));
            game.Put(0, Real("Pariah")).AttachedToId = wall.InstanceId;
            game.Put(0, Enchantment("Prevent all damage that would be dealt to you."));
            For(game, 1).Resolve(1, Bolt, "R", At(0));
            Assert.That((game.State.PendingChoice, wall.DamageMarked, game.Player(0).Life), Is.EqualTo(((PendingChoice)null, 0, 40)));
        }

        [Test]
        public void TwoRedirectionsOneAfterTheOther()
        {
            // 614.5: each effect gets one chance at the damage. It goes from you to one creature, and what redirects the damage of that creature comes next.
            var game = new TestGame().Main();
            var (mine, link) = (game.Put(0, Named("Mine", 1, 20)), game.Put(1, Real("Treacherous Link")));
            game.Put(0, Real("Pariah")).AttachedToId = mine.InstanceId;
            link.AttachedToId = mine.InstanceId;
            For(game, 1).Resolve(1, Bolt, "R", At(0));
            Assert.That((mine.DamageMarked, game.Player(0).Life), Is.EqualTo((0, 37)), "Pariah has done what it does for this damage.");
        }

        [Test]
        public void APlayerWhoHasLeftTakesNoDamage()
        {
            // 614.9: the damage is not redirected to a player who has left the game.
            var game = new TestGame().Main();
            var pinger = game.Put(1, Named("Pinger", 1, 1, "{0}: This creature deals 1 damage to any target."));
            // The only source is chosen without a question.
            For(game, 0).Resolve(0, Real("Harm's Way"), "W", At(2));
            Assert.That(game.State.PendingChoice, Is.Null);
            game.Submit(new Concede(2));
            Activate(game, 1, pinger, "deals 1 damage", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(39));
        }
    }
}

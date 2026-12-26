using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The rest of the cards with a rule of their own, and whom a creature has to attack (508.1d, 701.15).
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Ox => Creature("Ox", "{4}", 4, 3, "Ox");
        private static CardDefinition Taunt => MockDecks.Card("Taunt", "{R}", "Instant", "Goad target creature.");

        /// <summary>A planeswalker with loyalty 3.</summary>
        private static CardInstance PutWalker(TestGame game, int player, string name)
        {
            var walker = game.Put(player, Walker(name));
            Add(game, walker, "loyalty", 3);
            return walker;
        }

        /// <summary>The players and planeswalkers that a creature is allowed to attack, by name.</summary>
        private static string[] FindWhomToAttack(TestGame game, CardInstance attacker) => LegalActionGenerator.GetPossibleAttacks(game.State, attacker.ControllerId).Where(a => a.AttackerId == attacker.InstanceId)
            .Select(a => a.Target.PlayerId is int id ? game.Player(id).Name : game.State.GetCard(a.Target.CardId.Value).Name).OrderBy(n => n).ToArray();

        private static bool HasToAttack(TestGame game, CardInstance attacker) => ActionRules.GetError(game.State, new DeclareAttackers(attacker.ControllerId))?.Contains(attacker.Name) == true;

        // ---------------------------------------------------------------- Hofri Ghostforge

        [Test]
        public void HofriTurnsTheDeadIntoSpirits()
        {
            var game = Start(2);
            game.Put(0, Real("Hofri Ghostforge"));
            var angel = game.Put(0, Angel);
            game.Resolve(0, Murder, "B", On(angel));
            Finish(game);
            // "Any enters-the-battlefield abilities of the copied creature will trigger when the token enters the battlefield."
            var token = FindAll(game, 0, "Angel").Single();
            Assert.That((angel.Zone, token.IsToken, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, true, 43)));
            Assert.That((token.Power, token.Toughness, token.Effective.HasType("Spirit"), token.Effective.HasType("Angel")), Is.EqualTo((5, 5, true, true)));
            Assert.That(new[] { Keyword.Flying, Keyword.Trample, Keyword.Haste }.All(token.HasKeyword), Is.True);

            // The token is not a nontoken creature, so nothing comes after it.
            game.Resolve(0, Murder, "B", On(token));
            Finish(game);
            Assert.That((angel.Zone, FindAll(game, 0, "Angel").Count), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void EachSpiritOfHofriKnowsItsOwnCard()
        {
            var game = Start(2);
            game.Put(0, Real("Hofri Ghostforge"));
            var (bear, ox) = (game.Put(0, TestGame.Bear), game.Put(0, Ox));
            game.Resolve(0, Murder, "B", On(bear));
            Finish(game);
            game.Put(0, Real("Anointed Procession"));
            game.Resolve(0, Murder, "B", On(ox));
            Finish(game);
            var tokens = FindAll(game, 0, "Ox");
            Assert.That((FindAll(game, 0, "Bear").Count, tokens.Count), Is.EqualTo((1, 2)));

            // A copy of a Spirit token has the triggered ability too, but it will not return the card.
            game.Resolve(0, Mirror, "U", On(tokens[0]));
            Finish(game);
            var copies = FindAll(game, 0, "Ox").Except(tokens).ToList();
            Assert.That((copies.Count, copies[0].Effective.HasType("Spirit"), copies[0].Effective.Triggers.Count()), Is.EqualTo((2, true, 1)));
            game.Resolve(0, Murder, "B", On(copies[0]));
            Finish(game);
            Assert.That((bear.Zone, ox.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));

            // "The exiled card will be returned to the graveyard if any of them leaves the battlefield."
            game.Resolve(0, Unsummon, "U", On(tokens[1]));
            Finish(game);
            Assert.That((bear.Zone, ox.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
            game.Resolve(0, Murder, "B", On(tokens[0]));
            Finish(game);
            Assert.That((bear.Zone, ox.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void HofriNeedsTheCard()
        {
            var game = Start(2);
            var hofri = game.Put(0, Real("Hofri Ghostforge"));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Murder, "B", On(bear));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            // "If you can't exile the card, perhaps because another effect moved the card before the triggered ability started resolving, you won't create a token."
            game.Resolve(0, Recall, "U", On(bear));
            Finish(game);
            Assert.That((bear.Zone, FindAll(game, 0, "Bear").Count), Is.EqualTo((ZoneType.Hand, 0)));

            // One that dies together with Hofri still becomes a Spirit, and the copy is what the creature was on the battlefield.
            game.Put(1, Angel);
            var clone = game.Resolve(0, Real("Clone"), "UCCC");
            game.Say("Angel");
            game.ResolveStack();
            game.Resolve(0, Wave(5), "R");
            Finish(game);
            var token = FindAll(game, 0, "Angel").Single();
            Assert.That((hofri.Zone, clone.Zone, token.IsToken), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, true)));
            Assert.That((token.Power, token.Effective.HasType("Spirit"), token.HasKeyword(Keyword.Haste)), Is.EqualTo((4, true, false)));
        }

        [Test]
        public void WhatASpiritExilesItselfIsSomethingElse()
        {
            // The two abilities of Skyclave Apparition are linked to each other, and those of Hofri to each other (607.2).
            var game = Start(2);
            game.Put(0, Real("Hofri Ghostforge"));
            var apparition = game.Put(0, Real("Skyclave Apparition"));
            game.Resolve(0, Murder, "B", On(apparition));
            Finish(game);
            var token = FindAll(game, 0, apparition.Name).Single();
            Assert.That(apparition.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, Unsummon, "U", On(token));
            Finish(game);
            // The Apparition itself was not exiled by its own ability, so nobody gets an Illusion for it.
            Assert.That((apparition.Zone, game.State.Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Graveyard, 0)));

            var other = game.Put(0, Real("Skyclave Apparition"));
            game.Resolve(0, Murder, "B", On(other));
            var rock = game.Put(1, Rock);
            Answer(game, "Rock");
            Assert.That((other.Zone, rock.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.Resolve(0, Murder, "B", On(FindAll(game, 0, other.Name).Single()));
            Finish(game);
            // Only its own card goes to the graveyard, and only the Rock counts for the Illusion.
            Assert.That((other.Zone, rock.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile)));
            var illusion = game.Player(1).Battlefield.Single(c => c.IsToken);
            Assert.That((illusion.Power, illusion.Effective.HasType("Illusion")), Is.EqualTo((2, true)));
        }

        // ---------------------------------------------------------------- Tranquil Frillback

        [Test]
        public void TranquilFrillbackDoesAsMuchAsIsPaid()
        {
            var game = Start(2);
            var rock = game.Put(1, Rock);
            var dead = game.Put(1, TestGame.Bear, ZoneType.Graveyard);
            game.Resolve(0, Real("Tranquil Frillback"), "GCC");
            // "Tranquil Frillback's triggered ability goes on the stack with no targets and no modes chosen."
            Assert.That((game.State.Stack.Count, game.State.Stack.Single().Targets.Count), Is.EqualTo((1, 0)));
            game.GiveMana(0, "GGC");
            game.PassAround();
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("up to 3 times"));
            game.Say("Pay");
            game.Say("Pay");
            // There is no green mana left for a third time, so nobody asks.
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.Mode));
            Answer(game, "Destroy target artifact", "4 life", "Rock", "Done");
            Assert.That((rock.Zone, dead.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 44)));
        }

        [Test]
        public void TranquilFrillbackForNothing()
        {
            var game = Start(2);
            game.Put(1, Rock);
            game.Resolve(0, Real("Tranquil Frillback"), "GCC");
            game.GiveMana(0, "GGG");
            game.PassAround();
            game.Say("Don't pay");
            Assert.That((game.State.PendingChoice, game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo(((PendingChoice)null, 0, 3)));
        }

        // ---------------------------------------------------------------- Whom a creature has to attack

        [Test]
        public void AGoadedCreatureAttacksAPlayer()
        {
            // "It must attack a player other than the controller of the spell or ability that goaded it if able."
            var game = Start(3);
            var ox = game.Put(0, Ox);
            PutWalker(game, 1, "Uno");
            PutWalker(game, 2, "Duo");
            game.Pass();
            game.Resolve(1, Taunt, "R", On(ox));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That(FindWhomToAttack(game, ox), Is.EqualTo(new[] { "P2" }));
            Assert.That(HasToAttack(game, ox), Is.True);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(ox.InstanceId, At(1))), "has to attack P2");
        }

        [Test]
        public void ACreatureGoadedByAllAttacksAnyPlayer()
        {
            // "The creature must attack an opponent (rather than a planeswalker or battle), but you choose which opponent it attacks."
            var game = Start(3);
            var ox = game.Put(0, Ox);
            PutWalker(game, 1, "Uno");
            game.Pass();
            game.Resolve(1, Taunt, "R", On(ox));
            game.Pass();
            game.Pass();
            game.Resolve(2, Taunt, "R", On(ox));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That(FindWhomToAttack(game, ox), Is.EqualTo(new[] { "P1", "P2" }));
        }

        [Test]
        public void NobodyPaysForAGoadedCreature()
        {
            // "If there's a cost associated with having a creature attack a player, its controller isn't forced to pay that cost, so it doesn't have to attack that player."
            var game = Start(3);
            var ox = game.Put(0, Ox);
            PutWalker(game, 2, "Duo");
            game.Put(2, Real("Ghostly Prison"));
            game.Pass();
            game.Resolve(1, Taunt, "R", On(ox));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That(FindWhomToAttack(game, ox), Is.EqualTo(new[] { "Duo", "P1", "P2" }));
            Assert.That(HasToAttack(game, ox), Is.True, "It can attack P1 for nothing.");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<DeclareAttackers>().First().Attacks.Single().Target, Is.EqualTo(At(1)));
        }

        [Test]
        public void AttacksThatCostTheSameHaveToGoToTheRightPlayer()
        {
            // "But if there's a cost associated with Territorial Hellkite attacking at all, Territorial Hellkite has to attack the chosen player or not attack."
            var game = Start(3);
            var ox = game.Put(0, Ox);
            game.Put(1, Real("Ghostly Prison"));
            game.Put(2, Real("Ghostly Prison"));
            game.Pass();
            game.Resolve(1, Taunt, "R", On(ox));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That(FindWhomToAttack(game, ox), Is.EqualTo(new[] { "P2" }));
            Assert.That(HasToAttack(game, ox), Is.False);
        }

        [Test]
        public void ACreatureThatHasToAttackCanFindOnlyAPlaneswalker()
        {
            // "If the creature can't attack any of those players but could otherwise attack, it must attack a planeswalker an opponent controls."
            var game = Start(2);
            var ox = game.Put(1, Ox);
            var walker = PutWalker(game, 0, "Uno");
            game.Put(0, Real("Ghostly Prison"));
            game.Resolve(0, Taunt, "R", On(ox));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(HasToAttack(game, ox), Is.True);
            // Bots know that, too.
            game.Submit(new BasicBot(1).Choose(game.State));
            Assert.That(game.State.Combat.Attackers.Single().Target, Is.EqualTo(On(walker)));
        }

        [Test]
        public void OnlyTheOneThatHasToAttackMayAttackAlone()
        {
            // The example of rule 508.1d.
            var game = Start(2);
            var (bear, ox) = (game.Put(0, TestGame.Bear), game.Put(0, Ox));
            game.Put(1, Real("Silent Arbiter"));
            game.Pass();
            game.Resolve(1, Taunt, "R", On(ox));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That(FindAttackError(game, 0), Is.Not.Null);
            Assert.That(FindAttackError(game, 0, (bear, At(1))), Is.Not.Null);
            Assert.That(FindAttackError(game, 0, (bear, At(1)), (ox, At(1))), Is.Not.Null);
            Assert.That(FindAttackError(game, 0, (ox, At(1))), Is.Null);
        }

        // ---------------------------------------------------------------- Territorial Hellkite

        [Test]
        public void TerritorialHellkiteAttacksAllInTurn()
        {
            var game = Start(3);
            var hellkite = game.Put(0, Real("Territorial Hellkite"));
            PutWalker(game, 1, "Uno");
            PutWalker(game, 2, "Duo");
            string last = null;
            for (var i = 0; i < 4; i++)
            {
                game.AdvanceTo(TurnStep.DeclareAttackers, 0);
                var whom = FindWhomToAttack(game, hellkite).Single();
                Assert.That((HasToAttack(game, hellkite), whom == last, whom.StartsWith("P")), Is.EqualTo((true, false, true)));
                game.Attack((hellkite, At(whom == "P1" ? 1 : 2)));
                last = whom;
                game.AdvanceTo(TurnStep.PostcombatMain, 0);
            }
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((28, 28)));
        }

        [Test]
        public void TerritorialHellkiteRestsWhenNobodyIsLeft()
        {
            var game = Start(2);
            var hellkite = game.Put(0, Real("Territorial Hellkite"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((hellkite, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((hellkite.IsTapped, game.Player(1).Life), Is.EqualTo((true, 34)));

            // "If Territorial Hellkite didn't attack during your last combat, most likely because it was tapped or you didn't control it at that time, then any opponent can be chosen at random."
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((hellkite.IsTapped, HasToAttack(game, hellkite)), Is.EqualTo((false, true)));
            game.Attack((hellkite, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);

            // It is another object after it was away.
            game.Resolve(0, Blink, "W", On(hellkite));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((hellkite.IsTapped, HasToAttack(game, hellkite)), Is.EqualTo((false, true)));
        }

        [Test]
        public void TerritorialHellkiteInAnotherCombatOfTheTurn()
        {
            var game = Start(3);
            var hellkite = game.Put(0, Real("Territorial Hellkite"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            var first = FindWhomToAttack(game, hellkite).Single();
            game.Attack((hellkite, At(first == "P1" ? 1 : 2)));
            // It is tapped in the second combat, but somebody is chosen all the same.
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.Resolve(0, MockDecks.Card("Fury", "{R}", "Sorcery", "Untap all creatures you control. After this phase, there is an additional combat phase followed by an additional main phase."), "R");
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That(FindWhomToAttack(game, hellkite), Is.EqualTo(new[] { first == "P1" ? "P2" : "P1" }), "What the first combat asked for is over.");
        }

        [Test]
        public void TerritorialHellkiteAndWhoeverGoadsIt()
        {
            var game = Start(3);
            var hellkite = game.Put(0, Real("Territorial Hellkite"));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game);
            var chosen = int.Parse(hellkite.Effective.Keywords.Single(k => k.StartsWith("Attacks player")).Split(' ').Last());
            // It has to attack that player, and somebody other than that player: one of the two is as good as the other.
            game.State.GetPlayer(chosen);
            while (game.State.PriorityPlayerId != chosen) game.Pass();
            game.Resolve(chosen, Taunt, "R", On(hellkite));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((FindWhomToAttack(game, hellkite), HasToAttack(game, hellkite)), Is.EqualTo((new[] { "P1", "P2" }, true)));
        }

        // ---------------------------------------------------------------- Omnath, Locus of All

        /// <summary>Goes to the next main phase of player 0 with this card on top, and lets the ability of Omnath resolve.</summary>
        private static CardInstance ShowToOmnath(TestGame game, string cost, string text = "", string type = "Creature — Bear")
        {
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var card = game.PutOnTop(0, MockDecks.Card("Blend", cost, type, text, 2, 2));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "It is not a mana ability.");
            game.PassAround();
            return card;
        }

        private static string Pool(TestGame game) => string.Concat("WUBRGC".SelectMany((c, i) => Enumerable.Repeat(c, game.Player(0).ManaPool[(ManaType)i])));

        [Test]
        public void OmnathMakesManaOfTheColorsOfACard()
        {
            var game = Start(2);
            game.Put(0, Real("Omnath, Locus of All"));
            foreach (var (cost, answers, mana) in new[]
            {
                ("{1}{R}{R}{R}", new[] { "Reveal" }, "RRR"), ("{R/G}{G}{G/W}", new[] { "Reveal", "{W}", "{R}", "{R}" }, "WRR"), ("{4}{U}{R}{W}", new[] { "Reveal", "{U}", "{R}", "{W}" }, "WUR")
            })
            {
                var card = ShowToOmnath(game, cost);
                game.Say(answers);
                Assert.That((card.Zone, Pool(game), game.State.PendingChoice), Is.EqualTo((ZoneType.Hand, mana, (PendingChoice)null)), cost);
                game.Player(0).ManaPool.Clear();
            }

            // Not revealed, it goes to the hand without mana. So does a card with fewer symbols, about which nobody is asked.
            var hidden = ShowToOmnath(game, "{W}{U}{B}{R}{G}");
            game.Say("Keep");
            Assert.That((hidden.Zone, Pool(game)), Is.EqualTo((ZoneType.Hand, "")));
            var plain = ShowToOmnath(game, "{7}{G}{G}");
            Assert.That((plain.Zone, Pool(game), game.State.PendingChoice), Is.EqualTo((ZoneType.Hand, "", (PendingChoice)null)));

            // A card without colors has three colored symbols all the same, but its colors are none.
            var devoid = ShowToOmnath(game, "{U}{U}{U}", "Devoid", "Creature — Eldrazi");
            game.Say("Reveal");
            Assert.That((devoid.Zone, Pool(game)), Is.EqualTo((ZoneType.Hand, "")));
        }

        [Test]
        public void OmnathTurnsUnspentManaBlack()
        {
            var game = Start(2);
            var omnath = game.Put(0, Real("Omnath, Locus of All"));
            game.GiveMana(0, "WGR");
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Assert.That(Pool(game), Is.EqualTo("BBB"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(Pool(game), Is.EqualTo("BBB"));
            // "Once Omnath leaves your control, you'll have until the end of the current step or phase to spend the mana before it is lost."
            game.Resolve(1, Murder, "B", On(omnath));
            Assert.That(Pool(game), Is.EqualTo("BBB"));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 1);
            Assert.That(Pool(game), Is.Empty);
        }

        // ---------------------------------------------------------------- Comet, Stellar Pup

        /// <summary>Uses the ability of Comet with this roll.</summary>
        private static void Roll(TestGame game, CardInstance comet, int number)
        {
            game.LoadDice(6, number);
            Loyalty(game, comet, 0);
            game.PassAround();
        }

        [Test]
        public void CometBringsSquirrels()
        {
            foreach (var number in new[] { 1, 2 })
            {
                var game = Start(2);
                var comet = game.Put(0, Real("Comet, Stellar Pup"));
                Roll(game, comet, number);
                var squirrels = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
                Assert.That((comet.Loyalty, squirrels.Count, squirrels.All(s => s.HasKeyword(Keyword.Haste) && s.Effective.HasType("Squirrel"))), Is.EqualTo((7, 2, true)));
                game.AssertRejected(new ActivateAbility(0, comet.InstanceId, 0), "");
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Assert.That(squirrels.Any(s => s.HasKeyword(Keyword.Haste)), Is.False);
            }
        }

        [Test]
        public void CometFetchesACard()
        {
            var game = Start(2);
            var comet = game.Put(0, Real("Comet, Stellar Pup"));
            // "If you roll a 3 but there aren't any cards with mana value 2 or less in your graveyard, you'll just remove one loyalty counter from Comet."
            var ox = game.Put(0, Ox, ZoneType.Graveyard);
            Roll(game, comet, 3);
            Assert.That((comet.Loyalty, ox.Zone, game.State.PendingChoice), Is.EqualTo((4, ZoneType.Graveyard, (PendingChoice)null)));

            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var (bear, bolt) = (game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(0, Bolt, ZoneType.Graveyard));
            Roll(game, comet, 3);
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Bear", "Bolt" }));
            game.Say("Bolt");
            Assert.That((comet.Loyalty, bear.Zone, bolt.Zone), Is.EqualTo((3, ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void CometBitesWithoutATarget()
        {
            // "None of Comet's abilities require a target. All choices for cards, creatures, or players are made as the abilities resolve."
            var game = Start(2);
            var comet = game.Put(0, Real("Comet, Stellar Pup"));
            var troll = game.Put(1, MockDecks.Card("Troll", "{G}", "Creature — Troll", "Hexproof", 5, 5));
            Roll(game, comet, 4);
            Assert.That(game.Options, Is.EquivalentTo(new[] { "P0", "P1", "Troll" }));
            game.Say("Troll");
            Assert.That((comet.Loyalty, troll.Zone), Is.EqualTo((3, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Roll(game, comet, 5);
            game.Say("P1");
            Assert.That((comet.Loyalty, game.Player(1).Life), Is.EqualTo((1, 37)));

            // "If you roll a 4 or 5 while Comet has one loyalty counter on him, Comet will deal 1 damage to a creature or player and then that loyalty counter will be removed."
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Roll(game, comet, 4);
            game.Say("P1");
            Assert.That((comet.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 36)));
        }

        [Test]
        public void CometGoesOnTwoMoreTimes()
        {
            var game = Start(2);
            var comet = game.Put(0, Real("Comet, Stellar Pup"));
            // "In some unusual cases, Comet may gain loyalty abilities other than the one he normally has. In those cases, the effect of rolling a 6 applies only to his normal ability."
            game.Put(0, Real("Ichormoon Gauntlet"));
            Roll(game, comet, 6);
            Assert.That(comet.Loyalty, Is.EqualTo(6));
            Assert.That((CanUse(game, 0, comet, "Roll"), CanUse(game, 0, comet, "Proliferate")), Is.EqualTo((true, false)));
            Roll(game, comet, 1);
            Assert.That((comet.Loyalty, CanUse(game, 0, comet, "Roll")), Is.EqualTo((8, true)));
            // The two times of another 6 come on top.
            Roll(game, comet, 6);
            Assert.That(CanUse(game, 0, comet, "Roll"), Is.True);
            Roll(game, comet, 1);
            Assert.That(CanUse(game, 0, comet, "Roll"), Is.True);
            Roll(game, comet, 1);
            Assert.That((comet.Loyalty, CanUse(game, 0, comet, "Roll")), Is.EqualTo((13, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((CanUse(game, 0, comet, "Roll"), CanUse(game, 0, comet, "Proliferate")), Is.EqualTo((true, true)));
            Roll(game, comet, 1);
            Assert.That(CanUse(game, 0, comet, "Roll"), Is.False);
        }
    }
}

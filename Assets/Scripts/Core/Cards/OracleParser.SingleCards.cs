using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of texts that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Whole texts that only one card has, or very few. The keys are the official text after Normalize, so any other wording
    // stays unsupported and is reported as such.
    internal sealed partial class OracleParser
    {
        /// <summary>Several sentences that are understood, one after the other. They replace a wording that is not.</summary>
        private Effect Steps(params string[] texts) => new Sequence(texts.Select(text => ParseEffect(text) ?? throw new FormatException(text)).ToArray());

        /// <summary>What "target creature you control" and the like mean. It adds the target.</summary>
        private CardSet Aim(string text) => ParseCards(text) ?? throw new FormatException(text);

        private CardFilter Kind(string text) => ParsePermanents(text) ?? throw new FormatException(text);

        /// <summary>Reads a line that is understood, in place of one that is not.</summary>
        private void Read(string line)
        {
            if (!TryLine(line)) throw new FormatException(line);
        }

        /// <summary>For a script that is done before it asks anything.</summary>
        private static IEnumerable<ChoiceRequest> NoQuestions => Enumerable.Empty<ChoiceRequest>();

        private Effect Run(Func<EffectContext, IEnumerable<ChoiceRequest>> script, params TargetSpec[] targets)
        {
            foreach (var target in targets) _scope.Targets.Add(target);
            return new Script(script);
        }

        private void When(string line, TriggerCondition when, Effect effect, Condition condition = null) =>
            _behavior.Triggers.Add(new TriggeredAbility(line, when, new Mode(line, effect, _scope.Targets.ToArray())) { Condition = condition });

        private void Always(string line, RuleChange rule, Condition condition = null) => _behavior.Statics.Add(new StaticAbility(line) { Rule = rule, Condition = condition });

        private void Always(string line, CardFilter cards, Modification change) =>
            _behavior.Statics.Add(new StaticAbility(line) { AppliesTo = TriggerSubject.Matching, Cards = cards, Change = change });

        private static CardFilter Such(string text, Func<CardInstance, EffectContext, bool> fits, params string[] types) => new CardFilter(text, types) { Where = fits };

        /// <summary>Whether a creature attacks the controller of the ability or a planeswalker of theirs.</summary>
        private static bool AttacksYou(CardInstance card, EffectContext c) => c.State.Combat?.Attackers.Any(a => a.CardId == card.InstanceId &&
            (a.Target.PlayerId == c.ControllerId || (a.Target.CardId is int id && c.State.GetCard(id).ControllerId == c.ControllerId))) == true;

        /// <summary>"Up to one target creature card from that player's graveyard", for each opponent.</summary>
        private CardSet AimAtEachGraveyard(string what, CardFilter filter)
        {
            var start = _scope.Targets.Count;
            for (var i = 1; i <= 3; i++)
            {
                var number = i;
                _scope.Targets.Add(Optional(new TargetSpec($"up to one {what} from the graveyard of opponent {i}", Such(what,
                    (card, c) => card.OwnerId == (c.ControllerId + number) % c.State.Players.Count && card.OwnerId != c.ControllerId && filter.Matches(card, c)), ZoneType.Graveyard)));
            }
            return new CardSet("those cards", c => Enumerable.Range(start, 3).SelectMany(i => CardSet.Target(i).Find(c)).ToList());
        }

        // ---------------------------------------------------------------- What spells and abilities do

        private static readonly Dictionary<string, Func<OracleParser, Effect>> SingleTexts = new Dictionary<string, Func<OracleParser, Effect>>(StringComparer.OrdinalIgnoreCase)
        {
            // Rooms of dungeons
            ["exile the top two cards of your library. You may play them."] = p => p.Steps("exile the top two cards of your library. You may play them for as long as they remain exiled."),
            ["draw three cards and reveal them. You may cast one of them without paying its mana cost."] = p => p.Run(DungeonScripts.DrawAndCast),
            ["reveal the top ten cards of your library. Put a creature card from among them onto the battlefield with three +1/+1 counters on it. It gains hexproof until your next turn. Then shuffle."] = p => p.Run(DungeonScripts.Throne),
            // Springheart Nantuko
            ["you may pay {1}{G} if ~ is attached to a creature you control. If you do, create a token that's a copy of that creature. If you didn't create a token this way, create a 1/1 green Insect creature token."] = p =>
            {
                var insect = p.Steps("create a 1/1 green Insect creature token.");
                return p.Run(c => SingleCards.CopyHostOrElse(c, ManaCost.Parse("{1}{G}"), insect));
            },
            // Braids, Arisen Nightmare
            ["you may sacrifice an artifact, creature, enchantment, land, or planeswalker. If you do, each opponent may sacrifice a permanent of their choice that shares a card type with it. For each opponent who doesn't, that player loses 2 life and you draw a card."]
                = p => p.Run(SingleCards.Braids),
            // Forgotten Ancient
            ["you may move any number of +1/+1 counters from ~ onto other creatures."] = p => p.Run(SingleCards.MoveAnyCounters),
            // Ripples of Undeath
            ["mill three cards. Then you may pay {1} and 3 life. If you do, put a card from among those cards into your hand."] = p => new Sequence(new Mill(PlayerSet.You, 3) { SelectsCards = true },
                new OptionalMay("Pay {1} and 3 life to put one of the milled cards into your hand?", new Script(c => SingleCards.PutMilledIntoHand(c, _ => true, 1, false))) { Cost = new Cost { Mana = ManaCost.Parse("{1}"), Life = 3 } }),
            // Smuggler's Surprise
            ["Mill four cards. You may put up to two creature and/or land cards from among the milled cards into your hand."] = p => new Sequence(new Mill(PlayerSet.You, 4) { SelectsCards = true },
                new Script(c => SingleCards.PutMilledIntoHand(c, o => o.Face.IsCreature || o.Face.IsLand, 2, true))),
            ["You may put up to two creature cards from your hand onto the battlefield."] = p => new Sequence(new ChooseCards(PlayerSet.You, CardFilter.Creature, ZoneType.Hand, 2) { IsUpTo = true }, new MoveToZone(CardSet.Selected, ZoneType.Battlefield) { UnderYourControl = true }),
            // Return the Favor
            ["Copy target instant spell, sorcery spell, activated ability, or triggered ability. You may choose new targets for the copy."] = p =>
            {
                p._scope.Targets.Add(new TargetSpec("target instant spell, sorcery spell, activated ability, or triggered ability", new CardFilter("instant or sorcery spell", "Instant", "Sorcery"), ZoneType.Stack) { Abilities = (_, __) => true });
                var index = p._scope.Targets.Count - 1;
                return new CopyOnStack(c => StackTargets.Find(c, index)) { MayChooseTargets = true };
            },
            // Conduit of Worlds
            ["Choose target nonland permanent card in your graveyard. If you haven't cast a spell this turn, you may cast that card. If you do, you can't cast additional spells this turn."] = p =>
            {
                var card = p.Aim("target nonland permanent card in your graveyard");
                return new Conditional(new Condition("you haven't cast a spell this turn", c => !c.State.History.Any(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId)),
                    new Sequence(new Act(c => c.LastAmount = 0), new CastNow(card) { IsFree = false }, new Conditional(new Condition("you cast it", c => c.LastAmount > 0),
                        new ChangeRules(new[] { new StaticAbility("You can't cast additional spells this turn.") { Rule = new RuleChange(RuleType.CannotCast) { Player = Side.You } } }, Duration.EndOfTurn))));
            },
            // Tibalt's Trickery
            ["Counter target spell. Choose 1, 2, or 3 at random. Its controller mills that many cards, then exiles cards from the top of their library until they exile a nonland card with a different name than that spell. They may cast that card without paying its mana cost. Then they put the exiled cards on the bottom of their library in a random order."]
                = p => p.Run(SingleCards.TibaltsTrickery, TargetSpec.Spell()),
            // Archdruid's Charm
            ["Search your library for a creature or land card and reveal it. Put it onto the battlefield tapped if it's a land card. Otherwise, put it into your hand. Then shuffle."] = p => p.Run(SingleCards.FindLandOrCreature),
            // Liliana, Dreadhorde General
            ["Each opponent chooses a permanent they control of each permanent type and sacrifices the rest."] = p => p.Run(SingleCards.KeepOneOfEachType),
            // Etali, Primal Conqueror
            ["each player exiles cards from the top of their library until they exile a nonland card. You may cast any number of spells from among the nonland cards exiled this way without paying their mana costs."] = p => p.Run(SingleCards.Etali),
            // Plargg and Nassari
            ["each player exiles cards from the top of their library until they exile a nonland card. An opponent chooses a nonland card exiled this way. You may cast up to two spells from among the other cards exiled this way without paying their mana costs."] = p => p.Run(SingleCards.PlarggAndNassari),
            // Loot, Exuberant Explorer
            ["Look at the top six cards of your library. You may reveal a creature card with mana value less than or equal to the number of lands you control from among them and put it onto the battlefield. Put the rest on the bottom in a random order."] = p =>
                new TakeFromTop(6, Such("creature card with mana value no greater than your number of lands", (o, c) => o.ManaValue <= c.Controller.Battlefield.Count(l => l.Effective.HasType("Land")), "Creature"), 1) { Destination = ZoneType.Battlefield, IsOptional = true, IsRandom = true },
            // Breach the Multiverse
            ["Each player mills ten cards. For each player, choose a creature or planeswalker card in that player's graveyard. Put those cards onto the battlefield under your control. Then each creature you control becomes a Phyrexian in addition to its other types."]
                = p => p.Run(SingleCards.BreachTheMultiverse),
            // Tainted Pact
            ["Exile the top card of your library. You may put that card into your hand unless it has the same name as another card exiled this way. Repeat this process until you put a card into your hand or you exile two cards with the same name, whichever comes first."] = p => p.Run(SingleCards.TaintedPact),
            // Demonic Consultation
            ["Choose a card name. Exile the top six cards of your library, then reveal cards from the top of your library until you reveal a card with the chosen name. Put that card into your hand and exile all other cards revealed this way."] = p => p.Run(SingleCards.DemonicConsultation),
            // Tempt with Discovery, Tempt with Reflections, Tempt with Bunnies and Tempt with Vengeance
            ["Search your library for a land card and put it onto the battlefield. Each opponent may search their library for a land card and put it onto the battlefield. For each opponent who searches a library this way, search your library for a land card and put it onto the battlefield. Then each player who searched a library this way shuffles."]
                = p => p.Run(SingleCards.TemptWithDiscovery),
            ["Choose target creature you control. Create a token that's a copy of that creature. Each opponent may create a token that's a copy of that creature. For each opponent who does, create a token that's a copy of that creature."] = p =>
            {
                var original = p.Aim("target creature you control");
                return p.Run(c => SingleCards.Tempt(c, $"create a token that's a copy of {original.Find(c).FirstOrDefault()?.Name}?", new CreateTokenCopy(original, 1, PlayerSet.Deciding)));
            },
            ["Draw a card and create a 1/1 white Rabbit creature token. Then each opponent may draw a card and create a 1/1 white Rabbit creature token. For each opponent who does, you draw a card and you create a 1/1 white Rabbit creature token."]
                = p => p.Run(c => SingleCards.Tempt(c, "draw a card and create a 1/1 Rabbit?", new Sequence(new DrawCards(PlayerSet.Deciding, 1), new CreateToken(Tokens.Creature("Rabbit", 1, 1, new[] { "W" }), 1, PlayerSet.Deciding)))),
            ["Create X 1/1 red Elemental creature tokens with haste. Each opponent may create X 1/1 red Elemental creature tokens with haste. For each opponent who does, create X 1/1 red Elemental creature tokens with haste."] = p =>
            {
                p._scope.UsesX = true;
                return p.Run(c => SingleCards.Tempt(c, $"create {c.X} 1/1 Elementals with haste?", new CreateToken(Tokens.Creature("Elemental", 1, 1, new[] { "R" }, "Haste"), Amount.X, PlayerSet.Deciding)));
            },
            // Sword of Hearth and Home
            ["exile up to one target creature you own, then search your library for a basic land card. Put both cards onto the battlefield under your control, then shuffle."]
                = p => p.Run(SingleCards.SwordOfHearthAndHome, Optional(new TargetSpec("up to one target creature you own", Such("creature you own", (o, c) => o.OwnerId == c.ControllerId, "Creature")))),
            // Myr Battlesphere
            ["you may tap X untapped Myr you control. If you do, ~ gets +X/+0 until end of turn and deals X damage to the player or planeswalker it's attacking."] = p => p.Run(SingleCards.MyrBattlesphere),
            // Chain of Vapor
            ["Return target nonland permanent to its owner's hand. Then that permanent's controller may sacrifice a land of their choice. If the player does, they may copy ~ and may choose a new target for that copy."] = p => { p.Aim("target nonland permanent"); return p.Run(SingleCards.ChainOfVapor); },
            // Tezzeret, Cruel Captain
            ["put three +1/+1 counters on target artifact you control. If it's not a creature, it becomes a 0/0 Robot artifact creature."] = p =>
            {
                var steps = p.Steps("put three +1/+1 counters on target artifact you control.");
                var card = CardSet.Target(p._scope.Targets.Count - 1);
                return new Sequence(steps, new Conditional(new Condition("it's not a creature", c => card.Find(c).All(o => !o.IsCreature)),
                    new ChangeUntilEot(card, _ => new Modification { AddTypes = new[] { "Creature", "Robot" }, SetPower = 0, SetToughness = 0 }) { Duration = Duration.Permanent }));
            },
            // Charismatic Conqueror
            ["they may tap that permanent. If they don't, you create a 1/1 white Vampire creature token with lifelink."] = p => p.Run(c => SingleCards.TapOrToken(c, Tokens.Creature("Vampire", 1, 1, new[] { "W" }, "Lifelink"))),
            // Ram Through
            ["Target creature you control deals damage equal to its power to target creature you don't control. If the creature you control has trample, excess damage is dealt to that creature's controller instead."] = p =>
            {
                p.Aim("target creature you control");
                p.Aim("target creature you don't control");
                return new Act(SingleCards.RamThrough);
            },
            // Ugin, the Ineffable
            ["Exile the top card of your library face down and look at it. Create a 2/2 colorless Spirit creature token. When that token leaves the battlefield, put the exiled card into your hand."] = p => p.Run(c => SingleCards.UginTheIneffable(c, Tokens.Creature("Spirit", 2, 2, new string[0]))),
            // Ugin, Eye of the Storms
            ["Search your library for any number of colorless nonland cards, exile them, then shuffle. Until end of turn, you may cast those cards without paying their mana costs."] = p => p.Run(SingleCards.UginSearch),
            // Haven of the Spirit Dragon
            ["Return target Dragon creature card or Ugin planeswalker card from your graveyard to your hand."] = p =>
            {
                p._scope.Targets.Add(new TargetSpec("target Dragon creature card or Ugin planeswalker card in your graveyard", new CardFilter("Dragon or Ugin card")
                {
                    Side = Side.You, Where = (o, _) => (o.Face.IsCreature && o.Effective.HasType("Dragon")) || (o.Effective.HasType("Planeswalker") && o.Effective.HasType("Ugin"))
                }, ZoneType.Graveyard));
                return new MoveToZone(CardSet.Target(p._scope.Targets.Count - 1), ZoneType.Hand);
            },
            // Well of Lost Dreams
            ["you may pay {X}, where X is less than or equal to the amount of life you gained. If you do, draw X cards."] = p => p.Run(SingleCards.WellOfLostDreams),
            // Deflecting Palm
            ["The next time a source of your choice would deal damage to you this turn, prevent that damage. If damage is prevented this way, ~ deals that much damage to that source's controller."] = p => p.Run(SingleCards.DeflectingPalm),
            // Inkshield
            ["Prevent all combat damage that would be dealt to you this turn. For each 1 damage prevented this way, create a 2/1 white and black Inkling creature token with flying."] = p => new ChangeRules(new[] { new StaticAbility("Prevent all combat damage that would be dealt to you this turn.")
            {
                Rule = new RuleChange(RuleType.Damage)
                {
                    Prevents = true, OnlyCombat = true, OnlyToPlayers = true, Harmed = Side.You,
                    WhenPrevented = (game, c, _, __, amount) => game.CreateTokens(c.ControllerId, Tokens.Creature("Inkling", 2, 1, new[] { "W", "B" }, "Flying"), amount, false)
                }
            } }, Duration.EndOfTurn),
            // Steel Hellkite
            ["Destroy each nonland permanent with mana value X whose controller was dealt combat damage by ~ this turn."] = p => { p._scope.UsesX = true; return new Act(SingleCards.SteelHellkite); },
            // Astral Cornucopia needs no text here: its line is a mana ability.
            // Scroll Rack
            ["Exile any number of cards from your hand face down. Put that many cards from the top of your library into your hand. Then look at the exiled cards and put them on top of your library in any order."] = p => p.Run(SingleCards.ScrollRack),
            // Palantír of Orthanc
            ["put an influence counter on ~ and scry 2. Then target opponent may have you draw a card. If that player doesn't, you mill X cards, where X is the number of influence counters on ~, and that player loses life equal to the total mana value of those cards."] = p => p.Run(SingleCards.Palantir, TargetSpec.Opponent),
            // Genesis Wave
            ["Reveal the top X cards of your library. You may put any number of permanent cards with mana value X or less from among them onto the battlefield. Then put all cards revealed this way that weren't put onto the battlefield into your graveyard."] = p => { p._scope.UsesX = true; return p.Run(SingleCards.GenesisWave); },
            // Thousand-Year Storm
            ["copy it for each other instant and sorcery spell you've cast before it this turn and you may choose new targets for the copies."] = p => new CopyOnStack(StackTargets.OfTrigger, new Amount("the spells before it", c =>
                c.State.History.Where(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && (e.Card.Face.HasType("Instant") || e.Card.Face.HasType("Sorcery"))).TakeWhile(e => e.Item != c.Trigger?.Item).Count())) { MayChooseTargets = true },
            // Adagia, Windswept Bastion
            ["Create a token that's a copy of target artifact or enchantment you control, except it's legendary."] = p =>
            {
                var changes = new CopyChanges();
                changes.AddTypes.Add("Legendary");
                return new CreateTokenCopy(p.Aim("target artifact or enchantment you control"), 1, null, changes);
            },
            // Shatterskull Smashing
            ["~ deals X damage divided as you choose among up to two target creatures and/or planeswalkers. If X is 6 or more, ~ deals twice X damage divided as you choose among them instead."] = p =>
            {
                p._scope.UsesX = true;
                p.Aim("up to two target creatures and/or planeswalkers");
                return p.Divide(new Amount("X", c => c.X >= 6 ? 2 * c.X : c.X), 0);
            },
            // Delayed Blast Fireball
            ["~ deals 2 damage to each opponent and each creature they control. If ~ was cast from exile, it deals 5 damage to each opponent and each creature they control instead."] = p =>
                new DealDamage(new Amount("2 or 5", c => c.Item?.CastFrom == ZoneType.Exile ? 5 : 2), CardSet.All(new CardFilter("creatures your opponents control", "Creature") { Side = Side.Opponent }), PlayerSet.Opponents),
            // Gifts Ungiven and Intuition
            ["Search your library for up to four cards with different names and reveal them. Target opponent chooses two of those cards. Put the chosen cards into your graveyard and the rest into your hand. Then shuffle."] = p => p.Run(SingleCards.GiftsUngiven, TargetSpec.Opponent),
            ["Search your library for three cards and reveal them. Target opponent chooses one. Put that card into your hand and the rest into your graveyard. Then shuffle."] = p => p.Run(SingleCards.Intuition, TargetSpec.Opponent),
            // Terastodon
            ["you may destroy up to three target noncreature permanents. For each permanent put into a graveyard this way, its controller creates a 3/3 green Elephant creature token."] = p =>
            {
                for (var i = 0; i < 3; i++) p._scope.Targets.Add(new TargetSpec("up to three target noncreature permanents", new CardFilter("noncreature permanent") { NoneOf = new[] { "Creature" } }) { IsOptional = true, IsDistinct = true });
                return p.Run(c => SingleCards.Terastodon(c, Tokens.Creature("Elephant", 3, 3, new[] { "G" })));
            },
            // Koma, Cosmos Serpent
            ["Tap target permanent. Its activated abilities can't be activated this turn."] = p =>
            {
                var steps = p.Steps("Tap target permanent.");
                var card = CardSet.Target(p._scope.Targets.Count - 1);
                return new Sequence(steps, new Act(c =>
                {
                    foreach (var one in card.Find(c))
                    {
                        var count = one.ZoneChangeCount;
                        c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("Its activated abilities can't be activated this turn.") { Rule = new RuleChange(RuleType.CannotActivate) { Cards = Such(one.Name, (o, _) => o == one && o.ZoneChangeCount == count) } }, Duration.EndOfTurn);
                    }
                }));
            },
            // Meren of Clan Nel Toth
            ["choose target creature card in your graveyard. If that card's mana value is less than or equal to the number of experience counters you have, return it to the battlefield. Otherwise, put it into your hand."] = p =>
            {
                var card = p.Aim("target creature card in your graveyard");
                return new Conditional(new Condition("you have enough experience", c => card.Find(c).Any(o => o.ManaValue <= c.Controller.GetCounters("experience"))),
                    new MoveToZone(card, ZoneType.Battlefield) { UnderYourControl = true }, new MoveToZone(card, ZoneType.Hand));
            },
            // Fell the Mighty
            ["Destroy all creatures with power greater than target creature's power."] = p =>
            {
                var card = p.Aim("target creature");
                return new DestroyPermanent(new CardSet("those creatures", c => card.Find(c).SelectMany(t => c.State.Battlefield.Where(o => o.IsCreature && o.Power > t.Power)).ToList()));
            },
            // Patriarch's Bidding
            ["Each player chooses a creature type. Each player returns all creature cards of a type chosen this way from their graveyard to the battlefield."] = p => p.Run(SingleCards.PatriarchsBidding),
            // Hydroid Krasis
            ["you gain half X life and draw half X cards. Round down each time."] = p => new Sequence(new GainLife(PlayerSet.You, HalfOfItsX), new DrawCards(PlayerSet.You, HalfOfItsX)),
            // Phelia, Exuberant Shepherd
            ["exile up to one other target nonland permanent. At the beginning of the next end step, return that card to the battlefield under its owner's control. If it entered under your control, put a +1/+1 counter on ~."] = p =>
            {
                p._scope.Targets.Add(new TargetSpec("up to one other target nonland permanent", new CardFilter("nonland permanent") { NoneOf = new[] { "Land" }, ExcludesSource = true }) { IsOptional = true });
                return p.Run(SingleCards.Phelia);
            },
            // Eerie Ultimatum
            ["Return any number of permanent cards with different names from your graveyard to the battlefield."] = p => p.Run(SingleCards.EerieUltimatum),
            // Malcolm, Alluring Scoundrel
            ["put a chorus counter on it. Draw a card, then discard a card. If there are four or more chorus counters on ~, you may cast the discarded card without paying its mana cost."] = p => p.Run(SingleCards.Malcolm),
            // Fomori Vault
            ["Look at the top X cards of your library, where X is the number of artifacts you control. Put one of those cards into your hand and the rest on the bottom of your library in a random order."] = p =>
                new TakeFromTop(Amount.CountOf(new CardFilter("artifacts you control", "Artifact") { Side = Side.You }), new CardFilter("card"), 1) { IsRandom = true },
            // Renewed Solidarity
            ["for each token you control of the chosen type that entered this turn, create a token that's a copy of it."] = p => !p.ChoosesType ? null : new Script(SingleCards.RenewedSolidarity),
            // Smuggler's Share
            ["draw a card for each opponent who drew two or more cards this turn, then create a Treasure token for each opponent who had two or more lands enter under their control this turn."] = p => p.Run(SingleCards.SmugglersShare),
            // Cultivator Colossus
            ["you may put a land card from your hand onto the battlefield tapped. If you do, draw a card and repeat this process."] = p => p.Run(SingleCards.CultivatorColossus),
            // Replicating Ring
            ["put a night counter on ~. Then if it has eight or more night counters on it, remove all of them and create eight colorless snow artifact tokens named Replicated Ring with \"{T}: Add one mana of any color.\""] = p => new Script(c =>
            {
                if (!c.IsSourceStillThere) return NoQuestions;
                c.Game.AddCounters(c.Source.InstanceId, "night", 1);
                var count = c.Source.GetCounters("night");
                if (count < 8) return NoQuestions;
                c.Game.AddCounters(c.Source.InstanceId, "night", -count);
                return c.CreateTokens(c.ControllerId, Tokens.Thing("Replicated Ring", "Token Snow Artifact", "{T}: Add one mana of any color."), 8);
            }),
            // Allosaurus Shepherd
            ["Until end of turn, each Elf creature you control has base power and toughness 5/5 and becomes a Dinosaur in addition to its other creature types."] = p =>
                new ChangeUntilEot(CardSet.All(p.Kind("Elf creatures you control")), _ => new Modification { SetPower = 5, SetToughness = 5, AddTypes = new[] { "Dinosaur" } }),
            // Blood Money
            ["Destroy all creatures. For each nontoken creature destroyed this way, you create a tapped Treasure token."] = p => new Script(c =>
            {
                var all = c.State.Battlefield.Where(o => o.IsCreature).ToList();
                c.Game.Destroy(all.Select(o => o.InstanceId).ToList());
                var count = all.Count(o => !o.IsToken && o.Zone != ZoneType.Battlefield);
                return c.CreateTokens(c.ControllerId, Tokens.FindArtifact("Treasure"), count, isTapped: true);
            }),
            // Ardenn, Intrepid Archaeologist. No Aura of the engine can be attached to a player this way, so only permanents are offered.
            ["create a tapped colorless land token named Everywhere that is every basic land type."] = p => new CreateToken(Tokens.Thing("Everywhere", "Token Land — Plains Island Swamp Mountain Forest", ""), 1) { IsTapped = true },
            // Tezzeret the Seeker
            ["Artifacts you control become artifact creatures with base power and toughness 5/5 until end of turn."] = p =>
                new ChangeUntilEot(CardSet.All(p.Kind("artifacts you control")), _ => new Modification { SetPower = 5, SetToughness = 5, AddTypes = new[] { "Creature" } }),
            // Tree of Perdition
            ["Exchange target opponent's life total with ~'s toughness."] = p => { p.AddPlayerTarget(TargetSpec.Opponent); return new Act(SingleCards.TreeOfPerdition); },
            // Monster Manual
            ["Mill five cards, then return a creature card milled this way to your hand."] = p => new Sequence(new Mill(PlayerSet.You, 5) { SelectsCards = true }, new Script(c => SingleCards.PutMilledIntoHand(c, o => o.Face.IsCreature, 1, false))),
            // Kwain, Itinerant Meddler
            ["Each player may draw a card, then each player who drew a card this way gains 1 life."] = p => p.Run(SingleCards.Kwain),
            // Sudden Spoiling
            ["Until end of turn, creatures target player controls lose all abilities and have base power and toughness 0/2."] = p =>
            {
                var player = p.AddPlayerTarget(TargetSpec.Player);
                return new ChangeUntilEot(new CardSet("creatures of that player", c => player.Find(c).SelectMany(o => o.Battlefield).Where(o => o.IsCreature).ToList()), _ => new Modification { RemovesAbilities = true, SetPower = 0, SetToughness = 2 });
            },
            // Scourge of Fleets
            ["return each creature your opponents control with toughness X or less to its owner's hand, where X is the number of Islands you control."] = p => new ReturnToHand(new CardSet("those creatures", c =>
            {
                var x = c.Controller.Battlefield.Count(o => o.Effective.HasType("Island"));
                return c.State.Battlefield.Where(o => o.IsCreature && o.ControllerId != c.ControllerId && o.Toughness <= x).ToList();
            })),
            // Endless Ranks of the Dead
            ["create X 2/2 black Zombie creature tokens, where X is half the number of Zombies you control, rounded down."] = p =>
                new CreateToken(Tokens.Creature("Zombie", 2, 2, new[] { "B" }), new Amount("half your Zombies", c => c.Controller.Battlefield.Count(o => o.Effective.HasType("Zombie")) / 2)),
            // Silkguard
            ["Auras, Equipment, and modified creatures you control gain hexproof until end of turn."] = p =>
            {
                var modified = p.Kind("creatures you control that are modified");
                return new GrantKeywordUntilEot(new CardSet("those permanents", c => c.Controller.Battlefield.Where(o => o.IsAura || o.IsEquipment || modified.Matches(o, c)).ToList()), Keyword.Hexproof);
            },
            // Gishath, Sun's Avatar
            ["reveal that many cards from the top of your library. Put any number of Dinosaur creature cards from among them onto the battlefield and the rest on the bottom of your library in a random order."] = p =>
                new TakeFromTop(Amount.FromTrigger, new CardFilter("Dinosaur creature card") { AllOf = new[] { "Dinosaur", "Creature" } }, int.MaxValue) { Destination = ZoneType.Battlefield, IsOptional = true, IsRandom = true },
            // Winds of Change
            ["Each player shuffles the cards from their hand into their library, then draws that many cards."] = p => new Script(c => Draws.ShuffleHandsAndDraw(c, PlayerSet.Everyone)),
            // Whelming Wave
            ["Return all creatures to their owners' hands except for Krakens, Leviathans, Octopuses, and Serpents."] = p =>
                new ReturnToHand(CardSet.All(new CardFilter("other creatures", "Creature") { NoneOf = new[] { "Kraken", "Leviathan", "Octopus", "Serpent" } })),
            // Settle the Wreckage
            ["Exile all attacking creatures target player controls. That player may search their library for that many basic land cards, put those cards onto the battlefield tapped, then shuffle."] = p => p.Run(SingleCards.SettleTheWreckage, TargetSpec.Player),
            // Yuriko, the Tiger's Shadow
            ["reveal the top card of your library and put that card into your hand. Each opponent loses life equal to that card's mana value."] = p => new Act(c =>
            {
                if (!(c.Controller.Library.FirstOrDefault() is CardInstance card)) return;
                c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
                var loss = card.ManaValue;
                c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
                foreach (var player in PlayerSet.Opponents.Find(c)) if (loss > 0) c.Game.ChangeLife(player.PlayerId, -loss);
            }),
            // Villainous Wealth
            ["Target opponent exiles the top X cards of their library. You may cast any number of spells with mana value X or less from among them without paying their mana costs."] = p =>
            {
                p._scope.UsesX = true;
                return p.Run(SingleCards.VillainousWealth, TargetSpec.Opponent);
            },
            // Protean Hulk
            ["search your library for any number of creature cards with total mana value 6 or less, put them onto the battlefield, then shuffle."] = p => p.Run(SingleCards.ProteanHulk),
            // Momentous Fall
            ["You draw cards equal to the sacrificed creature's power, then you gain life equal to its toughness."] = p => new Sequence(
                new DrawCards(PlayerSet.You, Amount.PowerOf(CardSet.Sacrificed)), new GainLife(PlayerSet.You, Amount.ToughnessOf(CardSet.Sacrificed))),
            // Thrasios, Triton Hero
            ["Scry 1, then reveal the top card of your library. If it's a land card, put it onto the battlefield tapped. Otherwise, draw a card."] = p => new Sequence(new Scry(1), new Script(SingleCards.Thrasios)),
            // Druid of Purification
            ["starting with you, each player may choose an artifact or enchantment you don't control. Destroy each permanent chosen this way."] = p => p.Run(SingleCards.DruidOfPurification),
            // Agitator Ant
            ["each player may put two +1/+1 counters on a creature they control. Goad each creature that had counters put on it this way."] = p => p.Run(SingleCards.AgitatorAnt),
            // Worldsoul's Rage
            ["~ deals X damage to any target. Put up to X land cards from your hand and/or graveyard onto the battlefield tapped."] = p => new Sequence(p.Steps("~ deals X damage to any target."), new Script(SingleCards.WorldsoulsRage)),
            // Smaug the Magnificent
            ["he deals damage equal to the number of Treasures you control to any target."] = p => p.Steps("~ deals damage equal to the number of Treasures you control to any target."),
            // Debt to the Deathless
            ["Each opponent loses two times X life. You gain life equal to the life lost this way."] = p =>
            {
                p._scope.UsesX = true;
                return new Act(c =>
                {
                    var lost = 0;
                    foreach (var player in PlayerSet.Opponents.Find(c))
                    {
                        var before = player.Life;
                        c.Game.ChangeLife(player.PlayerId, -2 * c.X);
                        lost += Math.Max(0, before - player.Life);
                    }
                    if (lost > 0) c.Game.ChangeLife(c.ControllerId, lost);
                });
            },
            // Praetor's Grasp
            ["Search target opponent's library for a card and exile it face down. Then that player shuffles. You may play that card for as long as it remains exiled."] = p => p.Run(SingleCards.PraetorsGrasp, TargetSpec.Opponent),
            // Gonti, Lord of Luxury
            ["look at the top four cards of target opponent's library, exile one of them face down, then put the rest on the bottom of that library in a random order. You may cast that card for as long as it remains exiled, and mana of any type can be spent to cast that spell."] = p => p.Run(SingleCards.Gonti, TargetSpec.Opponent),
            // Nissa, Who Shakes the World
            ["Put three +1/+1 counters on up to one target noncreature land you control. Untap it. It becomes a 0/0 Elemental creature with vigilance and haste that's still a land."] = p =>
            {
                var steps = p.Steps("Put three +1/+1 counters on up to one target noncreature land you control.", "Untap it.");
                return new Sequence(steps, new ChangeUntilEot(CardSet.Target(p._scope.Targets.Count - 1), _ => new Modification { AddTypes = new[] { "Creature", "Elemental" }, SetPower = 0, SetToughness = 0, Keywords = new[] { Keyword.Vigilance, Keyword.Haste } }) { Duration = Duration.Permanent });
            },
            // Massacre Girl
            ["each other creature gets -1/-1 until end of turn. Whenever a creature dies this turn, each creature other than ~ gets -1/-1 until end of turn."] = p =>
            {
                var others = p.Steps("each other creature gets -1/-1 until end of turn.");
                return new Sequence(others, new SetUpTrigger("Each creature other than ~ gets -1/-1 until end of turn.", new TriggerCondition(TriggerType.Dies, TriggerSubject.Matching, CardFilter.Creature), others) { IsRepeated = true, IsOnlyThisTurn = true });
            },
            // Jaxis, the Troublemaker
            ["Create a token that's a copy of another target creature you control. It gains haste and \"When ~ dies, draw a card.\" Sacrifice it at the beginning of the next end step."] = p =>
            {
                var steps = p.Steps("Create a token that's a copy of another target creature you control.");
                var abilities = ParseQuoted("When this creature dies, draw a card.");
                var change = new ChangeUntilEot(CardSet.Selected, _ => new Modification { Keywords = new[] { Keyword.Haste }, Abilities = abilities }) { Duration = Duration.Permanent };
                p._scope.Mention(CardSet.Selected);
                return new Sequence(steps, change, p.Steps("Sacrifice it at the beginning of the next end step."));
            },
            // Varragoth, Bloodsky Sire
            ["Target player searches their library for a card, then shuffles and puts that card on top."] = p => p.Run(SingleCards.SchemingSymmetry, TargetSpec.Player),
            // Scheming Symmetry
            ["Choose two target players. Each of them searches their library for a card, then shuffles and puts that card on top."] = p =>
                p.Run(SingleCards.SchemingSymmetry, new TargetSpec("target player", null) { Players = Side.Any, IsDistinct = true }, new TargetSpec("another target player", null) { Players = Side.Any, IsDistinct = true }),
            // Ezuri's Predation
            ["For each creature your opponents control, create a 4/4 green Phyrexian Beast creature token. Each of those tokens fights a different one of those creatures."] = p => p.Run(c => SingleCards.EzurisPredation(c, Tokens.Creature("Phyrexian Beast", 4, 4, new[] { "G" }))),
            // Rise of the Witch-king
            ["Each player sacrifices a creature of their choice. If you sacrificed a creature this way, you may return another permanent card from your graveyard to the battlefield."] = p => p.Run(SingleCards.RiseOfTheWitchKing),
            // Battle Angels of Tyr
            ["draw a card if that player has more cards in hand than each other player. Then you create a Treasure token if that player controls more lands than each other player. Then you gain 3 life if that player has more life than each other player."] = p => p.Run(SingleCards.BattleAngels),
            // Slaughter the Strong
            ["Each player chooses any number of creatures they control with total power 4 or less, then sacrifices all other creatures they control."] = p => p.Run(SingleCards.KeepPowerFour),
            // Seize the Spotlight
            ["Each opponent chooses fame or fortune. For each player who chose fame, gain control of a creature that player controls until end of turn. Untap those creatures and they gain haste until end of turn. For each player who chose fortune, you draw a card and create a Treasure token."] = p => p.Run(SingleCards.SeizeTheSpotlight),
            // Hellkite Courser
            ["you may put a commander you own from the command zone onto the battlefield. It gains haste. Return it to the command zone at the beginning of the next end step."] = p => p.Run(SingleCards.HellkiteCourser),
            // Triplicate Titan
            ["create a 3/3 colorless Golem artifact creature token with flying, a 3/3 colorless Golem artifact creature token with vigilance, and a 3/3 colorless Golem artifact creature token with trample."] = p => p.Steps(
                "create a 3/3 colorless Golem artifact creature token with flying.", "create a 3/3 colorless Golem artifact creature token with vigilance.", "create a 3/3 colorless Golem artifact creature token with trample."),
            // Swarmyard Massacre
            ["Create two 1/1 green Squirrel creature tokens. Then each creature that isn't an Insect, Rat, Spider, or Squirrel gets -1/-1 until end of turn for each creature you control that's an Insect, Rat, Spider, or Squirrel."] = p =>
            {
                var kinds = new[] { "Insect", "Rat", "Spider", "Squirrel" };
                var fewer = new Amount("your Insects, Rats, Spiders and Squirrels", c => -c.Controller.Battlefield.Count(o => o.IsCreature && kinds.Any(o.Effective.HasType)));
                return new Sequence(p.Steps("Create two 1/1 green Squirrel creature tokens."), new ModifyStatsUntilEot(CardSet.All(new CardFilter("other creatures", "Creature") { NoneOf = kinds }), fewer, fewer));
            },
            // Zul Ashur, Lich Lord
            ["You may cast target Zombie creature card from your graveyard this turn."] = p => new AllowPlaying(p.Aim("target Zombie creature card from your graveyard"), Duration.EndOfTurn) { OnlySpells = true },
            // Sepulchral Primordial
            ["for each opponent, you may put up to one target creature card from that player's graveyard onto the battlefield under your control."] = p =>
                new MoveToZone(p.AimAtEachGraveyard("target creature card", CardFilter.Creature), ZoneType.Battlefield) { UnderYourControl = true },
            // Descendants' Path, Sunbird's Invocation, Wild Magic Surge and Claim Jumper
            ["reveal the top card of your library. If it's a creature card that shares a creature type with a creature you control, you may cast it without paying its mana cost. If you don't cast it, put it on the bottom of your library."] = p => p.Run(SingleCards.DescendantsPath),
            ["reveal the top X cards of your library, where X is that spell's mana value. You may cast a spell with mana value X or less from among cards revealed this way without paying its mana cost. Put the rest on the bottom of your library in a random order."] = p => p.Run(SingleCards.SunbirdsInvocation),
            ["Destroy target permanent an opponent controls. Its controller reveals cards from the top of their library until they reveal a permanent card that shares a card type with that permanent. They put that card onto the battlefield and the rest on the bottom of their library in a random order."] = p => { p.Aim("target permanent an opponent controls"); return p.Run(SingleCards.WildMagicSurge); },
            // Hunter's Insight
            ["Choose target creature you control. Whenever that creature deals combat damage to a player or planeswalker this turn, draw that many cards."] = p => new SetUpTrigger("Draw that many cards.",
                new TriggerCondition(TriggerType.DealsCombatDamage, TriggerSubject.Matching) { OnlyToPlayers = true, OrToPlaneswalkers = true }, new DrawCards(PlayerSet.You, Amount.FromTrigger)) { Cards = p.Aim("target creature you control"), IsRepeated = true, IsOnlyThisTurn = true },
            // Twilight Prophet
            ["reveal the top card of your library and put it into your hand. Each opponent loses X life and you gain X life, where X is that card's mana value."] = p => new Act(c =>
            {
                if (!(c.Controller.Library.FirstOrDefault() is CardInstance card)) return;
                c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
                var x = card.ManaValue;
                c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
                if (x == 0) return;
                foreach (var player in PlayerSet.Opponents.Find(c)) c.Game.ChangeLife(player.PlayerId, -x);
                c.Game.ChangeLife(c.ControllerId, x);
            }),
            // Stitch Together
            ["Return target creature card from your graveyard to your hand. Return that card from your graveyard to the battlefield instead if there are seven or more cards in your graveyard."] = p =>
            {
                var card = p.Aim("target creature card from your graveyard");
                return new Conditional(new Condition("threshold", c => c.Controller.Graveyard.Count >= 7), new MoveToZone(card, ZoneType.Battlefield) { UnderYourControl = true }, new MoveToZone(card, ZoneType.Hand));
            },
            // Alesha, Who Laughs at Fate
            ["return target creature card with mana value less than or equal to ~'s power from your graveyard to the battlefield."] = p =>
            {
                p._scope.Targets.Add(new TargetSpec("target creature card in your graveyard with no more mana value than its power", new CardFilter("creature card", "Creature") { Side = Side.You, Where = (o, c) => o.ManaValue <= c.Remember(c.Source).Power }, ZoneType.Graveyard));
                return new MoveToZone(CardSet.Target(p._scope.Targets.Count - 1), ZoneType.Battlefield) { UnderYourControl = true };
            },
            // Ardenn, Intrepid Archaeologist. Curses can be attached to a player.
            ["you may attach any number of Auras and Equipment you control to target permanent or player."] = p =>
            {
                p._scope.Targets.Add(new TargetSpec("target permanent or player", new CardFilter("permanent")) { Players = Side.Any });
                return p.Run(SingleCards.Ardenn);
            },
            // Moonsilver Key
            ["Search your library for an artifact card with a mana ability or a basic land card, reveal it, put it into your hand, then shuffle."] = p =>
                new SearchLibrary(Such("artifact card with a mana ability or basic land card", (o, _) => (o.Face.HasType("Artifact") && o.Face.Behavior.ManaOptions.Count > 0) || (o.Face.IsLand && o.Face.HasType("Basic"))), ZoneType.Hand),
            // Anticausal Vestige
            ["draw a card, then you may put a permanent card with mana value less than or equal to the number of lands you control from your hand onto the battlefield tapped."] = p => new Sequence(new DrawCards(PlayerSet.You, 1),
                new ChooseCards(PlayerSet.You, new CardFilter("permanent card") { IsPermanentCard = true, Where = (o, c) => o.ManaValue <= c.Controller.Battlefield.Count(l => l.Effective.HasType("Land")) }, ZoneType.Hand, 1) { IsUpTo = true },
                new MoveToZone(CardSet.Selected, ZoneType.Battlefield) { UnderYourControl = true, IsTapped = true }),
            // Contagion Engine
            ["Proliferate twice."] = p => new Sequence(new Proliferate(), new Proliferate()),
            // Mutavault
            ["~ becomes a 2/2 creature with all creature types until end of turn. It's still a land."] = p => new ChangeUntilEot(CardSet.Source, _ => new Modification { AddTypes = new[] { "Creature" }, AddsEveryCreatureType = true, SetPower = 2, SetToughness = 2 }),
            // Drown in the Loch
            ["Counter target spell with mana value less than or equal to the number of cards in its controller's graveyard."] = p =>
            {
                p._scope.Targets.Add(new TargetSpec("target spell with mana value no greater than the number of cards in its controller's graveyard", Such("spell", FitsInGraveyard), ZoneType.Stack));
                return new CounterSpell(CardSet.Target(p._scope.Targets.Count - 1));
            },
            ["Destroy target creature with mana value less than or equal to the number of cards in its controller's graveyard."] = p =>
            {
                p._scope.Targets.Add(new TargetSpec("target creature with mana value no greater than the number of cards in its controller's graveyard", Such("creature", FitsInGraveyard, "Creature")));
                return new DestroyPermanent(CardSet.Target(p._scope.Targets.Count - 1));
            },
            // Lively Dirge
            ["Return up to two creature cards with total mana value 4 or less from your graveyard to the battlefield."] = p => p.Run(SingleCards.LivelyDirge),
            // Entish Restoration
            ["Sacrifice a land. Search your library for up to two basic land cards, put them onto the battlefield tapped, then shuffle. If you control a creature with power 4 or greater, instead search your library for up to three basic land cards, put them onto the battlefield tapped, then shuffle."] = p => new Sequence(
                p.Steps("Sacrifice a land."), new Conditional(p.ParseCondition("you control a creature with power 4 or greater"),
                    p.Steps("Search your library for up to three basic land cards, put them onto the battlefield tapped, then shuffle."),
                    p.Steps("Search your library for up to two basic land cards, put them onto the battlefield tapped, then shuffle.")))
        };

        private static bool FitsInGraveyard(CardInstance card, EffectContext c) => card.ManaValue <= c.State.GetPlayer(card.ControllerId).Graveyard.Count;

        /// <summary>For "when you cast this spell", which is on the stack below the ability.</summary>
        private static Amount HalfOfItsX => new Amount("half X", c => (c.Trigger?.Item?.X ?? 0) / 2);

        // ---------------------------------------------------------------- What a card always does, and triggers of its own

        private static readonly Dictionary<string, Action<OracleParser, string>> SingleLines = new Dictionary<string, Action<OracleParser, string>>(StringComparer.OrdinalIgnoreCase)
        {
            // Kutzil, Malamet Exemplar
            ["Whenever one or more creatures you control each with power greater than its base power deals combat damage to a player, draw a card."] = (p, line) => p.When(line,
                new TriggerCondition(TriggerType.DealsCombatDamage, TriggerSubject.Matching, new CardFilter("creatures", "Creature") { Side = Side.You, Where = (o, _) => o.Power > o.Effective.BasePower }) { OnlyToPlayers = true, IsOncePerMoment = true },
                new DrawCards(PlayerSet.You, 1)),
            // Commander's Plate
            ["Equipped creature gets +3/+3 and has protection from each color that's not in your commander's color identity."] = (p, line) =>
            {
                p.Read("Equipped creature gets +3/+3.");
                foreach (var (letter, color) in new[] { ("W", "white"), ("U", "blue"), ("B", "black"), ("R", "red"), ("G", "green") })
                {
                    if (!p.IncludeIf(new Condition($"{color} is not in your commander's color identity", c => !c.Controller.CommanderColorIdentity.Contains(letter)), $"Equipped creature has protection from {color}.")) throw new FormatException(line);
                }
            },
            // Scrap Trawler
            ["Whenever ~ dies or another artifact you control is put into a graveyard from the battlefield, return to your hand target artifact card in your graveyard with lesser mana value."] = (p, line) =>
            {
                p._scope.Targets.Add(new TargetSpec("target artifact card in your graveyard with lesser mana value", new CardFilter("artifact card", "Artifact")
                {
                    Side = Side.You, Where = (o, c) => c.Trigger?.Card != null && o.ManaValue < c.Remember(c.Trigger.Card).ManaValue
                }, ZoneType.Graveyard));
                p.When(line, new TriggerCondition(TriggerType.Dies, TriggerSubject.Matching, new CardFilter("artifact you control") { Side = Side.You, Where = (o, c) => o == c.Source || o.Effective.HasType("Artifact") }), new MoveToZone(CardSet.Target(), ZoneType.Hand));
            },
            // Treasure Nabber
            ["Whenever an opponent taps an artifact for mana, gain control of that artifact until the end of your next turn."] = (p, line) => p.When(line,
                new TriggerCondition(TriggerType.TapsForMana, TriggerSubject.Matching, new CardFilter("artifact", "Artifact")) { Player = Side.Opponent }, new GainControl(CardSet.TriggerCard, Duration.UntilEndOfYourNextTurn)),
            // Phyrexian Obliterator
            ["Whenever a source deals damage to ~, that source's controller sacrifices that many permanents of their choice."] = (p, line) => p.When(line, new TriggerCondition(TriggerType.IsDealtDamage, TriggerSubject.Source) { IsForEachSource = true }, new Script(SingleCards.Obliterator)),
            // Terror of the Peaks
            ["Spells your opponents cast that target ~ cost an additional 3 life to cast."] = (p, line) => p.Always(line, new RuleChange(RuleType.TargetingCostsLife) { Number = 3 }),
            // Mangara, the Diplomat
            ["Whenever an opponent attacks with creatures, if two or more of those creatures are attacking you and/or planeswalkers you control, draw a card."] = (p, line) => p.When(line,
                new TriggerCondition(TriggerType.Attacks, TriggerSubject.Matching, new CardFilter("creatures", "Creature") { Side = Side.Opponent }) { IsOncePerMoment = true },
                new DrawCards(PlayerSet.You, 1), new Condition("two or more of them attack you", c => c.State.Battlefield.Count(o => AttacksYou(o, c)) >= 2)),
            // Incubation Druid
            ["{T}: Add one mana of any type that a land you control could produce. If ~ has a +1/+1 counter on it, add three mana of that type instead."] = (p, line) =>
            {
                var before = p._behavior.ManaOptions.Count;
                p.Read("{T}: Add one mana of any type that a land you control could produce.");
                foreach (var option in p._behavior.ManaOptions.Skip(before)) option.CountOf = new Amount("one or three", c => c.Source.GetCounters(CounterType.PlusOnePlusOne) > 0 ? 3 : 1);
            },
            // Lion's Eye Diamond
            ["Discard your hand, Sacrifice ~: Add three mana of any one color. Activate only as an instant."] = (p, line) => p._behavior.Activated.Add(
                new ActivatedAbility(line, new Cost { SacrificesSource = true }, new Mode(line, new Sequence(new Act(c => c.Game.Discard(c.ControllerId, c.Controller.Hand.Select(o => o.InstanceId).ToList())), new AddMana(3) { IsOneColor = true }))) { IsSpecialAction = true }),
            // Vivi Ornitier
            ["{0}: Add X mana in any combination of {U} and/or {R}, where X is ~'s power. Activate only during your turn and only once each turn."] = (p, line) => p._behavior.Activated.Add(
                new ActivatedAbility(line, new Cost(), new Mode(line, new AddMana(Amount.PowerOf(CardSet.Source)) { Colors = new[] { ManaType.U, ManaType.R } })) { IsSpecialAction = true, IsOncePerTurn = true, Condition = Condition.YourTurn }),
            // Selvala, Explorer Returned
            ["{T}: Each player reveals the top card of their library. For each nonland card revealed this way, add {G} and you gain 1 life. Then each player draws a card."] = (p, line) => p._behavior.Activated.Add(
                new ActivatedAbility(line, new Cost { TapsSource = true }, new Mode(line, new Script(SingleCards.Selvala)))),
            // Kodama of the East Tree
            ["Whenever another permanent you control enters, if it wasn't put onto the battlefield with this ability, you may put a permanent card with equal or lesser mana value from your hand onto the battlefield."] = (p, line) => p.When(line,
                new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Matching, new CardFilter("other permanents you control") { Side = Side.You, ExcludesSource = true }),
                new Script(SingleCards.KodamaOfTheEastTree), new Condition("it wasn't put onto the battlefield with this ability", c => c.Trigger?.Card == null || !SingleCards.WasPutByKodama(c.Source, c.Trigger.Card))),
            // K'rrik, Son of Yawgmoth
            ["For each {B} in a cost, you may pay 2 life rather than pay that mana."] = (p, line) => p.Always(line, new RuleChange(RuleType.PaysLifeForBlack) { Player = Side.You }),
            // Muldrotha, the Gravetide
            ["During each of your turns, you may play a land and cast a permanent spell of each permanent type from your graveyard."] = (p, line) =>
            {
                RuleChange FromGraveyard(string type) => new RuleChange(RuleType.PlayFromZone)
                {
                    Player = Side.You, Zone = ZoneType.Graveyard, ForLands = type == "Land", ForSpells = type != "Land", Cards = new CardFilter(type.ToLowerInvariant(), type), IsOncePerTurn = true, IsOneOfEachType = true
                };
                foreach (var type in new[] { "Land", "Artifact", "Battle", "Creature", "Enchantment", "Planeswalker" }) p.Always(line, FromGraveyard(type), Condition.YourTurn);
            },
            // Neheb, the Eternal
            ["At the beginning of each of your postcombat main phases, add {R} for each 1 life your opponents have lost this turn."] = (p, line) => p.When(line, new TriggerCondition(TriggerType.PostcombatMain) { Player = Side.You },
                new Act(c => c.Game.AddMana(c.ControllerId, Enumerable.Repeat(ManaType.R, c.State.History.Where(e => e.Type == TriggerType.LoseLife && e.PlayerId != c.ControllerId).Sum(e => e.Amount)).ToArray()))),
            // Skyclave Apparition
            ["When ~ leaves the battlefield, the exiled card's owner creates an X/X blue Illusion creature token, where X is the mana value of the exiled card."] = (p, line) => p.When(line, new TriggerCondition(TriggerType.LeavesBattlefield, TriggerSubject.Source), new Script(c =>
            {
                return CardSet.ExiledWithSource.Find(c).ToList().SelectMany(card => c.CreateTokens(card.OwnerId, Tokens.Creature("Illusion", card.ManaValue, card.ManaValue, new[] { "U" }), 1));
            })),
            // The Skullspore Nexus
            ["Whenever one or more nontoken creatures you control die, create a green Fungus Dinosaur creature token with base power and toughness each equal to the total power of those creatures."] = (p, line) =>
            {
                var own = new CardFilter("nontoken creatures you control", "Creature") { Side = Side.You, IsToken = false };
                p.When(line, new TriggerCondition(TriggerType.Dies, TriggerSubject.Matching, own) { IsOncePerMoment = true }, new Script(c =>
                {
                    var those = c.Trigger.Moment == null ? new List<TriggerEvent> { c.Trigger } : c.State.History.Where(e => e.Type == TriggerType.Dies && Equals(e.Moment, c.Trigger.Moment)).ToList();
                    var total = Math.Max(0, those.Where(e => e.Snapshot != null && e.Snapshot.ControllerId == c.ControllerId && own.MatchesSnapshot(e.Snapshot, c)).Sum(e => e.Snapshot.Power));
                    return c.CreateTokens(c.ControllerId, Tokens.Creature("Fungus Dinosaur", total, total, new[] { "G" }), 1);
                }));
            },
            // Astral Cornucopia
            ["{T}: Choose a color. Add one mana of that color for each charge counter on ~."] = (p, line) =>
            {
                foreach (var color in new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G }) p._behavior.ManaOptions.Add(new ManaOption(color) { CountOf = Amount.CountersOn(CardSet.Source, "charge") });
            },
            // The Grey Havens
            ["{T}: Add one mana of any color among legendary creature cards in your graveyard."] = (p, line) =>
            {
                foreach (var color in new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G })
                {
                    p._behavior.ManaOptions.Add(new ManaOption(color)
                    {
                        IsColorCondition = true, Condition = new Condition("a legendary creature card in your graveyard has the color", c => c.Controller.Graveyard.Any(o => o.Face.IsCreature && o.Face.HasType("Legendary") && o.Face.Colors.Contains(color)))
                    });
                }
            },
            // Vorinclex, Voice of Hunger
            ["Whenever an opponent taps a land for mana, that land doesn't untap during its controller's next untap step."] = (p, line) => p.When(line,
                new TriggerCondition(TriggerType.TapsForMana, TriggerSubject.Matching, new CardFilter("land", "Land")) { Player = Side.Opponent }, new SkipUntap(CardSet.TriggerCard)),
            // Claim Jumper
            ["When ~ enters, if an opponent controls more lands than you, you may search your library for a Plains card and put it onto the battlefield tapped. Then if an opponent controls more lands than you, repeat this process once. If you search your library this way, shuffle."]
                = (p, line) => p.When(line, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new Script(SingleCards.ClaimJumper), new Condition("an opponent controls more lands than you", SingleCards.HasFewestLands)),
            // Kazuul, Tyrant of the Cliffs
            ["Whenever a creature an opponent controls attacks, if you're the defending player, create a 3/3 red Ogre creature token unless that creature's controller pays {3}."] = (p, line) => p.When(line,
                new TriggerCondition(TriggerType.Attacks, TriggerSubject.Matching, new CardFilter("creature", "Creature") { Side = Side.Opponent }) { Fits = (e, c) => AttacksYou(e.Card, c) },
                new UnlessPays(PlayerSet.ControllerOf(CardSet.TriggerCard), Cost.OfMana("{3}"), new CreateToken(Tokens.Creature("Ogre", 3, 3, new[] { "R" }), 1))),
            // Multani, Yavimaya's Avatar
            ["~ gets +1/+1 for each land you control and each land card in your graveyard."] = (p, line) =>
            {
                var lands = new Amount("your lands and land cards", c => c.Controller.Battlefield.Count(o => o.Effective.HasType("Land")) + c.Controller.Graveyard.Count(o => o.Face.IsLand));
                p._behavior.Statics.Add(new StaticAbility(line) { AppliesTo = TriggerSubject.Source, Change = new Modification { Power = lands, Toughness = lands } });
            },
            // Innkeeper's Talent
            ["If you would put one or more counters on a permanent or player, put twice that many of each of those kinds of counters on that permanent or player instead."] = (p, line) => p._behavior.Statics.Add(new StaticAbility(line)
            {
                Replacement = new ReplacementEffect(ReplacementType.PlaceCounters) { Times = 2, IsAboutWhoPuts = true, Player = Side.You, IncludesPlayers = true }
            }),
            // Vigor
            ["If damage would be dealt to another creature you control, prevent that damage. Put a +1/+1 counter on that creature for each 1 damage prevented this way."] = (p, line) => p.Always(line, new RuleChange(RuleType.Damage)
            {
                Prevents = true, HarmedCards = new CardFilter("other creatures you control", "Creature") { Side = Side.You, ExcludesSource = true },
                WhenPrevented = (game, _, __, target, amount) => game.AddCounters(target.CardId.Value, CounterType.PlusOnePlusOne, amount)
            }),
            // The Mindskinner
            ["If a source you control would deal damage to an opponent, prevent that damage and each opponent mills that many cards."] = (p, line) => p.Always(line, new RuleChange(RuleType.Damage)
            {
                Prevents = true, ActsOnAllDamage = true, Player = Side.You, OnlyToPlayers = true, Harmed = Side.Opponent,
                WhenPrevented = (game, c, _, __, amount) =>
                    game.Mill(PlayerSet.Opponents.Find(c).SelectMany(player => player.Library.Take(game.FindMillCount(player.PlayerId, amount))).Select(o => o.InstanceId).ToList())
            }),
            // Selfless Squire is not here, because it would also have to see what other cards prevent.
            // Notion Thief
            ["If an opponent would draw a card except the first one they draw in each of their draw steps, instead that player skips that draw and you draw a card."] = (p, line) => p.Always(line, new RuleChange(RuleType.StealsDraws) { Player = Side.Opponent, ExceptFirstInDrawStep = true }),
            // Conqueror's Flail
            ["As long as ~ is attached to a creature, your opponents can't cast spells during your turn."] = (p, line) =>
            {
                if (!p.IncludeIf(new Condition("it is attached to a creature", c => c.Source.AttachedToId != null), "Your opponents can't cast spells during your turn.")) throw new FormatException(line);
            },
            // Mikaeus, the Unhallowed
            ["Other non-Human creatures you control get +1/+1 and have undying."] = (p, line) => p.Always(line, p.Kind("other non-Human creatures you control"),
                new Modification { Power = 1, Toughness = 1, Abilities = ParseQuoted("Undying") }),
            // Carpet of Flowers
            ["At the beginning of each of your main phases, if you haven't added mana with this ability this turn, you may add X mana of any one color, where X is the number of Islands target opponent controls."] = (p, line) =>
            {
                p.AddPlayerTarget(TargetSpec.Opponent);
                p.When(line, new TriggerCondition(TriggerType.MainPhase) { Player = Side.You }, new Script(SingleCards.CarpetOfFlowers), new Condition("you haven't added mana with it this turn", c => !c.Source.WasUsedThisTurn(nameof(SingleCards.CarpetOfFlowers))));
            },
            // Dark Depths
            ["When ~ has no ice counters on it, sacrifice it. If you do, create Marit Lage, a legendary 20/20 black Avatar creature token with flying and indestructible."] = (p, line) => p.When(line, new TriggerCondition(TriggerType.StateHolds, TriggerSubject.Source) { Fits = (_, c) => c.Source.GetCounters("ice") == 0 }, new Script(c =>
            {
                if (!c.IsSourceStillThere || c.Source.ControllerId != c.ControllerId) return NoQuestions;
                c.Game.Sacrifice(new[] { c.Source.InstanceId });
                if (c.Source.Zone == ZoneType.Battlefield) return NoQuestions;
                var token = Tokens.Creature("Avatar", 20, 20, new[] { "B" }, "Flying, indestructible", new[] { "Legendary" });
                token.Name = "Marit Lage";
                return c.CreateTokens(c.ControllerId, token, 1);
            })),
            // Primordial Hydra
            ["~ has trample as long as it has ten or more +1/+1 counters on it."] = (p, line) => p.Read("As long as ~ has ten or more +1/+1 counters on it, it has trample."),
            // Mirror Box
            ["Each nontoken creature you control gets +1/+1 for each other creature you control with the same name as that creature."] = (p, line) =>
            {
                var others = new Amount("others with its name", c => c.Affected == null ? 0 : c.Controller.Battlefield.Count(o => o.IsCreature && o != c.Affected && o.HasNameOf(c.Affected)));
                p.Always(line, new CardFilter("nontoken creatures you control", "Creature") { Side = Side.You, IsToken = false }, new Modification { Power = others, Toughness = others });
            },
            // Toxrill, the Corrosive
            ["Creatures you don't control get -1/-1 for each slime counter on them."] = (p, line) =>
            {
                var fewer = new Amount("slime counters", c => -(c.Affected?.GetCounters("slime") ?? 0));
                p.Always(line, new CardFilter("creatures you don't control", "Creature") { Side = Side.Opponent }, new Modification { Power = fewer, Toughness = fewer });
            },
            // Thran Power Suit
            ["Equipped creature gets +1/+1 for each Aura and Equipment attached to it and has ward {2}."] = (p, line) =>
            {
                p.Read("Equipped creature has ward {2}.");
                var more = new Amount("what is attached to it", c => c.Source.AttachedToId is int id ? c.State.Battlefield.Count(o => o.AttachedToId == id && (o.IsAura || o.IsEquipment)) : 0);
                p._behavior.Statics.Add(new StaticAbility(line) { AppliesTo = TriggerSubject.Attached, Change = new Modification { Power = more, Toughness = more } });
            },
            // Aettir and Priwen
            ["Equipped creature has base power and toughness X/X, where X is your life total."] = (p, line) =>
            {
                var life = new Amount("your life", c => c.Controller.Life);
                p._behavior.Statics.Add(new StaticAbility(line) { AppliesTo = TriggerSubject.Attached, Change = new Modification { SetPower = life, SetToughness = life } });
            },
            // Greater Auramancy
            ["Enchanted creatures you control have shroud."] = (p, line) => p.Always(line,
                new CardFilter("enchanted creatures you control", "Creature") { Side = Side.You, Where = (o, c) => c.State.Battlefield.Any(a => a.IsAura && a.AttachedToId == o.InstanceId) }, new Modification { Keywords = new[] { Keyword.Shroud } }),
            // Frenzied Baloth
            ["Combat damage can't be prevented."] = (p, line) => p.Always(line, new RuleChange(RuleType.DamageCannotBePrevented) { OnlyCombat = true }),
            // Liesa, Forgotten Archangel
            ["If a creature an opponent controls would die, exile it instead."] = (p, line) => p._behavior.Statics.Add(new StaticAbility(line)
            {
                Replacement = new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard) { Cards = new CardFilter("creatures your opponents control", "Creature") { Side = Side.Opponent, Where = (o, _) => o.Zone == ZoneType.Battlefield } }
            }),
            // Rooftop Storm
            ["You may pay {0} rather than pay the mana cost for Zombie creature spells you cast."] = (p, line) => p.FreeSpells(line, new CardFilter("Zombie creature") { AllOf = new[] { "Zombie", "Creature" } }),
            // Dracogenesis
            ["You may cast Dragon spells without paying their mana costs."] = (p, line) => p.FreeSpells(line, new CardFilter("Dragon", "Dragon")),
            // Prosper, Tome-Bound
            ["Whenever you play a card from exile, create a Treasure token."] = (p, line) =>
            {
                foreach (var type in new[] { TriggerType.CastSpell, TriggerType.PlaysLand })
                {
                    p.When(line, new TriggerCondition(type) { Player = Side.You, Fits = (e, _) => (e.Item?.CastFrom ?? e.CameFrom) == ZoneType.Exile }, new CreateToken(Tokens.FindArtifact("Treasure"), 1));
                }
            }
        };

        /// <summary>From the hand and the command zone, which is where spells are usually cast from.</summary>
        private void FreeSpells(string line, CardFilter spells)
        {
            foreach (var zone in new[] { ZoneType.Hand, ZoneType.Command }) Always(line, new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = zone, ForSpells = true, IsFree = true, Cards = spells });
        }
    }
}

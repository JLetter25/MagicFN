using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>
    /// Cards that somebody has written down by hand. They take precedence over <see cref="OracleParser"/>, which
    /// handles all other cards as far as it understands their text.
    /// </summary>
    /// <remarks>
    /// To add a card, add its name to <see cref="Names"/> and a case to Create. Each face of a card with several
    /// faces has its own entry under its own name: the adventure of an adventurer card, both halves of a split
    /// card, and the back of a card that transforms. The engine takes care of when each face can be used:
    /// <list type="bullet">
    /// <item>Adventure and fuse need nothing more than the <see cref="CardBehavior.Spell"/> of each part.</item>
    /// <item>Transform is the effect <see cref="Effects.Transform"/> in any ability.</item>
    /// <item>Sagas have one trigger per chapter (TriggerType.ChapterReached) and set LastChapter.</item>
    /// <item>Battles have a trigger for TriggerType.Defeated, usually with <see cref="ExileAndReturnTransformed"/>.</item>
    /// </list>
    /// </remarks>
    public static class CardRegistry
    {
        private static readonly string[] AllNames =
        {
            // The mock decks.
            "Jasmine Boreal", "Tobias Andrion", "Barktooth Warbeard", "Mock Partner of Embers", "Mock Partner of Tides",
            "Plains", "Island", "Swamp", "Mountain", "Forest", "Darksteel Myr", "Ornithopter", "Isamaru, Hound of Konda", "Glory Seeker", "Serra Angel",
            "Raise the Alarm", "Coral Merfolk", "Wind Drake", "Air Elemental", "Divination", "Walking Corpse", "Scathe Zombies", "Bog Imp", "Sign in Blood",
            "Raging Goblin", "Boggart Brute", "Hill Giant", "Lightning Bolt", "Llanowar Elves", "Grizzly Bears", "Centaur Courser", "Giant Spider",
            // Mana.
            "Sol Ring", "Arcane Signet", "Command Tower", "Fellwar Stone", "Exotic Orchard", "Mind Stone", "Cultivate", "Kodama's Reach", "Rampant Growth",
            "Nature's Lore", "Evolving Wilds", "Terramorphic Expanse", "Hallowed Fountain", "Stomping Ground", "Glacial Fortress", "Temple of Mystery", "Reliquary Tower",
            // Answers.
            "Swords to Plowshares", "Path to Exile", "Beast Within", "Generous Gift", "Chaos Warp", "Counterspell", "Swan Song", "Cyclonic Rift", "Wrath of God",
            "Blasphemous Act",
            // Equipment, cards and value.
            "Skullclamp", "Lightning Greaves", "Swiftfoot Boots", "Rhystic Study", "Smothering Tithe", "Harmonize", "Night's Whisper", "Solemn Simulacrum",
            "Time Warp", "Tarmogoyf", "Dismember"
        };

        /// <summary>The names of all cards and faces that are written down here.</summary>
        public static IReadOnlyList<string> Names => AllNames;

        /// <summary>What a face does: from here if it is registered, and otherwise from its rules text.</summary>
        internal static CardBehavior GetBehavior(CardDefinition card, int faceIndex)
        {
            var face = faceIndex < card.CardFaces.Length ? card.CardFaces[faceIndex] : null;
            var (name, manaCost, typeLine, text) = face != null
                ? (face.Name, face.ManaCost, face.TypeLine, face.OracleText)
                : (card.Name, card.ManaCost, card.TypeLine, card.OracleText);

            if (card.Layout == Designations.Layout) return Designations.CreateBehavior(card.Name);
            var behavior = Create(name);
            if (behavior != null)
            {
                behavior.IsRegistered = true;
                behavior.ImplementedLines.AddRange(OracleParser.SplitLines(text));
            }
            else
            {
                behavior = OracleParser.Parse(name, manaCost, typeLine, text);
            }
            if (typeLine.Contains("Room") && card.CardFaces.Length == 2)
            {
                var other = card.CardFaces[1 - faceIndex];
                behavior.Activated.Add(Doors.CreateKey(other.Name, other.ManaCost, 1 - faceIndex));
            }
            behavior.UnimplementedLines.AddRange(FindStructuralProblems(card, faceIndex, manaCost, typeLine));
            return behavior;
        }

        /// <summary>Things that do not work because of what kind of card it is, whatever its text says.</summary>
        private static IEnumerable<string> FindStructuralProblems(CardDefinition card, int faceIndex, string manaCost, string typeLine)
        {
            if (ManaCost.Parse(manaCost)?.IsSupported == false) yield return $"[The mana cost {manaCost} cannot be paid]";
            if (faceIndex > 0 && !new[] { "transform", "modal_dfc", "adventure", "split", "reversible_card", "prepare" }.Contains(card.Layout))
            {
                yield return $"[The second face of a \"{card.Layout}\" card cannot be reached]";
            }
            if (typeLine.Contains("Siege") && card.CardFaces.Length > 1 && !CardCharacteristics.IsPermanentType(card.CardFaces[1].TypeLine))
            {
                yield return "[Casting the back of a defeated Siege when it is not a permanent]";
            }
        }

        // ---------------------------------------------------------------- The cards

        private static CardBehavior Create(string name)
        {
            switch (name)
            {
                // Without rules text.
                case "Jasmine Boreal": case "Tobias Andrion": case "Barktooth Warbeard":
                case "Mock Partner of Embers": case "Mock Partner of Tides": // Partner only matters for building a deck.
                case "Isamaru, Hound of Konda": case "Glory Seeker": case "Coral Merfolk": case "Walking Corpse": case "Scathe Zombies":
                case "Hill Giant": case "Grizzly Bears": case "Centaur Courser":
                    return new CardBehavior();

                case "Ornithopter": case "Wind Drake": case "Air Elemental": case "Bog Imp": return Keywords(Keyword.Flying);
                case "Serra Angel": return Keywords(Keyword.Flying, Keyword.Vigilance);
                case "Darksteel Myr": return Keywords(Keyword.Indestructible);
                case "Raging Goblin": return Keywords(Keyword.Haste);
                case "Boggart Brute": return Keywords(Keyword.Menace);
                case "Giant Spider": return Keywords(Keyword.Reach);

                // Mana.
                case "Plains": return Mana(new ManaOption(ManaType.W));
                case "Island": return Mana(new ManaOption(ManaType.U));
                case "Swamp": return Mana(new ManaOption(ManaType.B));
                case "Mountain": return Mana(new ManaOption(ManaType.R));
                case "Forest": case "Llanowar Elves": return Mana(new ManaOption(ManaType.G));
                case "Sol Ring": return Mana(new ManaOption(ManaType.C, ManaType.C));
                case "Arcane Signet": case "Command Tower": return Mana(OfAnyColor(o => o.NeedsCommanderColor = true));
                case "Fellwar Stone": case "Exotic Orchard": return Mana(OfAnyColor(o => o.NeedsOpponentLandColor = true));
                case "Hallowed Fountain": return ShockLand(ManaType.W, ManaType.U);
                case "Stomping Ground": return ShockLand(ManaType.R, ManaType.G);
                case "Glacial Fortress":
                    return Mana(new ManaOption(ManaType.W), new ManaOption(ManaType.U)).That(b => b.Enters = new EntersRule
                    {
                        IsTapped = true,
                        UntappedIf = Condition.AtLeast(1, new CardFilter("Plains or Island you control", "Plains", "Island") { Side = Side.You })
                    });
                case "Temple of Mystery":
                    return Mana(new ManaOption(ManaType.G), new ManaOption(ManaType.U)).That(b =>
                    {
                        b.Enters = new EntersRule { IsTapped = true };
                        b.Triggers.Add(WhenEnters("When this land enters, scry 1.", new Scry(1)));
                    });
                case "Reliquary Tower":
                    return Mana(new ManaOption(ManaType.C)).That(b => b.Statics.Add(new StaticAbility("You have no maximum hand size.") { RemovesMaximumHandSize = true }));
                case "Mind Stone":
                    return Mana(new ManaOption(ManaType.C)).That(b => b.Activated.Add(new ActivatedAbility("{1}, {T}, Sacrifice this artifact: Draw a card.",
                        new Cost { Mana = ManaCost.Parse("{1}"), TapsSource = true, SacrificesSource = true }, new Mode("Draw a card.", new DrawCards(PlayerSet.You, 1)))));
                case "Evolving Wilds": case "Terramorphic Expanse":
                    return new CardBehavior().That(b => b.Activated.Add(new ActivatedAbility(
                        "{T}, Sacrifice this land: Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.",
                        new Cost { TapsSource = true, SacrificesSource = true },
                        new Mode("Search for a basic land card.", new SearchLibrary(CardFilter.BasicLand, ZoneType.Battlefield) { IsTapped = true }))));
                case "Rampant Growth": return Spell(new SearchLibrary(CardFilter.BasicLand, ZoneType.Battlefield) { IsTapped = true });
                case "Nature's Lore": return Spell(new SearchLibrary(new CardFilter("Forest card", "Forest"), ZoneType.Battlefield));
                case "Cultivate": case "Kodama's Reach":
                    return Spell(new SearchLibrary(CardFilter.BasicLand, ZoneType.Battlefield, ZoneType.Hand) { IsTapped = true });

                // Answers.
                case "Lightning Bolt": return Spell(new DealDamage(3), TargetSpec.AnyTarget);
                case "Swords to Plowshares":
                    return Spell(new Sequence(new ExilePermanent(CardSet.Target()), new GainLife(PlayerSet.ControllerOf(CardSet.Target()), Amount.PowerOf(CardSet.Target()))),
                        TargetSpec.Creature);
                case "Path to Exile":
                    var exiledOwner = PlayerSet.ControllerOf(CardSet.Target());
                    return Spell(new Sequence(new ExilePermanent(CardSet.Target()), new OptionalMay("Search your library for a basic land card?",
                        new SearchLibrary(CardFilter.BasicLand, ZoneType.Battlefield) { Who = exiledOwner, IsTapped = true }) { Who = exiledOwner }), TargetSpec.Creature);
                case "Beast Within": return DestroyAndReplace(Tokens.Creature("Beast", 3, 3, new[] { "G" }));
                case "Generous Gift": return DestroyAndReplace(Tokens.Creature("Elephant", 3, 3, new[] { "G" }));
                case "Chaos Warp":
                    return Spell(new Sequence(new ShuffleIntoLibrary(CardSet.Target()), new RevealTopCard(PlayerSet.OwnerOf(CardSet.Target()))), TargetSpec.Permanent);
                case "Counterspell": return Spell(new CounterSpell(CardSet.Target()), TargetSpec.Spell());
                case "Swan Song":
                    return Spell(new Sequence(new CounterSpell(CardSet.Target()),
                            new CreateToken(Tokens.Creature("Bird", 2, 2, new[] { "U" }, Keyword.Flying), 1, PlayerSet.ControllerOf(CardSet.Target()))),
                        TargetSpec.Spell("target enchantment, instant, or sorcery spell", "Enchantment", "Instant", "Sorcery"));
                case "Cyclonic Rift":
                    CardFilter TheirNonlands() => new CardFilter("nonland permanent you don't control") { NoneOf = new[] { "Land" }, Side = Side.Opponent };
                    return Spell(new ReturnToHand(CardSet.Target()), new TargetSpec("target nonland permanent you don't control", TheirNonlands())).That(b =>
                        b.CastingOptions.Add(new CastingOption("Overload") { InsteadOfMana = ManaCost.Parse("{6}{U}"), Ability = new SpellAbility(new ReturnToHand(CardSet.All(TheirNonlands()))) }));
                case "Wrath of God": return Spell(new DestroyPermanent(CardSet.All(CardFilter.Creature)));
                case "Blasphemous Act":
                    return Spell(new DealDamage(13, CardSet.All(CardFilter.Creature))).That(b => b.CostsLess = Amount.CountOf(CardFilter.Creature));
                case "Dismember": return Spell(new ModifyStatsUntilEot(CardSet.Target(), -5, -5), TargetSpec.Creature);

                // Cards.
                case "Divination": return Spell(new DrawCards(PlayerSet.You, 2));
                case "Harmonize": return Spell(new DrawCards(PlayerSet.You, 3));
                case "Night's Whisper": return Spell(new Sequence(new DrawCards(PlayerSet.You, 2), new LoseLife(PlayerSet.You, 2)));
                case "Sign in Blood": return Spell(new Sequence(new DrawCards(PlayerSet.Target(), 2), new LoseLife(PlayerSet.Target(), 2)), TargetSpec.Player);
                case "Raise the Alarm": return Spell(new CreateToken(Tokens.Creature("Soldier", 1, 1, new[] { "W" }), 2));
                case "Time Warp": return Spell(new AddExtraTurn(PlayerSet.Target()), TargetSpec.Player);
                case "Rhystic Study":
                    return new CardBehavior().That(b => b.Triggers.Add(new TriggeredAbility("Whenever an opponent casts a spell, you may draw a card unless that player pays {1}.",
                        new TriggerCondition(TriggerType.OpponentCastsSpell),
                        new Mode("", new UnlessPays(PlayerSet.TriggerPlayer, Cost.OfMana("{1}"), new OptionalMay("Draw a card?", new DrawCards(PlayerSet.You, 1)))))));
                case "Smothering Tithe":
                    return new CardBehavior().That(b => b.Triggers.Add(new TriggeredAbility(
                        "Whenever an opponent draws a card, that player may pay {2}. If the player doesn't, you create a Treasure token.",
                        new TriggerCondition(TriggerType.DrawsCard) { Player = Side.Opponent },
                        new Mode("", new UnlessPays(PlayerSet.TriggerPlayer, Cost.OfMana("{2}"), new CreateToken(Tokens.FindArtifact("Treasure"), 1))))));
                case "Solemn Simulacrum":
                    return new CardBehavior().That(b =>
                    {
                        b.Triggers.Add(WhenEnters("When this creature enters, you may search your library for a basic land card, put that card onto the battlefield tapped, then shuffle.",
                            new OptionalMay("Search your library for a basic land card?", new SearchLibrary(CardFilter.BasicLand, ZoneType.Battlefield) { IsTapped = true })));
                        b.Triggers.Add(new TriggeredAbility("When this creature dies, you may draw a card.", new TriggerCondition(TriggerType.Dies, TriggerSubject.Source),
                            new Mode("", new OptionalMay("Draw a card?", new DrawCards(PlayerSet.You, 1)))));
                    });
                case "Tarmogoyf":
                    return new CardBehavior().That(b =>
                    {
                        b.Power = new Amount("card types among cards in all graveyards", CountGraveyardTypes);
                        b.Toughness = b.Power.Plus(1);
                    });

                // Equipment.
                case "Skullclamp":
                    return Equipment("{1}", new Modification { Power = 1, Toughness = -1 }, "Equipped creature gets +1/-1.").That(b => b.Triggers.Add(new TriggeredAbility(
                        "Whenever equipped creature dies, draw two cards.", new TriggerCondition(TriggerType.Dies, TriggerSubject.Attached), new Mode("", new DrawCards(PlayerSet.You, 2)))));
                case "Lightning Greaves":
                    return Equipment("{0}", new Modification { Keywords = new[] { Keyword.Haste, Keyword.Shroud } }, "Equipped creature has haste and shroud.");
                case "Swiftfoot Boots":
                    return Equipment("{1}", new Modification { Keywords = new[] { Keyword.Hexproof, Keyword.Haste } }, "Equipped creature has hexproof and haste.");
                default: return null;
            }
        }

        // ---------------------------------------------------------------- Shorthands

        private static CardBehavior That(this CardBehavior behavior, Action<CardBehavior> also)
        {
            also(behavior);
            return behavior;
        }

        private static CardBehavior Keywords(params string[] keywords) => new CardBehavior().That(b => b.Keywords.AddRange(keywords));

        private static CardBehavior Mana(params ManaOption[] options) => new CardBehavior().That(b => b.ManaOptions.AddRange(options));

        private static CardBehavior Spell(Effect effect, params TargetSpec[] targets) => new CardBehavior().That(b => b.Spell = new SpellAbility(effect, targets));

        private static ManaOption[] OfAnyColor(Action<ManaOption> limit) =>
            new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G }.Select(color =>
            {
                var option = new ManaOption(color);
                limit(option);
                return option;
            }).ToArray();

        private static CardBehavior ShockLand(ManaType first, ManaType second) =>
            Mana(new ManaOption(first), new ManaOption(second)).That(b => b.Enters = new EntersRule { IsTapped = true, LifeToEnterUntapped = 2 });

        private static TriggeredAbility WhenEnters(string text, Effect effect) =>
            new TriggeredAbility(text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new Mode(text, effect));

        private static CardBehavior DestroyAndReplace(CardDefinition token) =>
            Spell(new Sequence(new DestroyPermanent(CardSet.Target()), new CreateToken(token, 1, PlayerSet.ControllerOf(CardSet.Target()))), TargetSpec.Permanent);

        private static CardBehavior Equipment(string cost, Modification change, string text) => new CardBehavior().That(b =>
        {
            b.Statics.Add(new StaticAbility(text) { AppliesTo = TriggerSubject.Attached, Change = change });
            b.Activated.Add(new ActivatedAbility("Equip " + cost, Cost.OfMana(cost), new Mode("", new AttachTo(CardSet.Source, CardSet.Target()), TargetSpec.YourCreature))
            {
                IsSorcerySpeed = true
            });
        });

        private static int CountGraveyardTypes(EffectContext context)
        {
            var types = new[] { "Artifact", "Battle", "Creature", "Enchantment", "Instant", "Kindred", "Land", "Planeswalker", "Sorcery" };
            var cards = context.State.LivingPlayers.SelectMany(p => p.Graveyard).ToList();
            return types.Count(type => cards.Any(c => c.Face.HasType(type)));
        }
    }
}

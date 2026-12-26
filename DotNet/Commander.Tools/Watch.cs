using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Tools
{
    /// <summary>
    /// Shows what a card really does. The same things happen in two games, one with the card and one without it, and whatever
    /// is different between them must be because of the card. It is meant for reading next to the text of the card.
    /// </summary>
    internal sealed class Watch
    {
        /// <summary>With HOLD=1 before the command, see <see cref="GameOptions.HoldsMoves"/>.</summary>
        internal static readonly bool HoldsMoves = Environment.GetEnvironmentVariable("HOLD") == "1";

        private static readonly CardDefinition Blank = MockDecks.Card("Blank", "{1}", "Artifact");
        private static readonly CardDefinition BlankSpell = MockDecks.Card("Blank", "{1}", "Instant");
        private static readonly CardDefinition Land = MockDecks.Card("AnyLand", "", "Land", "{T}: Add {W}{U}{B}{R}{G}.");

        private static readonly CardDefinition Murder = MockDecks.Card("Murder", "{B}", "Instant", "Destroy target permanent.");

        private static readonly CardDefinition Shock = MockDecks.Card("Shock", "{0}", "Sorcery", "Shock deals 2 damage to any target.");

        /// <summary>The games without the card are the same for all cards, so each is played only once.</summary>
        private static readonly Lazy<Watch> WithoutPermanent = Play(Blank, w => w.Run()), WithoutSpell = Play(BlankSpell, w => w.Run()), WithoutMore = Play(Blank, w => w.RunMore()), WithoutStillMore = Play(Blank, w => w.RunStillMore());

        private static Lazy<Watch> Play(CardDefinition card, Action<Watch> run) => new Lazy<Watch>(() =>
        {
            var watch = new Watch(card);
            run(watch);
            return watch;
        });

        private readonly GameEngine _engine;
        private readonly List<string> _choices = new List<string>();
        private readonly List<(string Stage, List<string> Changes, List<string> Choices)> _stages = new List<(string, List<string>, List<string>)>();
        private readonly CardInstance _card;
        private Dictionary<string, int> _before;

        public static int Print(int count, int first, IReadOnlyCollection<string> names)
        {
            var cards = PopularCards.Get(count).Skip(first).Where(c => names.Count == 0 || names.Any(c.HasName))
                .Where(c => DeckCoverageReport.Create("", new[] { c }).Cards[0].Level == CoverageLevel.Full).ToList();
            var results = new string[cards.Count];
            Parallel.For(0, cards.Count, i => results[i] = Of(cards[i]));
            foreach (var result in results) Console.WriteLine(result);
            return 0;
        }

        /// <summary>The same for every card in the ready-made decks.</summary>
        public static int PrintDecks()
        {
            var cards = BotGames.FindCards(PracticeDecks.CreateAll().SelectMany(d => d.AllEntries)).Values.Distinct().OrderBy(c => c.Name).ToList();
            foreach (var result in cards.AsParallel().AsOrdered().Select(Of)) Console.WriteLine(result);
            return 0;
        }

        /// <summary>
        /// Only for the triggered abilities that nothing sets off in the usual test game: many more things happen, and it says
        /// what each of them did, and which abilities were still never seen.
        /// </summary>
        public static int PrintMore(int count, int first, IReadOnlyCollection<string> names)
        {
            var cards = PopularCards.Get(count).Skip(first).Where(c => names.Count == 0 || names.Any(c.HasName))
                .Where(c => DeckCoverageReport.Create("", new[] { c }).Cards[0].Level == CoverageLevel.Full).ToList();
            foreach (var result in cards.AsParallel().AsOrdered().Select(More).Where(r => r != null)) Console.WriteLine(result);
            return 0;
        }

        private static string More(CardDefinition card)
        {
            var text = $"## {card.Name} {card.ManaCost} ({card.TypeLine}) {card.Power}/{card.Toughness}\n{card.OracleText}";
            try
            {
                var usual = new Watch(card);
                if (!usual._card.Face.IsPermanent) return null;
                var wanted = usual._card.Face.Behavior.Triggers.Select(t => t.Text).Distinct().ToList();
                usual.Run();
                wanted.RemoveAll(usual._fired.Contains);
                if (wanted.Count == 0) return null;
                foreach (var (run, without) in new[] { ((Action<Watch>)(w => w.RunMore()), WithoutMore), (w => w.RunStillMore(), WithoutStillMore) })
                {
                    if (wanted.Count == 0) break;
                    var with = new Watch(card);
                    run(with);
                    // Only what set off one of those abilities.
                    with._stages.RemoveAll(s => !with._firedIn.TryGetValue(s.Stage, out var fired) || !fired.Overlaps(wanted));
                    text += with.Compare(without.Value);
                    wanted.RemoveAll(with._fired.Contains);
                }
                return text + string.Concat(wanted.Select(w => "\nNEVER SEEN: " + w));
            }
            catch (Exception e)
            {
                return $"{text}\n!! {e.GetType().Name}: {e.Message}";
            }
        }

        private static string Of(CardDefinition card)
        {
            var text = string.Join("\n", new[] { $"## {card.Name} {card.ManaCost} ({card.TypeLine}) {card.Power}/{card.Toughness}", card.OracleText });
            try
            {
                var with = new Watch(card);
                with.Run();
                var without = (with._card.Face.IsPermanent ? WithoutPermanent : WithoutSpell).Value;
                text += with.Compare(without);
                for (var way = 1; way < with._ways; way++)
                {
                    var other = new Watch(card, way);
                    other.Play(other._card, "OR");
                    text += other.Compare(without);
                }
                return text;
            }
            catch (Exception e)
            {
                return $"{text}\n!! {e.GetType().Name}: {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("Commander.Core"))?.Trim()}";
            }
        }

        private Watch(CardDefinition card, int way = 0)
        {
            _way = way;
            var library = Enumerable.Range(0, 60).Select(i => (i % 5) switch
            {
                0 => MockDecks.BasicLand('G'),
                1 => MockDecks.Creature("LibElf", "{1}{G}", "Elf", 1, 1),
                2 => MockDecks.Card("LibShock", "{R}", "Instant", "LibShock deals 2 damage to any target."),
                3 => MockDecks.Card("LibRock", "{3}", "Artifact"),
                _ => MockDecks.Card("LibGlow", "{1}{W}", "Enchantment")
            }).ToList();
            var commander = MockDecks.Commander("Boss", "{2}{W}{U}{B}{R}{G}", "Human", 3, 3, "WUBRG");
            _engine = new GameEngine(1, Enumerable.Range(0, 3).Select(i => new PlayerSeat("P" + i, new[] { commander }, library)).ToList(),
                new GameOptions { AutoAssignDamage = true, StartingPlayerId = 0, HoldsMoves = HoldsMoves });
            _engine.Start();
            while (State.PendingChoice?.Type == ChoiceType.Mulligan) Submit(new ResolveChoice(State.DecisionPlayerId, State.PendingChoice.Id, 0));
            foreach (var player in State.Players)
            {
                foreach (var old in player.Hand.ToList()) _engine.MoveCard(old, ZoneType.Library);
                for (var i = 0; i < 6; i++) Put(player.PlayerId, Land);
                Put(player.PlayerId, MockDecks.Creature("Elf", "{1}{G}", "Elf", 2, 2));
                Put(player.PlayerId, MockDecks.Creature("Giant", "{4}{R}", "Giant", 5, 5));
                Put(player.PlayerId, MockDecks.Creature("Bird", "{2}{W}", "Bird", 3, 4, "Flying"));
                Put(player.PlayerId, MockDecks.Card("Rock", "{2}", "Artifact"));
                Put(player.PlayerId, MockDecks.Card("Glow", "{1}{W}", "Enchantment"));
                foreach (var zone in new[] { ZoneType.Graveyard, ZoneType.Hand })
                {
                    Put(player.PlayerId, zone == ZoneType.Hand ? MockDecks.Creature("Fox", "{2}{G}", "Fox", 3, 3) : MockDecks.Creature("Wolf", "{2}{G}", "Wolf", 3, 3), zone);
                    Put(player.PlayerId, MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target."), zone);
                    Put(player.PlayerId, MockDecks.BasicLand('B'), zone);
                    Put(player.PlayerId, MockDecks.Card("Ring", "{1}", "Artifact"), zone);
                }
            }
            GoTo(TurnStep.PrecombatMain, 0);
            _card = Put(0, card, ZoneType.Hand);
            _before = Describe();
        }

        private GameState State => _engine.State;

        private CardInstance Put(int player, CardDefinition card, ZoneType zone = ZoneType.Battlefield)
        {
            var instance = _engine.CreateCard(player, card, zone, false);
            instance.SummoningSickness = false;
            return instance;
        }

        private void Submit(GameAction action)
        {
            var top = State.Stack.Count > 0 && State.PendingChoice == null ? State.Stack[State.Stack.Count - 1] : null;
            if (top != null && top.SourceCardId == _card?.InstanceId && _watched != top)
            {
                _watched = top;
                _atStart = Describe();
            }
            var result = _engine.SubmitAction(action);
            Notice();
            if (result.Error != null) throw new InvalidOperationException($"{action.GetType().Name}: {result.Error}");
            if (_watched == null || State.Stack.Contains(_watched) || State.PendingChoice != null) return;
            var now = Describe();
            // A spell itself always moves.
            if (_watched.Kind != StackItemKind.Spell && now.Count == _atStart.Count && now.All(n => _atStart.TryGetValue(n.Key, out var count) && count == n.Value)) _choices.Add("NOTHING HAPPENS: " + _watched.Ability?.Text);
            _watched = null;
        }

        private readonly HashSet<string> _fired = new HashSet<string>();
        private readonly HashSet<string> _firedNow = new HashSet<string>();
        private readonly Dictionary<string, HashSet<string>> _firedIn = new Dictionary<string, HashSet<string>>();

        private void Notice()
        {
            if (_card == null) return;
            foreach (var item in State.Stack.Where(i => i.Kind != StackItemKind.Spell && i.SourceCardId == _card.InstanceId && i.Ability != null)) _firedNow.Add(item.Ability.Text);
        }

        private readonly int _way;
        private int _ways = 1;
        private StackItem _watched;
        private Dictionary<string, int> _atStart;

        private void Run()
        {
            // Spells that need another spell get one that somebody has just cast.
            if (!_card.Face.IsPermanent && _card.Definition.OracleText.Contains("spell") && !LegalActionGenerator.GetPlays(State, 0).OfType<CastSpell>().Any(p => p.CardId == _card.InstanceId))
            {
                Submit(new CastSpell(0, Put(0, Shock, ZoneType.Hand).InstanceId, targets: new[] { GameTarget.Player(1) }));
            }
            Play(_card, "CAST");
            if (_card.IsTapped) ((IGameEffects)_engine).SetTapped(_card.InstanceId, false);
            _before = Describe();
            foreach (var zone in new[] { ZoneType.Hand, ZoneType.Graveyard })
            {
                for (var i = 0; i < _card.Face.Behavior.Activated.Count; i++)
                {
                    if (_card.Face.Behavior.Activated[i].Zone != zone) continue;
                    var other = Put(0, _card.Definition, zone);
                    Fill(0);
                    _before = Describe();
                    if (_engine.SubmitAction(new ActivateAbility(0, other.InstanceId, i)).Error is string error) _choices.Add("cannot: " + error);
                    Settle();
                    Close("FROM " + zone + " " + i);
                }
            }
            if (_card.Zone == ZoneType.Battlefield)
            {
                _card.SummoningSickness = false;
                for (var i = 0; i < _card.Effective.Activated.Count; i++)
                {
                    var ability = _card.Effective.Activated.ElementAt(i);
                    if (ability.Zone != ZoneType.Battlefield) continue;
                    Fill(0);
                    if (ability.IsLoyalty)
                    {
                        // Every ability of a planeswalker gets its turn.
                        _card.ForgetUses();
                        ((IGameEffects)_engine).AddCounters(_card.InstanceId, CounterType.Loyalty, Math.Max(0, 12 - _card.Loyalty));
                        _before = Describe();
                    }
                    var result = _engine.SubmitAction(new ActivateAbility(0, _card.InstanceId, i));
                    if (result.Error == null) Settle();
                    else _choices.Add("cannot: " + result.Error);
                    Close("USE " + ability.Text.Substring(0, Math.Min(30, ability.Text.Length)));
                    if (_card.Zone != ZoneType.Battlefield) Put(0, _card.Definition);
                    if (_card.IsTapped) ((IGameEffects)_engine).SetTapped(_card.InstanceId, false);
                    _before = Describe();
                }
            }
            if (!_card.Face.IsPermanent)
            {
                Do("MY END", () => GoTo(TurnStep.Upkeep, 1));
                Do("TO MY TURN", () => GoTo(TurnStep.PrecombatMain, 0));
                return;
            }
            if (!_card.Face.HasType("Land")) Play(Find(0, ZoneType.Hand, "Swamp"), "MY LAND");
            Play(Find(0, ZoneType.Hand, "Fox"), "MY FOX");
            Play(Find(0, ZoneType.Hand, "Ring"), "MY RING");
            Play(Find(0, ZoneType.Hand, "Bolt"), "MY BOLT");
            Do("MY ELF DIES", () => Kill(0, "Elf"));
            Do("P1 ELF DIES", () => Kill(1, "Elf"));
            Fight(0, 1, "I ATTACK P1");
            Do("MY END", () => GoTo(TurnStep.Upkeep, 1));
            Do("P1 DRAW", () => GoTo(TurnStep.PrecombatMain, 1));
            Play(Find(1, ZoneType.Hand, "Fox"), "P1 FOX");
            Play(Find(1, ZoneType.Hand, "Ring"), "P1 RING");
            Fight(1, 0, "P1 ATTACKS ME");
            Do("TO MY TURN", () => GoTo(TurnStep.PrecombatMain, 0));
            if (_card.Zone == ZoneType.Battlefield) Do("CARD DIES", () => Kill(_card));
        }

        /// <summary>One kind of thing after the other, each caused by a spell of the first player.</summary>
        private void RunMore()
        {
            Play(_card, "CAST");
            Do("COMMANDER", () => Play(State.GetPlayer(0).GetZone(ZoneType.Command).FirstOrDefault(c => c.IsCommander), "COMMANDER"));
            foreach (var (stage, text) in new[]
            {
                ("GAIN LIFE", "You gain 3 life."), ("P1 GAINS LIFE", "Each opponent gains 3 life."), ("LOSE LIFE", "Each player loses 1 life."),
                ("DRAW 2", "Draw two cards."), ("P1 DRAWS 2", "Each opponent draws two cards."), ("SCRY", "Scry 2."), ("SURVEIL", "Surveil 2."),
                ("MILL", "Each player mills five cards."), ("DISCARD", "Discard three cards."), ("P1 DISCARDS", "Each opponent discards three cards."),
                ("TREASURE", "Create two Treasure tokens."), ("FOOD", "Create a Food token."), ("CLUE", "Investigate."), ("TOKEN", "Create a 1/1 green Elf creature token."), ("COUNTER", "Put a +1/+1 counter on target creature you control."),
                ("MINUS COUNTER", "Put a -1/-1 counter on target creature you control."), ("PROLIFERATE", "Proliferate."), ("POISON", "Each opponent gets a poison counter."),
                ("TARGET MINE", "Target creature you control gains trample until end of turn."), ("HURT", "This spell deals 1 damage to each creature and each player."),
                ("BLINK", "Exile target creature you control, then return it to the battlefield under its owner's control."), ("BOUNCE", "Return target creature you control to its owner's hand."),
                ("EXILE", "Exile target creature an opponent controls."), ("REGROW", "Return target card from your graveyard to your hand."), ("REANIMATE", "Return target creature card from your graveyard to the battlefield."),
                ("EXILE GRAVEYARDS", "Exile all graveyards."), ("SACRIFICE", "Each player sacrifices a creature of their choice."), ("SACRIFICE ARTIFACT", "Each player sacrifices an artifact of their choice."),
                ("SACRIFICE ENCHANTMENT", "Each player sacrifices an enchantment of their choice."), ("SACRIFICE LAND", "Each player sacrifices a land of their choice."),
                ("SEARCH", "Each player searches their library for a basic land card, puts it onto the battlefield tapped, then shuffles."), ("MONARCH", "You become the monarch."), ("RING", "The Ring tempts you."), ("ENERGY", "You get {E}{E}{E}.")
            }) Play(Put(0, MockDecks.Card("Event", "{2}{R}", "Sorcery", text), ZoneType.Hand), stage);
            Play(Put(0, MockDecks.Card("Changer", "{4}{U}", "Creature — Shapeshifter", "Changeling\nHaste", 4, 4), ZoneType.Hand), "CHANGELING");
            Play(Put(0, MockDecks.Card("Legend", "{5}{W}{B}", "Legendary Artifact Creature — Construct", "Haste\nFlying", 6, 6), ZoneType.Hand), "LEGEND");
            Play(Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {0}"), ZoneType.Hand), "EQUIPMENT");
            Play(Put(0, MockDecks.Card("Cloak", "{G}", "Enchantment — Aura", "Enchant creature you control\nEnchanted creature gets +1/+1."), ZoneType.Hand), "AURA");
            Do("EQUIP", () => _engine.SubmitAction(new ActivateAbility(0, Find(0, ZoneType.Battlefield, "Sword").InstanceId, 0, targets: new[] { GameTarget.Card(Find(0, ZoneType.Battlefield, "Legend").InstanceId) })));
            Do("SWORD DIES", () => Kill(0, "Sword"));
            Do("CHANGELING DIES", () => Kill(0, "Changer"));
            Play(Put(0, MockDecks.Card("Changer", "{4}{U}", "Creature — Shapeshifter", "Changeling\nHaste", 4, 4), ZoneType.Hand), "CHANGELING");
            Do("ATTACKED CARD", () => { if (_card.Face.HasType("Aura")) return; if (_card.Face.HasType("Equipment")) Attach(); });
            Fight(0, 1, "ALL ATTACK P1");
            Do("MY END", () => GoTo(TurnStep.Upkeep, 1));
            Do("P1 MAIN", () => GoTo(TurnStep.PrecombatMain, 1));
            Fight(1, 0, "P1 ATTACKS ME, BLOCKED", blocks: true);
            Do("TO MY TURN", () => GoTo(TurnStep.PrecombatMain, 0));
            Fight(0, 1, "ALL ATTACK P1, BLOCKED", blocks: true);
        }

        /// <summary>What <see cref="RunMore"/> has no place for: mana, cycling, what opponents do, single attackers, and a lot of everything.</summary>
        private void RunStillMore()
        {
            for (var i = 0; i < 3; i++) Put(1, MockDecks.BasicLand('R'));
            foreach (var player in State.Players) player.Life = 100;
            _before = Describe();
            var second = Put(0, _card.Definition, ZoneType.Hand);
            Do("CYCLE", () => Use(second, a => a.CardId == second.InstanceId));
            Play(_card, "CAST");
            Do("COMMANDER", () => Play(State.GetPlayer(0).GetZone(ZoneType.Command).FirstOrDefault(c => c.IsCommander), "COMMANDER"));
            // An Aura or Equipment is worn by the one that attacks alone.
            var hero = Put(0, MockDecks.Card("Hero", "{4}{W}", "Legendary Creature — Human", "Haste", 6, 9));
            if (_card.Zone == ZoneType.Battlefield && (_card.Face.HasType("Aura") || _card.Face.HasType("Equipment"))) ((IGameEffects)_engine).Attach(_card.InstanceId, hero.InstanceId);
            Do("COUNTERS", () => ((IGameEffects)_engine).AddCounters(hero.InstanceId, CounterType.PlusOnePlusOne, 1));
            Do("TOKENS", () => { foreach (var token in new[] { "Treasure", "Food", "Clue" }) ((IGameEffects)_engine).CreateTokens(0, MockDecks.Card(token, "", "Token Artifact — " + token), 1, false); });
            foreach (var token in new[] { "Treasure", "Food", "Clue" }) Do("SACRIFICE " + token.ToUpperInvariant(), () => { if (Find(0, ZoneType.Battlefield, token) is CardInstance t) ((IGameEffects)_engine).Sacrifice(new[] { t.InstanceId }); });
            Do("TAP CARD", () => { if (_card.Zone == ZoneType.Battlefield) ((IGameEffects)_engine).SetTapped(_card.InstanceId, true); });
            Do("UNTAP CARD", () => { if (_card.Zone == ZoneType.Battlefield) ((IGameEffects)_engine).SetTapped(_card.InstanceId, false); });
            Do("MANA FROM CARD", () => Use(_card, a => a.CardId == _card.InstanceId && _card.Face.HasType("Land")));
            Do("MANA FROM LAND", () => Use(Find(0, ZoneType.Battlefield, "Forest") ?? Put(0, MockDecks.BasicLand('G')), a => true));
            Play(Find(0, ZoneType.Hand, "Swamp"), "MY LAND");
            Play(Put(0, MockDecks.Card("Colossus", "{9}", "Artifact Creature — Construct", "", 9, 9), ZoneType.Hand), "COLOSSUS");
            Play(Put(0, MockDecks.Card("Spree", "{W}{U}{B}{R}{G}", "Sorcery", "You gain 1 life."), ZoneType.Hand), "GOLD SPELL");
            var free = Put(0, MockDecks.Card("Gift", "{0}", "Artifact"), ZoneType.Hand);
            Play(free, "FREE SPELL");
            Fight(0, 1, "ATTACK ALONE", only: hero);
            Do("MY END", () => GoTo(TurnStep.Upkeep, 1));
            Do("P1 MAIN", () => GoTo(TurnStep.PrecombatMain, 1));
            Play(Find(1, ZoneType.Hand, "Swamp"), "P1 LAND");
            Play(Put(1, MockDecks.Card("Tale", "{2}{R}", "Sorcery", "You gain 1 life."), ZoneType.Hand), "P1 SORCERY");
            Play(Find(1, ZoneType.Hand, "Ring"), "P1 ARTIFACT");
            Play(Find(1, ZoneType.Hand, "Fox"), "P1 CREATURE");
            Play(Put(1, MockDecks.Card("Gift", "{0}", "Artifact"), ZoneType.Hand), "P1 FREE SPELL");
            Play(Put(1, MockDecks.Card("Poke", "{R}", "Sorcery", "Target creature an opponent controls gets +0/+1 until end of turn."), ZoneType.Hand), "P1 CRIME");
            Do("P1 MANA", () => Use(Put(1, MockDecks.BasicLand('R')), a => true));
            Do("P1 ABILITY", () => Use(Put(1, MockDecks.Card("Gadget", "{1}", "Artifact Creature — Construct", "{0}: You gain 1 life.", 1, 1)), a => true));
            Do("P1 END", () => GoTo(TurnStep.Upkeep, 2));
            Do("TO MY TURN", () => GoTo(TurnStep.PrecombatMain, 0));
            foreach (var small in State.GetPlayer(0).Battlefield.Where(c => c.IsCreature && c != _card).ToList()) ((IGameEffects)_engine).AddCounters(small.InstanceId, CounterType.PlusOnePlusOne, 1);
            Put(0, MockDecks.Card("Scout", "{1}{R}", "Creature — Human Zombie Scout", "Haste\nFlying", 7, 7));
            ((IGameEffects)_engine).CreateTokens(0, MockDecks.Card("Zombie", "", "Token Creature — Zombie", "Haste\nFlying", 7, 7), 1, false);
            Do("GROW", () => { });
            Fight(0, 1, "ALL ATTACK P1");
            Do("PLAGUE", () => { foreach (var c in State.Players.SelectMany(p => p.Battlefield).Where(c => c.IsCreature && c.Name is "Bird" or "Elf").ToList()) ((IGameEffects)_engine).AddCounters(c.InstanceId, CounterType.MinusOneMinusOne, 9); });
            // A lot of everything, for the conditions that count something.
            foreach (var letter in "WUBRGWUBRGWUBRGWWWWUUUUBBBBRRRRGGGG") Put(0, MockDecks.BasicLand(letter));
            foreach (var name in new[] { "Hill", "Lake", "Moor", "Wood", "Cave" }) Put(0, MockDecks.Card(name, "", "Land"));
            for (var i = 0; i < 5; i++) Put(0, MockDecks.Creature("Ghoul", "{B}", "Zombie", 1, 1), ZoneType.Graveyard);
            if (_card.Zone == ZoneType.Battlefield) foreach (var kind in new[] { "growth", "charge", "quest", "hour", "lore" }) if (_card.Definition.OracleText.Contains(kind + " counter")) ((IGameEffects)_engine).AddCounters(_card.InstanceId, kind, 20);
            Do("LOTS", () => ((IGameEffects)_engine).CreateTokens(0, MockDecks.Card("Treasure", "", "Token Artifact — Treasure"), 30, false));
            Play(Put(0, MockDecks.BasicLand('R'), ZoneType.Hand), "MY LAND WITH LOTS");
            Do("MY END WITH LOTS", () => GoTo(TurnStep.Upkeep, 1));
            Do("MY TURN WITH LOTS", () => GoTo(TurnStep.PrecombatMain, 0));
        }

        /// <summary>The first ability of a card that is allowed now and that matches.</summary>
        private void Use(CardInstance card, Func<ActivateAbility, bool> which)
        {
            if (State.Decision != DecisionType.Priority) return;
            Fill(card.OwnerId);
            if (LegalActionGenerator.GetPlays(State, card.OwnerId).OfType<ActivateAbility>().FirstOrDefault(a => a.CardId == card.InstanceId && which(a)) is ActivateAbility use && _engine.SubmitAction(use).Error is string error) _choices.Add("cannot: " + error);
        }

        /// <summary>The card itself, if it is an Equipment, goes onto a creature that is large enough to survive.</summary>
        private void Attach()
        {
            var on = Find(0, ZoneType.Battlefield, "Legend");
            if (on != null && _card.Zone == ZoneType.Battlefield) ((IGameEffects)_engine).Attach(_card.InstanceId, on.InstanceId);
        }

        private CardInstance Find(int player, ZoneType zone, string name) => State.GetPlayer(player).GetZone(zone).LastOrDefault(c => c.Name == name);

        private void Kill(int player, string name)
        {
            if (Find(player, ZoneType.Battlefield, name) is CardInstance card) Kill(card);
        }

        /// <summary>With a spell, so that everything triggers as usual.</summary>
        private void Kill(CardInstance card)
        {
            if (!State.TryGetCard(card.InstanceId, out _) || State.ActivePlayerId != 0) return;
            var murder = Put(0, Murder, ZoneType.Hand);
            Fill(0);
            var result = _engine.SubmitAction(new CastSpell(0, murder.InstanceId, targets: new[] { GameTarget.Card(card.InstanceId) }));
            if (result.Error != null) _choices.Add("cannot: " + result.Error);
        }

        private void Fill(int player)
        {
            foreach (ManaType type in Enum.GetValues(typeof(ManaType))) for (var i = 0; i < 6; i++) State.GetPlayer(player).ManaPool.Add(type);
        }

        private void Play(CardInstance card, string stage)
        {
            if (card == null || State.IsGameOver) return;
            Fill(card.OwnerId);
            var result = card.Face.HasType("Land") ? _engine.SubmitAction(new PlayLand(card.OwnerId, card.InstanceId)) : _engine.SubmitAction(new CastSpell(card.OwnerId, card.InstanceId));
            if (result.Error != null) _choices.Add("cannot: " + result.Error);
            Settle();
            Close(stage);
        }

        private void Do(string stage, Action what)
        {
            if (State.IsGameOver) return;
            what();
            Settle();
            Close(stage);
        }

        private void Fight(int attacker, int defender, string stage, bool blocks = false, CardInstance only = null) => Do(stage, () =>
        {
            _blocks = blocks;
            GoTo(TurnStep.DeclareAttackers, attacker);
            if (State.Decision != DecisionType.DeclareAttackers) return;
            var attacks = LegalActionGenerator.GetPossibleAttacks(State, attacker).Where(a => a.Target.PlayerId == defender && (only == null || a.AttackerId == only.InstanceId)).GroupBy(a => a.AttackerId).Select(g => g.First()).ToArray();
            if (_engine.SubmitAction(new DeclareAttackers(attacker, attacks)).Error != null) AttackSomehow();
            GoTo(TurnStep.PostcombatMain, attacker);
            _blocks = false;
        });

        private bool _blocks;

        /// <summary>With as many blockers as can block something, each a different attacker if possible.</summary>
        private void Block()
        {
            var player = State.DecisionPlayerId;
            var all = _blocks ? LegalActionGenerator.GetPossibleBlocks(State, player).GroupBy(b => b.BlockerId).Select((g, i) => g.ElementAt(i % g.Count())).ToArray() : Array.Empty<BlockDeclaration>();
            if (all.Length > 0 && _engine.SubmitAction(new DeclareBlockers(player, all)).Error == null) return;
            // Without blockers, unless some have to block.
            if (_engine.SubmitAction(new DeclareBlockers(player)).Error == null) return;
            Submit(LegalActionGenerator.GetLegalActions(State, player).OfType<DeclareBlockers>().First());
        }

        /// <summary>Passes until the stack is empty.</summary>
        private void Settle()
        {
            for (var i = 0; i < 400 && !State.IsGameOver; i++)
            {
                if (State.Decision == DecisionType.Choice) Answer();
                else if (State.Decision == DecisionType.Priority && State.Stack.Count > 0) Submit(new PassPriority(State.DecisionPlayerId));
                else return;
            }
        }

        /// <summary>Without attackers, unless some have to attack.</summary>
        private void AttackSomehow()
        {
            if (_engine.SubmitAction(new DeclareAttackers(State.DecisionPlayerId)).Error == null) return;
            var forced = LegalActionGenerator.GetLegalActions(State, State.DecisionPlayerId).OfType<DeclareAttackers>().First();
            Submit(forced);
        }

        private void GoTo(TurnStep step, int player)
        {
            for (var i = 0; i < 1000 && !State.IsGameOver; i++)
            {
                if (State.Step == step && State.ActivePlayerId == player && State.Stack.Count == 0 && State.Decision != DecisionType.Choice) return;
                switch (State.Decision)
                {
                    case DecisionType.Choice: Answer(); break;
                    case DecisionType.DeclareAttackers: AttackSomehow(); break;
                    case DecisionType.DeclareBlockers: Block(); break;
                    default: Submit(new PassPriority(State.DecisionPlayerId)); break;
                }
            }
        }

        private void Answer()
        {
            var ask = State.PendingChoice;
            var options = ask.Options.ToList();
            var index = options.FindIndex(o => !o.IsCancel);
            int Seek(Func<ChoiceOption, bool> what) => options.FindIndex(o => !o.IsCancel && what(o));
            switch (ask.Type)
            {
                // Kicked or not, and one mode after the other.
                case ChoiceType.CastingOption:
                case ChoiceType.Mode:
                    var count = options.Count(o => !o.IsCancel);
                    _ways = Math.Max(_ways, count);
                    index = options.FindIndex(o => !o.IsCancel) + (_way < count ? _way : 0);
                    break;
                case ChoiceType.YesOrNo: index = Seek(o => o.Value != 0); break;
                // Others do not pay, so that one sees what happens then.
                case ChoiceType.Payment: index = ask.PlayerId == 0 ? Math.Max(Seek(o => o.Label.StartsWith("Pay ")), 0) : options.Count - 1; break;
                case ChoiceType.X: index = Math.Max(Seek(o => o.Label.EndsWith(" 3")), 0); break;
                case ChoiceType.Target: index = Seek(o => o.Target.PlayerId == 1 || (o.Target.CardId is int id && State.TryGetCard(id, out var card) && card.ControllerId == 1)); break;
            }
            if (index < 0) index = Math.Max(0, options.FindIndex(o => !o.IsCancel));
            _choices.Add($"P{ask.PlayerId} {ask.Type}: {Shorten(ask.Prompt).Replace("~: ", "")} [{string.Join("/", options.Where(o => !o.IsCancel).Select(o => o.Label).Distinct().Take(4))}{(options.Count > 5 ? "/.." + options.Count : "")}] -> {options[index].Label}");
            Submit(new ResolveChoice(ask.PlayerId, ask.Id, index));
        }

        private string Shorten(string text) => text.Replace(_card.Name, "~");

        private void Close(string stage)
        {
            var now = Describe();
            var changes = now.Keys.Union(_before.Keys).Select(key => (Key: key, Change: now.GetValueOrDefault(key) - _before.GetValueOrDefault(key)))
                .Where(c => c.Change != 0).Select(c => $"{(c.Change > 0 ? "+" : "")}{c.Change} {c.Key}").ToList();
            Notice();
            _stages.Add((stage, changes, _choices.ToList()));
            _fired.UnionWith(_firedNow);
            _firedIn[stage] = new HashSet<string>(_firedNow);
            _firedNow.Clear();
            _choices.Clear();
            _before = now;
        }

        /// <summary>How often each thing is there.</summary>
        private Dictionary<string, int> Describe()
        {
            var all = new List<string>();
            var result = new Dictionary<string, int>();
            foreach (var player in State.Players)
            {
                var name = "P" + player.PlayerId;
                result[name + " life"] = player.Life;
                result[name + " library"] = player.Library.Count;
                result[name + " mana"] = player.ManaPool.Total;
                result[name + " poison"] = player.PoisonCounters;
                foreach (var counter in player.Counters) result[$"{name} {counter.Key}"] = counter.Value;
                if (State.MonarchId == player.PlayerId) all.Add(name + " is the monarch");
                if (player.HasLost) all.Add(name + " LOST");
                foreach (var zone in new[] { ZoneType.Hand, ZoneType.Graveyard, ZoneType.Exile, ZoneType.Command }) all.AddRange(player.GetZone(zone).Select(c => $"{name} {zone} {(zone == ZoneType.Hand && (player.PlayerId > 0 || c.Name.StartsWith("Lib")) ? "card" : c.Name)}"));
                foreach (var card in player.Battlefield)
                {
                    var looks = card.Effective;
                    var types = looks.Types.Except(card.Face.Types).ToList();
                    all.Add($"{name} {(card.IsToken ? "token " : "")}{card.Name}{(looks.HasType("Creature") ? $" {card.Power}/{card.Toughness}" : "")}{(card.IsTapped ? " tapped" : "")}{(types.Count == 0 ? "" : " <" + (types.Count > 9 ? "all types" : string.Join(" ", types)) + ">")}" +
                        $"{(looks.Keywords.Any(k => card.Name != "Bird" || k != "Flying") ? " {" + string.Join(", ", looks.Keywords.OrderBy(k => k)) + "}" : "")}{string.Concat(card.Counters.Where(c => c.Value != 0).Select(c => $" [{c.Value} {c.Key}]"))}" +
                        $"{(card.DamageMarked > 0 ? $" ({card.DamageMarked} damage)" : "")}{(card.AttachedToId is int id && State.TryGetCard(id, out var on) ? " on " + on.Name : "")}{(card.OwnerId != player.PlayerId ? " (P" + card.OwnerId + "'s)" : "")}");
                }
            }
            foreach (var group in all.GroupBy(a => a)) result[group.Key] = group.Count();
            return result;
        }

        private string Compare(Watch other)
        {
            var result = "";
            foreach (var (stage, changes, choices) in _stages)
            {
                var same = other._stages.FirstOrDefault(s => s.Stage == stage);
                var mine = changes.Except(same.Changes ?? new List<string>()).ToList();
                var missing = (same.Changes ?? new List<string>()).Except(changes).Where(m => !m.Contains("Blank")).ToList();
                var asked = choices.Where(c => !c.Contains("Bolt: choose")).Except(same.Choices ?? new List<string>()).ToList();
                // What always happens: the card goes from one place to the next, and creatures tap to attack.
                mine.RemoveAll(m => m == $"-1 P0 Hand {_card.Name}" || (stage == "CARD DIES" && m == $"+1 P0 Graveyard {_card.Name}") || (stage is "CAST" or "OR" && !_card.Face.IsPermanent && m == $"+1 P0 Graveyard {_card.Name}"));
                mine = Merge(mine);
                if (stage == "TO MY TURN" || stage.Contains("ATTACK")) mine.RemoveAll(m => m.Contains(" => ") && m.Replace(" tapped", "").Split(" => ") is var halves && (halves.Length < 2 || halves[0].EndsWith(halves[1])));
                // Its own attack.
                if (stage == "I ATTACK P1") mine.RemoveAll(m => m == $"-{8 + _card.Power} P1 life");
                if (stage == "I ATTACK P1" && !mine.Any(m => m.Contains("P1 life"))) missing.RemoveAll(m => m == "-8 P1 life");
                if (stage is "CAST" or "OR" && _card.Face.IsPermanent) mine.RemoveAll(m => m.EndsWith("P0 mana") && m.StartsWith("-"));
                if (stage is "CAST" or "OR") mine.RemoveAll(m => m == $"+1 P0 {_card.Name}" || (_card.Face.HasType("Creature") && m.StartsWith($"+1 P0 {_card.Name} {_card.Definition.Power}/{_card.Definition.Toughness}") && !m.Contains("[")));
                if (stage == "CARD DIES") mine.RemoveAll(m => m.StartsWith("-1 P0 " + _card.Name));
                if (mine.Count + missing.Count + asked.Count == 0) continue;
                result += $"\n{stage}: {string.Join("; ", asked.Take(9))}{(asked.Count > 0 ? " => " : "")}{string.Join(", ", mine.Take(24))}{(missing.Count > 0 && stage is not ("CAST" or "OR") ? " INSTEAD OF " + string.Join(", ", Merge(missing).Take(8)) : "")}";
            }
            return result;
        }

        /// <summary>Writes "Elf 2/2 => 3/3" for a permanent that has changed.</summary>
        private static List<string> Merge(List<string> changes)
        {
            var result = changes.ToList();
            foreach (var old in changes.Where(c => c.StartsWith("-1 P")))
            {
                var name = System.Text.RegularExpressions.Regex.Match(old.Substring(3), @"^P\d (?!Hand|Graveyard|Exile|Command|life|library)(?:token )?[^\d{\[]+(?= )");
                if (!name.Success) continue;
                var index = result.FindIndex(c => c.StartsWith("+1 " + name.Value + " "));
                if (index < 0) continue;
                result[index] = old.Substring(3) + " => " + result[index].Substring(4 + name.Length);
                result.Remove(old);
            }
            return result;
        }
    }
}

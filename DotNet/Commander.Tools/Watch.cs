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
        private static readonly CardDefinition Blank = MockDecks.Card("Blank", "{1}", "Artifact");
        private static readonly CardDefinition BlankSpell = MockDecks.Card("Blank", "{1}", "Instant");
        private static readonly CardDefinition Land = MockDecks.Card("AnyLand", "", "Land", "{T}: Add {W}{U}{B}{R}{G}.");

        private static readonly CardDefinition Murder = MockDecks.Card("Murder", "{B}", "Instant", "Destroy target permanent.");

        private static readonly CardDefinition Shock = MockDecks.Card("Shock", "{0}", "Sorcery", "Shock deals 2 damage to any target.");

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

        private static string Of(CardDefinition card)
        {
            var text = string.Join("\n", new[] { $"## {card.Name} {card.ManaCost} ({card.TypeLine}) {card.Power}/{card.Toughness}", card.OracleText });
            try
            {
                var with = new Watch(card);
                with.Run();
                var without = new Watch(with._card.Face.IsPermanent ? Blank : BlankSpell);
                without.Run();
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
                new GameOptions { AutoAssignDamage = true, StartingPlayerId = 0 });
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
            if (result.Error != null) throw new InvalidOperationException($"{action.GetType().Name}: {result.Error}");
            if (_watched == null || State.Stack.Contains(_watched) || State.PendingChoice != null) return;
            var now = Describe();
            // A spell itself always moves.
            if (_watched.Kind != StackItemKind.Spell && now.Count == _atStart.Count && now.All(n => _atStart.TryGetValue(n.Key, out var count) && count == n.Value)) _choices.Add("NOTHING HAPPENS: " + _watched.Ability?.Text);
            _watched = null;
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

        private void Fight(int attacker, int defender, string stage) => Do(stage, () =>
        {
            GoTo(TurnStep.DeclareAttackers, attacker);
            if (State.Decision != DecisionType.DeclareAttackers) return;
            var attacks = LegalActionGenerator.GetPossibleAttacks(State, attacker).Where(a => a.Target.PlayerId == defender).GroupBy(a => a.AttackerId).Select(g => g.First()).ToArray();
            if (_engine.SubmitAction(new DeclareAttackers(attacker, attacks)).Error != null) AttackSomehow();
            GoTo(TurnStep.PostcombatMain, attacker);
        });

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
                    case DecisionType.DeclareBlockers: Submit(new DeclareBlockers(State.DecisionPlayerId)); break;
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
                case ChoiceType.Payment: index = ask.PlayerId == 0 ? 0 : options.Count - 1; break;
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
            _stages.Add((stage, changes, _choices.ToList()));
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
                if (stage == "TO MY TURN" || stage.Contains("ATTACK")) mine.RemoveAll(m => m.Contains(" => ") && m.Replace(" tapped", "").Split(" => ") is var halves && halves[0].EndsWith(halves[1]));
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

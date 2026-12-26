using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Real cards on random boards. What the game does is compared with a plain search that tries everything in every order.
    public sealed partial class ManaPlannerTests
    {
        /// <summary>
        /// What each of them can make: "1>WU" is a Signet, and "*" any one color. "#" stands for as many as there are Swamps, and "@" for as many as there are
        /// artifacts. "-1" is a life that it costs, "e" one energy, "^" one of several counters, and "!" that it is sacrificed.
        /// </summary>
        private const string ManaCards = @"Plains: W|Island: U|Swamp: B|Tundra: W U|Scrubland: W B|Underground Sea: U B|Azorius Chancery: WU|Orzhov Basilica: WB|Dimir Aqueduct: UB
            |Adarkar Wastes: C W-1 U-1|Caves of Koilos: C W-1 B-1|Underground River: C U-1 B-1|Talisman of Progress: C W-1 U-1|Talisman of Hierarchy: C W-1 B-1|Talisman of Dominance: C U-1 B-1
            |Azorius Signet: 1>WU|Orzhov Signet: 1>WB|Dimir Signet: 1>UB|Skycloud Expanse: 1>WU|Darkwater Catacombs: 1>UB
            |Mystic Gate: C W/U>WW W/U>WU W/U>UU|Fetid Heath: C W/B>WW W/B>WB W/B>BB|Sunken Ruins: C U/B>UU U/B>UB U/B>BB|Prismatic Lens: C 1>*|Unknown Shores: C 1>*
            |Mana Confluence: *-1|Sol Ring: CC|Mind Stone: C|Ancient Tomb: CC-2|Thran Dynamo: CCC|Gilded Lotus: ***|Lotus Petal: *!|Crystal Vein: C CC!|Avacyn's Pilgrim: W|Birds of Paradise: *";

        /// <summary>These depend on what else is there.</summary>
        private const string MoreManaCards = @"Cabal Coffers: 1+1>B#|Magus of the Coffers: 1+1>B#|Uthros, Titanic Godcore: U U>U@|Urborg, Tomb of Yawgmoth: B|City of Brass: *-1
            |Vivid Creek: U *^|Aether Hub: C *e|Solar Transformer: C *e|Gemstone Mine: *!|Peat Bog: BB!|Lotus Petal: *!|Crystal Vein: C CC!";

        /// <summary>One way to use a card for its mana.</summary>
        private struct Way
        {
            public string[] Price;
            public string Mana;
            public int Life;
            public int Energy;

            /// <summary>It is sacrificed. A land is worth as much as three other things.</summary>
            public bool Leaves;

            /// <summary>What does not come back, where half of a sacrifice is 1.</summary>
            public int Lost;
        }

        private sealed class ManaCard
        {
            public ManaCard(string line)
            {
                var parts = line.Trim().Split(new[] { ": " }, StringSplitOptions.None);
                Name = parts[0];
                Card = Name == "Plains" || Name == "Island" || Name == "Swamp" ? MockDecks.BasicLand(parts[1][0]) : RealCards.Real(Name);
                foreach (var way in parts[1].Split(' ').SelectMany(w => w.Contains("*") ? "WUBRG".Select(color => w.Replace('*', color)) : new[] { w }))
                {
                    var mana = way.Substring(way.IndexOf('>') + 1);
                    Ways.Add(new Way
                    {
                        Price = way.Contains(">") ? way.Split('>')[0].Split('+') : new string[0], Mana = new string(mana.TakeWhile(c => char.IsUpper(c) || c == '#' || c == '@').ToArray()),
                        Life = mana.Contains("-") ? mana[mana.IndexOf('-') + 1] - '0' : 0, Energy = mana.Count(c => c == 'e'), Leaves = mana.Contains("!"),
                        Lost = mana.Contains("!") ? (IsLand ? 6 : 2) : mana.Contains("^") || mana.Contains("e") ? 1 : 0
                    });
                }
                Worth = Math.Max(1, Ways.Max(u => u.Mana.Length - u.Price.Length));
            }

            public string Name { get; }
            public CardDefinition Card { get; }
            public List<Way> Ways { get; } = new List<Way>();

            /// <summary>How much mana it gives up to use it now.</summary>
            public int Worth { get; }
            public bool IsCreature => Card.TypeLine.StartsWith("Creature", StringComparison.Ordinal);
            public bool IsArtifact => Card.TypeLine.StartsWith("Artifact", StringComparison.Ordinal);
            public bool IsLand => Card.TypeLine.Contains("Land");
        }

        private static List<ManaCard> ReadCards(string text) => text.Split('|').Select(line => new ManaCard(line)).ToList();
        private static readonly List<ManaCard> AllManaCards = ReadCards(ManaCards);

        /// <summary>What a player could use for mana, and what changes that.</summary>
        private sealed class Board
        {
            public Board(IReadOnlyList<ManaCard> cards, int life, int energy = 0, string other = null) => (Cards, Life, Energy, Other) = (cards, life, energy, other);

            public IReadOnlyList<ManaCard> Cards { get; }
            public int Life { get; }
            public int Energy { get; }

            /// <summary>The name of a permanent that changes what the others cost, or null.</summary>
            public string Other { get; }

            /// <summary>What a card could do now.</summary>
            /// <param name="index">Which card.</param>
            /// <param name="used">Those that have been used already, as one bit for each.</param>
            /// <param name="gone">Those that have been sacrificed.</param>
            public IEnumerable<Way> FindWays(int index, int used, int gone)
            {
                var card = Cards[index];
                var there = Cards.Where((_, i) => (gone >> i & 1) == 0).ToList();
                var isUrborgThere = there.Any(c => c.Name.StartsWith("Urborg", StringComparison.Ordinal));
                var ways = card.Ways.ToList();
                if (card.IsLand && isUrborgThere) ways.Add(new Way { Price = new string[0], Mana = "B", Life = card.Name == "City of Brass" ? 1 : 0 });
                foreach (var one in ways)
                {
                    var (way, price) = (one, one.Price.ToList());
                    var count = way.Mana.EndsWith("#", StringComparison.Ordinal) ? there.Count(c => c.IsLand && (isUrborgThere || c.Card.TypeLine.Contains("Swamp"))) : there.Count(c => c.IsArtifact);
                    if (way.Mana.EndsWith("#", StringComparison.Ordinal) || way.Mana.EndsWith("@", StringComparison.Ordinal)) way.Mana = new string(way.Mana[0], count);
                    var less = Other == "Blossoming Tortoise" && card.IsLand ? 1 : Other == "Training Grounds" && card.IsCreature ? 1
                        : Other == "Tezzeret, Betrayer of Flesh" && card.IsArtifact && !Cards.Where((c, i) => c.IsArtifact && (used >> i & 1) != 0).Any() ? 2 : 0;
                    for (; less > 0; less--) price.Remove("1");
                    if (Other == "Manabarbs" && card.IsLand) way.Life++;
                    // Mana Confluence takes a payment of life, and all others deal damage.
                    if (Other == "Fiery Emancipation" && card.Name != "Mana Confluence") way.Life *= 3;
                    way.Price = price.ToArray();
                    if (way.Mana != "") yield return way;
                    if (Other != "K'rrik, Son of Yawgmoth" || !price.Any(p => p.Contains("B"))) continue;
                    way.Price = price.Where(p => !p.Contains("B")).ToArray();
                    way.Life += 2;
                    yield return way;
                }
            }
        }

        /// <summary>Everything that can be left of a pool after paying for these symbols. "1" is one generic mana.</summary>
        private static List<string> FindRests(string pool, IEnumerable<string> symbols)
        {
            var rests = new List<string> { pool };
            foreach (var symbol in symbols) rests = rests.SelectMany(p => symbol.Split('/').SelectMany(part => PayWith(p, part))).Distinct().ToList();
            return rests;

            IEnumerable<string> PayWith(string from, string part) => part == "2" ? FindRests(from, new[] { "1", "1" })
                : from.Distinct().Where(c => part == "1" || part[0] == c).Select(c => from.Remove(from.IndexOf(c), 1));
        }

        /// <summary>Everything that can be in the pool after using any of the cards in any order, and the least life that it takes.</summary>
        private static Dictionary<(int Used, int Gone, string Pool, int Energy, int Lost), int> FindPools(Board board, int used, string pool, int spareLife)
        {
            var found = new Dictionary<(int Used, int Gone, string Pool, int Energy, int Lost), int> { [(used, 0, pool, 0, 0)] = 0 };
            // Whatever is found has used one more card, so nothing changes any more by the time it is its turn.
            var open = new Queue<(int Used, int Gone, string Pool, int Energy, int Lost)>(found.Keys);
            while (open.Count > 0)
            {
                var from = open.Dequeue();
                for (var i = 0; i < board.Cards.Count; i++)
                {
                    if ((from.Used >> i & 1) != 0) continue;
                    foreach (var way in board.FindWays(i, from.Used, from.Gone).Where(w => found[from] + w.Life <= spareLife && from.Energy + w.Energy <= board.Energy))
                    {
                        foreach (var rest in FindRests(from.Pool, way.Price))
                        {
                            var next = (from.Used | 1 << i, way.Leaves ? from.Gone | 1 << i : from.Gone, string.Concat((rest + way.Mana).OrderBy(c => c)), from.Energy + way.Energy, from.Lost + way.Lost);
                            var life = found[from] + way.Life;
                            if (!found.TryGetValue(next, out var known)) open.Enqueue(next);
                            else if (known <= life) continue;
                            found[next] = life;
                        }
                    }
                }
            }
            return found;
        }

        /// <summary>One way to pay, with what counts for a player in this order. The fewer the better.</summary>
        private struct PlainPayment
        {
            public (int Lost, int Life, int MissedColors, int Creatures, int Mana) Costs;
            public int Used;
            public string Rest;
        }

        private static IEnumerable<PlainPayment> FindPayments(Board board, int used, string pool, int spareLife, IReadOnlyList<string> symbols, bool countsColors)
        {
            foreach (var found in FindPools(board, used, pool, spareLife))
            {
                var tapped = board.Cards.Where((_, i) => (found.Key.Used >> i & 1) != 0).ToList();
                foreach (var rest in FindRests(found.Key.Pool, symbols))
                {
                    var colors = "WUBRG".Count(c => found.Key.Pool.Count(p => p == c) > rest.Count(p => p == c));
                    yield return new PlainPayment { Costs = (found.Key.Lost, found.Value, countsColors ? 5 - colors : 0, tapped.Count(c => c.IsCreature), tapped.Sum(c => c.Worth)), Used = found.Key.Used, Rest = rest };
                }
            }
        }

        private static List<string> CreateSymbols(Random random, int most)
        {
            var hybrids = new[] { "C", "W/U", "W/B", "U/B", "2/W", "2/U" };
            var symbols = Enumerable.Range(0, random.Next(0, most + 1)).Select(_ => random.Next(5) == 0 ? hybrids[random.Next(hybrids.Length)] : "WUB"[random.Next(3)].ToString()).ToList();
            symbols.AddRange(Enumerable.Repeat("1", random.Next(symbols.Count == 0 ? 1 : 0, 4)));
            return symbols;
        }

        private static string WriteCost(IEnumerable<string> symbols) => string.Concat(symbols.OrderBy(s => s == "1" ? 0 : 1).Select(s => "{" + s + "}"));

        private (Board Board, List<CardInstance> Cards) PutRandomCards(Random random, int most)
        {
            SetUp();
            _game.Player(0).Life = random.Next(3) == 0 ? random.Next(1, 4) : 40;
            var kinds = Enumerable.Range(0, random.Next(1, most + 1)).Select(_ => AllManaCards[random.Next(AllManaCards.Count)]).ToList();
            return (new Board(kinds, _game.Player(0).Life), kinds.Select(k => _game.Put(0, k.Card)).ToList());
        }

        private static string Describe(Board board) => $"{string.Join(", ", board.Cards.Select(k => k.Name))}, {board.Life} life{(board.Energy > 0 ? $", {board.Energy} energy" : "")}{(board.Other == null ? "" : ", with " + board.Other)}";

        /// <summary>Which of them have been tapped or sacrificed, as one bit for each.</summary>
        private static int FindUsed(IReadOnlyList<CardInstance> cards) => cards.Select((card, i) => card.IsTapped || card.Zone != ZoneType.Battlefield ? 1 << i : 0).Sum();

        [Test]
        public void TheBestWayToPayIsFoundOnRandomBoards([Range(1, 10)] int part)
        {
            var cast = 0;
            for (var seed = 1000 * part; seed < 1000 * part + 60; seed++)
            {
                var random = new Random(seed);
                var (board, cards) = PutRandomCards(random, 5);
                var (kinds, life) = (board.Cards, board.Life);
                var symbols = CreateSymbols(random, 3);
                var converges = random.Next(3) == 0;
                var spell = _game.Put(0, MockDecks.Card("Test Spell", WriteCost(symbols), "Sorcery", converges ? "Converge — You gain X life, where X is the number of colors of mana spent to cast this spell." : "Draw a card."), ZoneType.Hand);
                var what = $"Seed {seed}: {spell.Face.ManaCost.Text} with {Describe(board)}";

                var payments = FindPayments(board, 0, "", life - 1, symbols, converges).ToList();
                Assert.That(CanCast(spell), Is.EqualTo(payments.Count > 0), what);
                if (payments.Count == 0) continue;
                _game.Submit(new CastSpell(0, spell.InstanceId) { TapsForMana = true });
                var used = FindUsed(cards);
                var tapped = kinds.Where((_, i) => (used >> i & 1) != 0).ToList();
                var lost = kinds.Where((_, i) => cards[i].Zone != ZoneType.Battlefield).Sum(k => k.Ways.Max(w => w.Lost));
                var colors = _game.State.Stack.Last().ManaSpent.Where(type => type != ManaType.C).Distinct().Count();
                Assert.That((lost, life - _game.Player(0).Life, converges ? 5 - colors : 0, tapped.Count(k => k.IsCreature), tapped.Sum(k => k.Worth)), Is.EqualTo(payments.Min(p => p.Costs)), what);
                cast++;
            }
            Assert.That(cast, Is.GreaterThan(10));
        }

        [Test]
        public void EnoughIsLeftForAnotherSpellOnRandomBoardsIfThatIsPossible([Range(1, 10)] int part)
        {
            var both = 0;
            for (var seed = 1000 * part + 500; seed < 1000 * part + 560; seed++)
            {
                var random = new Random(seed);
                var (board, _) = PutRandomCards(random, 5);
                var (symbols, others) = (CreateSymbols(random, 2), CreateSymbols(random, 2));
                var (spell, other) = (_game.Put(0, Spell(WriteCost(symbols)), ZoneType.Hand), _game.Put(0, Spell(WriteCost(others)), ZoneType.Hand));
                var payments = FindPayments(board, 0, "", board.Life - 1, symbols, false).ToList();
                if (payments.Count == 0) continue;

                // For the other spell nothing more is lost than has to be for this one.
                var (lost, lessLife, _, _, _) = payments.Min(p => p.Costs);
                var canStillCast = payments.Where(p => p.Costs.Lost == lost && p.Costs.Life == lessLife).Any(p => FindPayments(board, p.Used, p.Rest, board.Life - 1 - lessLife, others, false).Any());
                _game.Submit(new CastSpell(0, spell.InstanceId) { TapsForMana = true });
                _game.ResolveStack();
                Assert.That(CanCast(other), Is.EqualTo(canStillCast), $"Seed {seed}: {spell.Face.ManaCost.Text} and then {other.Face.ManaCost.Text} with {Describe(board)}");
                if (canStillCast) both++;
            }
            Assert.That(both, Is.GreaterThan(5));
        }

        [Test]
        public void WhatOtherCardsChangeIsKnownOnRandomBoards([Range(1, 10)] int part)
        {
            var (more, others) = (ReadCards(MoreManaCards), new[] { "Blossoming Tortoise", "Training Grounds", "Tezzeret, Betrayer of Flesh", "Manabarbs", "Fiery Emancipation", "K'rrik, Son of Yawgmoth" });
            var cast = 0;
            for (var seed = 1000 * part + 700; seed < 1000 * part + 760; seed++)
            {
                SetUp();
                var random = new Random(seed);
                var player = _game.Player(0);
                var kinds = Enumerable.Range(0, random.Next(2, 6)).Select(_ => random.Next(2) == 0 ? more[random.Next(more.Count)] : AllManaCards[random.Next(AllManaCards.Count)]).ToList();
                // Of two legendary ones only one could stay.
                if (kinds.Count(k => k.Card.TypeLine.StartsWith("Legendary", StringComparison.Ordinal)) > 1) kinds.RemoveAll(k => k.Card.TypeLine.StartsWith("Legendary", StringComparison.Ordinal));
                var cards = kinds.Select(k => _game.Put(0, k.Card)).ToList();
                foreach (var card in cards)
                {
                    // Vivid Creek has more than one, and the others the last one.
                    if (card.Name == "Vivid Creek") card.AddCounters("charge", 2);
                    if (card.Name == "Uthros, Titanic Godcore") card.AddCounters("charge", 12);
                    if (card.Name == "Gemstone Mine") card.AddCounters("mining", 1);
                    if (card.Name == "Peat Bog") card.AddCounters("depletion", 1);
                }
                player.Life = random.Next(2) == 0 ? random.Next(1, 8) : 40;
                player.ChangeCounters(CounterType.Energy, random.Next(0, 3));
                var board = new Board(kinds, player.Life, player.GetCounters(CounterType.Energy), random.Next(2) == 0 ? others[random.Next(others.Length)] : null);
                if (board.Other != null) _game.Put(0, RealCards.Real(board.Other));

                // K'rrik would change the spell as well.
                var symbols = CreateSymbols(random, 4).Where(s => board.Other != "K'rrik, Son of Yawgmoth" || !s.Contains("B")).ToList();
                if (symbols.Count == 0) symbols.Add("1");
                var spell = _game.Put(0, Spell(WriteCost(symbols)), ZoneType.Hand);
                var what = $"Seed {seed}: {spell.Face.ManaCost.Text} with {Describe(board)}";
                var payments = FindPayments(board, 0, "", board.Life - 1, symbols, false).ToList();
                Assert.That(CanCast(spell), Is.EqualTo(payments.Count > 0), what);
                if (payments.Count == 0) continue;

                _game.Submit(new CastSpell(0, spell.InstanceId) { TapsForMana = true });
                Assert.That(spell.Zone, Is.EqualTo(ZoneType.Stack), what);
                // The damage from City of Brass and Manabarbs only comes now, and whoever is dealt it chooses what is first.
                while (_game.State.PendingChoice != null || _game.State.Stack.Count > 0)
                {
                    if (_game.State.PendingChoice == null) _game.ResolveStack();
                    else _game.Choose(0);
                }
                var lost = kinds.Where((_, i) => cards[i].Zone != ZoneType.Battlefield).Sum(k => k.IsLand ? 6 : 2) + cards.Count(c => c.Name == "Vivid Creek" && c.GetCounters("charge") < 2) + board.Energy - player.GetCounters(CounterType.Energy);
                var (least, life, _, _, _) = payments.Min(p => p.Costs);
                Assert.That((lost, board.Life - player.Life), Is.EqualTo((least, life)), what);
                cast++;
            }
            Assert.That(cast, Is.GreaterThan(10));
        }
    }
}

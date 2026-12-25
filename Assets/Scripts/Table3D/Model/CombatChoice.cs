using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>What there is to know about a player or a card in a fight, while you choose attacks or blocks.</summary>
    public sealed class CombatFact
    {
        public CombatFact(GameTarget target, string name)
        {
            Target = target;
            Name = name;
        }

        public GameTarget Target { get; }

        /// <summary>You are called "you".</summary>
        public string Name { get; }

        /// <summary>More about it for a list to choose from, such as "2/2" or "40 life".</summary>
        public string Note { get; set; } = "";

        /// <summary>For a creature: how much combat damage it deals.</summary>
        public int Damage { get; set; }

        /// <summary>For a creature that attacks you, or a planeswalker or battle that you defend.</summary>
        public bool IsYoursToBlock { get; set; }

        /// <summary>For a creature that attacks you yourself.</summary>
        public bool IsAttackingYou { get; set; }
    }

    /// <summary>
    /// The attacks or blocks you are choosing, with everything that is said about them. It only has plain data, so it is the
    /// same for a game on this computer and for one that runs somewhere else.
    /// </summary>
    public sealed class CombatChoice
    {
        private readonly Dictionary<GameTarget, CombatFact> _facts;
        private readonly Func<int, string> _explainWhyNot;

        /// <param name="picks">What can be chosen.</param>
        /// <param name="facts">About all creatures and targets in <paramref name="picks"/>, and all creatures that attack you.</param>
        /// <param name="explainWhyNot">Says why one of your permanents cannot attack or block.</param>
        public CombatChoice(CombatPicks picks, IEnumerable<CombatFact> facts, Func<int, string> explainWhyNot)
        {
            Picks = picks;
            _facts = facts.ToDictionary(f => f.Target);
            _explainWhyNot = explainWhyNot;
        }

        public CombatPicks Picks { get; }
        public IReadOnlyCollection<CombatFact> Facts => _facts.Values;

        private string NameOf(GameTarget target) => _facts[target].Name;

        /// <summary>What you can click now, and what it leads to.</summary>
        public string Prompt
        {
            get
            {
                var waiting = Picks.Undecided.Select(id => NameOf(GameTarget.Card(id))).ToList();
                var verb = Picks.IsAttack ? "attack" : "block";
                if (waiting.Count == 1 && Picks.Targets.Contains(Picks.Undecided[0])) return $"Now click whom else {waiting[0]} should block.";
                if (waiting.Count > 0) return $"Now click whom {(waiting.Count == 1 ? waiting[0] : $"these {waiting.Count} creatures")} should {verb}.";

                var single = Picks.Options.Count == 1 ? NameOf(Picks.Options[0]) : null;
                var how = Picks.Options.Count == 0 ? (Picks.IsAttack ? "None of your creatures can attack." : "None of your creatures can block.")
                    : Picks.Aim is GameTarget aim ? $"Creatures you click now {verb} {NameOf(aim)}."
                    : single != null ? $"Click each creature that should {verb} {single}."
                    : Picks.IsAttack ? "Click one of your creatures, then the player it should attack."
                    : "Click one of your creatures, then the attacker it should block.";
                if (Picks.IsAttack) return how;

                var attackers = _facts.Values.Where(f => f.IsYoursToBlock).ToList();
                var damage = attackers.Where(a => a.IsAttackingYou && Picks.Pairs.All(p => p.Target != a.Target)).Sum(a => a.Damage);
                var threat = $"{Count(attackers.Count, "creature")} attack{(attackers.Count == 1 ? "s" : "")} you.";
                return $"{threat} {(damage == 0 ? "" : $"Without {(Picks.Targets.Count == 0 ? "" : "more ")}blocks you take {damage} damage. ")}{DescribeUnblockable(attackers)}{how}{DescribeRoom()}";
            }
        }

        /// <summary>Nobody would try to let a creature block twice.</summary>
        private string DescribeRoom()
        {
            var creature = Picks.Targets.Select(p => p.Key).Where(Picks.CanTakeMore).Take(1).ToList();
            return creature.Count == 0 ? "" : $" {NameOf(GameTarget.Card(creature[0]))} can block another attacker too: click it again.";
        }

        /// <summary>Otherwise it looks as if the game had forgotten an attacker.</summary>
        private string DescribeUnblockable(IEnumerable<CombatFact> attackers)
        {
            if (Picks.Options.Count == 0) return "";
            var others = attackers.Where(a => !Picks.Options.Contains(a.Target)).ToList();
            return others.Count == 0 ? "" : $"You have nothing that can block {(others.Count == 1 ? others[0].Name : $"{others.Count} of them")}. ";
        }

        /// <summary>The text of the button that confirms it, or null as long as a creature does not know whom to attack or block.</summary>
        public string ConfirmText
        {
            get
            {
                if (Picks.Undecided.Count > 0) return null;
                var verb = Picks.IsAttack ? "Attack" : "Block";
                return Picks.Targets.Count == 0 ? $"Don't {verb}" : $"{verb} with {Picks.Targets.Count}";
            }
        }

        public TableButton SecondButton
        {
            get
            {
                if (Picks.IsAttack && Picks.HasIdleCreatures) return new TableButton("Attack with Everything", () => Change(Picks.PickAll));
                return Picks.IsChanged ? new TableButton("Start Over", () => Change(Picks.StartOver)) : null;
            }
        }

        private static Core.Engine.ActionResult Change(Action change)
        {
            change();
            return default;
        }

        public IReadOnlyList<CombatOption> GetOptions() => Picks.Options.Count < 2
            ? Array.Empty<CombatOption>()
            : Picks.Options.Select(o => new CombatOption(o, DescribeOption(o), Picks.Aim == o)).ToList();

        private string DescribeOption(GameTarget option)
        {
            var creatures = Picks.Pairs.Where(p => p.Target == option).Select(p => _facts[GameTarget.Card(p.CreatureId)]).ToList();
            var name = $"{NameOf(option)} ({_facts[option].Note})";
            if (creatures.Count == 0) return name;
            return Picks.IsAttack ? $"{name}: {Count(creatures.Count, "attacker")}, {creatures.Sum(c => c.Damage)} damage" : $"{name}: {Count(creatures.Count, "blocker")}";
        }

        public string DescribePick(int creatureId)
        {
            var verb = Picks.IsAttack ? "attacks" : "blocks";
            var names = Picks.Targets[creatureId].Select(NameOf).ToList();
            if (Picks.Undecided.Contains(creatureId)) names.Add("whom?");
            return names.Count == 0 ? null : $"{verb} {string.Join(" and ", names)}";
        }

        public string ExplainWhyNot(int cardId) => Picks.CanPick(cardId) ? null : _explainWhyNot(cardId);

        private static string Count(int number, string thing) => number == 1 ? $"1 {thing}" : $"{number} {thing}s";
    }
}

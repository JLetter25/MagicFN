using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Damage: what changes it before it is dealt (614.9, 615 and 616), what somebody has to decide about that, and what it does.
    public sealed partial class GameEngine
    {
        /// <summary>One thing that changes damage before it is dealt.</summary>
        private sealed class DamageChange
        {
            /// <summary>The ability or effect that does it. Nothing for protection and for shield counters.</summary>
            public ActiveStatic By { get; set; }

            /// <summary>What to call it.</summary>
            public string Name { get; set; }

            /// <summary>The same each time that it is found, because it changes the same damage only once (614.5).</summary>
            public object Key { get; set; }

            /// <summary>The same for those between which there is nothing to choose.</summary>
            public object Kind { get; set; }

            /// <summary>What it leaves of the damage, which can also be more than before.</summary>
            public Func<int, int> Change { get; set; }

            /// <summary>Who is dealt what it takes away. Null for damage that is not dealt at all.</summary>
            public GameTarget? To { get; set; }

            /// <summary>The damage is prevented, or something happens instead of it.</summary>
            public bool IsPrevention { get; set; }

            /// <summary>What else happens then, in the words of the card. Null for nothing.</summary>
            public string Then { get; set; }

            /// <summary>That happens to whoever would be dealt the damage: "put that many +1/+1 counters on it".</summary>
            public bool IsAboutTarget => Then != null && Regex.IsMatch(Then, @"\b(its?|that (creature|permanent|player))\b", RegexOptions.IgnoreCase);

            /// <summary>Greater than zero when that is good for whoever is dealt the damage, less than zero when it is bad, and zero when that depends.</summary>
            public int Worth { get; set; }

            /// <summary>Something that could help another time is used up by it.</summary>
            public bool IsUsedUp { get; set; }

            /// <summary>For "the next 3 damage": how much of it can be used for this damage. Null for all others.</summary>
            public int? Left { get; set; }

            /// <summary>It is about the damage of one source. Everything else is about all that would be dealt to the same player or permanent at the moment.</summary>
            public bool IsForEachSource { get; set; }

            /// <summary>The lowest one is usually best as the first one.</summary>
            public int Rank { get; set; }
        }

        /// <summary>What one change made of the damage.</summary>
        private sealed class DamageStep
        {
            public DamageStep(DamageChange change, GameTarget target, int before, int after) => (Change, Target, Before, After) = (change, target, before, after);

            public DamageChange Change { get; }
            public GameTarget Target { get; }
            public int Before { get; }
            public int After { get; }

            /// <summary>All of it goes to somebody else.</summary>
            public bool IsHandedOn => Change.To != null && After == 0;

            /// <summary>Nothing is left of all the damage that would be dealt to the same player or permanent, from any source.</summary>
            public bool EndsAll => After == 0 && !Change.IsForEachSource;

            /// <summary>How sad it is that something is used up by this: a shield counter would still be there in later turns, and the rest of a shield can still be used.</summary>
            public int Loss => !Change.IsUsedUp ? 0 : Change.By.Ability == null ? 3 : Change.Left > Before - After ? 1 : 2;

            /// <summary>What the rest of the ability is about: "that much" is what was taken away, or all of it when it could not be prevented.</summary>
            public int Much => After < Before ? Before - After : Before;
        }

        /// <summary>What becomes of the damage of one source when its changes happen in a certain order.</summary>
        private sealed class DamageOutcome
        {
            public DamageOutcome(GameTarget target, int amount, IReadOnlyList<DamageStep> steps) => (Target, Amount, Steps) = (target, amount, steps);

            public GameTarget Target { get; }
            public int Amount { get; }
            public IReadOnlyList<DamageStep> Steps { get; }

            /// <summary>Those with something that matters beside the damage: what else an ability does, and damage that goes to somebody else.</summary>
            public IEnumerable<DamageStep> Extras => Steps.Where(s => s.Change.Then != null || (s.Change.To != null && !s.IsHandedOn));
        }

        private int FindWhoDecides(GameTarget target) => target.PlayerId ?? State.GetCard(target.CardId.Value).ControllerId;

        // ---------------------------------------------------------------- What would change it

        /// <summary>Everything that would change this damage now, the usual best order first.</summary>
        /// <param name="damage">Everything that is dealt at the moment.</param>
        /// <param name="part">The damage of one source, which would be dealt to the target now.</param>
        /// <param name="target">Who would be dealt it now, after what has changed so far.</param>
        private List<DamageChange> FindChanges(IReadOnlyList<ActiveStatic> rules, HeldDamage damage, DamagePart part, GameTarget target)
        {
            var (source, changes) = (part.Source, new List<DamageChange>());
            var card = target.CardId is int id ? State.GetCard(id) : null;
            var fitting = FindDamageRules(rules, part, target, damage.IsCombat);
            var isProtected = card?.IsProtectedFrom(source) ?? State.GetPlayer(target.PlayerId.Value).IsProtectedFrom(source);
            var isShielded = card?.GetCounters(CounterType.Shield) > 0;
            if (fitting.Count == 0 && !isProtected && !isShielded) return changes;

            var isSure = CannotBePrevented(source, damage.IsCombat);
            // The same ability can be there more than once, such as when an effect has given it to a creature two times. Each of them counts.
            changes.AddRange(fitting.GroupBy(r => (r.Ability, r.Source)).SelectMany(same => same.Select((by, number) => Read(by, number, part, target, isSure))).Where(c => c != null));
            if (isProtected && !isSure) changes.Add(new DamageChange { Name = "Protection", Key = "Protection", Kind = AllPrevented, Change = _ => 0, IsPrevention = true, IsForEachSource = true, Rank = 1 });
            // One counter is enough for everything that is dealt at the same time. It is lost even if the damage cannot be prevented.
            if (isShielded) changes.Add(new DamageChange { Name = "A shield counter", Key = CounterType.Shield, Kind = CounterType.Shield, Change = n => isSure ? n : 0, IsPrevention = true, IsUsedUp = !damage.Shielded.Contains(card), Rank = 3 });
            return changes.OrderBy(c => c.Rank).ToList();
        }

        /// <summary>The kind of everything that prevents all of the damage and does nothing else.</summary>
        private const string AllPrevented = "all of it";

        /// <param name="rules">All that say something about damage at the moment.</param>
        private List<ActiveStatic> FindDamageRules(IReadOnlyList<ActiveStatic> rules, DamagePart part, GameTarget target, bool isCombatDamage)
        {
            var harmedCard = target.CardId is int id ? State.GetCard(id) : null;
            var harmed = State.GetPlayer(target.PlayerId ?? harmedCard.ControllerId);
            return rules.Where(r =>
            {
                var rule = r.Ability.Rule;
                if ((rule.OnlyCombat && !isCombatDamage) || (rule.OnlyNoncombat && isCombatDamage)) return false;
                if ((rule.OnlyToPlayers && harmedCard != null) || (rule.OnlyToPermanents && harmedCard == null)) return false;
                if (!r.IsAbout(State.GetPlayer(part.ControllerId)) || !RuleChange.IsAbout(rule.Harmed, r.ControllerId, harmed.PlayerId)) return false;
                if (rule.Shield?.IsUsed == true || rule.Shield?.Left <= 0) return false;
                if (rule.HarmedOnly != null && !rule.HarmedOnly.Any(h => h.Target.Equals(target) && (harmedCard == null || h.ZoneChanges == harmedCard.ZoneChangeCount))) return false;
                if (rule.HarmedSideOf != null && rule.HarmedSideOf != harmed.PlayerId) return false;
                if (rule.HarmsEnchantedPlayer && (target.PlayerId == null || r.Source.AttachedToPlayerId != target.PlayerId)) return false;
                if (rule.HarmsChosenPlayer && r.Source.ChosenPlayerId != harmed.PlayerId) return false;
                if (rule.HarmedCards != null && (harmedCard == null ? !rule.IncludesPlayer : !r.Fits(rule.HarmedCards, harmedCard))) return false;
                if (rule.DealtBy != null && !rule.DealtBy.Any(d => d.Deals(part))) return false;
                return rule.Cards == null || part.Fits(rule.Cards, new EffectContext(State, r.Source, r.ControllerId));
            }).ToList();
        }

        /// <summary>"If X is 5 or more, this spell can't be countered and the damage can't be prevented."</summary>
        private bool IsSure(StackItem item) => item.Kind == StackItemKind.Spell && State.GetCard(item.SourceCardId).Face.Behavior.IsSureIf is Condition isSure && isSure.IsMet(new EffectContext(this, item, item.Targets));

        /// <summary>615.12</summary>
        private bool CannotBePrevented(CardInstance source, bool isCombatDamage) => (State.Resolving != null && State.Resolving.SourceCardId == source.InstanceId && (State.Resolving.DamageIsSure || IsSure(State.Resolving))) || State.FindRules(RuleType.DamageCannotBePrevented).Any(r =>
            (!r.Ability.Rule.OnlyCombat || isCombatDamage) && r.IsAbout(State.GetPlayer(source.ControllerId)) && r.Fits(r.Ability.Rule.Cards, source));

        private int ApplyTo(int damage, ActiveStatic active, int? left)
        {
            var rule = active.Ability.Rule;
            if (rule.RaisesTo != null) return Math.Max(damage, rule.RaisesTo.Evaluate(new EffectContext(State, active.Source, active.ControllerId)));
            if (!rule.Prevents) return Numbers.Limit((long)damage * rule.Times + rule.Number + (rule.Amount?.Evaluate(new EffectContext(State, active.Source, active.ControllerId)) ?? 0));
            if (rule.PreventsHalf is Rounding rounding) return rounding == Rounding.Up ? damage / 2 : damage - damage / 2;
            var most = rule.PreventsOnly ?? left ?? int.MaxValue;
            return Math.Min(damage, Math.Max(rule.LeavesDamage, damage - Math.Min(damage, most)));
        }

        /// <summary>What an ability would do with this damage. Null for nothing.</summary>
        /// <param name="number">Tells apart those that are the same ability of the same permanent.</param>
        /// <param name="isSure">The damage can't be prevented.</param>
        private DamageChange Read(ActiveStatic by, int number, DamagePart part, GameTarget target, bool isSure)
        {
            var rule = by.Ability.Rule;
            // Whoever has divided "the next 3 damage" among several sources can only use that much of it here.
            var left = rule.Shield != null && part.Shares.TryGetValue(rule.Shield, out var share) ? share : rule.Shield?.Left;
            if (left <= 0) return null;
            var change = new DamageChange
            {
                By = by, Name = by.Source?.Name, Key = (by.Ability, by.Source, number), Kind = (by.Ability, by.Source), Change = n => ApplyTo(n, by, left), IsUsedUp = rule.Shield != null, Left = left, IsForEachSource = rule.IsForEachSource
            };
            if (rule.Taker != null)
            {
                change.To = FindTaker(by, part, target);
                change.Change = n => n - Math.Min(n, left ?? n);
                return change.To == null ? null : change;
            }
            if (!rule.Prevents)
            {
                change.IsForEachSource = true;
                change.Rank = rule.RaisesTo != null ? 6 : rule.Times > 1 ? 4 : 5;
                if (rule.RaisesTo == null && rule.Amount == null) change.Kind = (rule.Times, rule.Number);
                return change;
            }
            if (by.Source == null) return null;
            change.IsPrevention = true;
            change.Then = rule.WhenPrevented == null ? null : FindWhatElse(by.Ability.Text);
            change.Worth = rule.Worth;
            change.Rank = rule.Shield != null ? 3 : rule.PreventsHalf != null || rule.PreventsOnly != null || rule.LeavesDamage > 0 ? 2 : 1;
            if (!isSure || rule.IsReplacement)
            {
                if (rule.WhenPrevented == null && rule.Shield == null) change.Kind = change.Rank == 1 ? (object)AllPrevented : (rule.PreventsOnly, rule.PreventsHalf, rule.LeavesDamage);
                return change;
            }
            // The damage stays, and what else the effect does still happens. Shields are kept (615.12).
            if (rule.WhenPrevented == null || !rule.ActsOnAllDamage) return null;
            change.Change = n => n;
            change.IsUsedUp = false;
            return change;
        }

        /// <summary>The end of "prevent that damage and put that many +1/+1 counters on it".</summary>
        private static string FindWhatElse(string text)
        {
            var match = Regex.Match(text, @"\bprevent [^.]*?damage[^.]*?(?:\.| and|,) (?<then>.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            return match.Success ? match.Groups["then"].Value.TrimEnd('.') : text.TrimEnd('.');
        }

        /// <summary>
        /// Who is dealt the damage instead. Null when the effect does nothing, because that permanent is no longer there or cannot be dealt damage, or
        /// the player has left the game (614.9).
        /// </summary>
        private GameTarget? FindTaker(ActiveStatic by, DamagePart part, GameTarget target)
        {
            var taker = by.Ability.Rule.Taker.Find(new EffectContext(State, by.Source, by.ControllerId), part, target);
            if (taker.IsNone || taker.Equals(target)) return null;
            if (taker.PlayerId is int playerId) return State.GetPlayer(playerId).HasLost ? (GameTarget?)null : taker;
            return State.TryGetCard(taker.CardId.Value, out var card) && CanBeDealtDamage(card) ? taker : (GameTarget?)null;
        }

        private static bool CanBeDealtDamage(CardInstance card) => card.Zone == ZoneType.Battlefield && (card.IsCreature || card.IsPlaneswalker || card.IsBattle);

        // ---------------------------------------------------------------- Which order is best

        /// <summary>
        /// What can become of the damage of one source, in every order of the changes, as long as the same player decides (616.1). There is
        /// always at least one.
        /// </summary>
        private List<DamageOutcome> FindOutcomes(IReadOnlyList<ActiveStatic> rules, HeldDamage damage, DamagePart part)
        {
            var deciderId = FindWhoDecides(part.Target);
            var outcomes = new List<DamageOutcome>();
            var numbers = new Dictionary<object, int>();
            var seen = new HashSet<(GameTarget, int, string)>();
            Go(part.Target, part.Amount, new List<DamageStep>());
            return outcomes;

            void Go(GameTarget target, int amount, List<DamageStep> steps)
            {
                // Another order led here already, and nothing that matters was different.
                var done = steps.Select(s => numbers[s.Change.Key] + (s.Change.Then != null || s.Change.To != null ? ":" + s.Much : "")).OrderBy(s => s, StringComparer.Ordinal);
                if (seen.Count > 2_000 || !seen.Add((target, amount, string.Join(",", done)))) return;
                var open = amount == 0 || FindWhoDecides(target) != deciderId ? new List<DamageChange>()
                    : FindChanges(rules, damage, part, target).Where(c => !part.Changed.Contains(c.Key) && !steps.Any(s => s.Change.Key.Equals(c.Key))).ToList();
                if (open.Count == 0)
                {
                    outcomes.Add(new DamageOutcome(target, amount, steps.ToList()));
                    return;
                }
                foreach (var change in open.GroupBy(c => c.Kind).Select(same => same.First()))
                {
                    if (!numbers.ContainsKey(change.Key)) numbers[change.Key] = numbers.Count;
                    var left = change.Change(amount);
                    steps.Add(new DamageStep(change, target, amount, left));
                    if (change.To is GameTarget to && steps.Last().IsHandedOn) Go(to, amount, steps);
                    else Go(target, left, steps);
                    steps.RemoveAt(steps.Count - 1);
                }
            }
        }

        /// <summary>
        /// The outcomes between which somebody could hesitate. Less damage is better, and so is what an ability does for its controller. Only one
        /// when it is clear which one is best.
        /// </summary>
        private List<DamageOutcome> FindChoices(IReadOnlyList<ActiveStatic> rules, HeldDamage damage, DamagePart part)
        {
            var best = new List<DamageOutcome>();
            var deciderId = FindWhoDecides(part.Target);
            var all = FindOutcomes(rules, damage, part);
            foreach (var outcome in all.Where(o => IsStillPossible(damage, all, o)).DefaultIfEmpty(all[0]))
            {
                if (best.Any(b => IsAsGood(b, outcome, deciderId))) continue;
                best.RemoveAll(b => IsAsGood(outcome, b, deciderId));
                best.Add(outcome);
            }
            return best;
        }

        /// <summary>
        /// Of two effects that prevent or redirect all damage that would be dealt to somebody, only one can be chosen for all that is dealt at the
        /// moment, and not a different one for each source.
        /// </summary>
        private static bool IsStillPossible(HeldDamage damage, IReadOnlyList<DamageOutcome> all, DamageOutcome outcome) => outcome.Steps.Where(s => s.EndsAll).All(s =>
        {
            var chosen = damage.Ends.Where(e => e.Target.Equals(s.Target)).Select(e => e.By).ToList();
            return chosen.Count == 0 || chosen.Contains(s.Change.Key) || !all.Any(o => o.Steps.Any(x => x.Target.Equals(s.Target) && chosen.Contains(x.Change.Key)));
        });

        private bool IsAsGood(DamageOutcome one, DamageOutcome other, int deciderId)
        {
            if (other.Amount > 0 && !(other.Target.Equals(one.Target) && other.Amount == one.Amount))
            {
                // Somebody else may be welcome to the damage, or something good may happen to whoever is dealt it.
                if (FindWhoDecides(other.Target) != deciderId || WantsDamage(other.Target)) return false;
                if (one.Amount > 0 && !(other.Target.Equals(one.Target) && one.Amount < other.Amount)) return false;
            }
            else if (one.Amount > 0 && other.Amount == 0) return false;
            foreach (var kind in one.Extras.Concat(other.Extras).GroupBy(s => s.Change.Kind))
            {
                var (mine, theirs) = (Find(one), Find(other));
                var worth = kind.First().Change.To != null ? 0 : kind.First().Change.Worth;
                if (worth > 0 ? mine < theirs : worth < 0 ? mine > theirs : mine != theirs) return false;
                if (kind.Any(s => s.Change.IsAboutTarget) && kind.Select(s => s.Target).Distinct().Count() > 1) return false;

                // Nothing is less than even an amount of zero.
                int Find(DamageOutcome outcome) => outcome.Extras.Where(s => s.Change.Kind.Equals(kind.Key)).Select(s => s.Much).DefaultIfEmpty(-1).First();
            }
            return one.Steps.Sum(s => s.Loss) <= other.Steps.Sum(s => s.Loss);
        }

        /// <summary>Whether an ability of the player who decides triggers when this player or permanent is dealt damage.</summary>
        private bool WantsDamage(GameTarget target)
        {
            if (target.CardId is int id) return State.GetCard(id).Effective.Triggers.Any(t => t.When.Type == TriggerType.IsDealtDamage && t.When.Subject == TriggerSubject.Source);
            return State.GetPlayer(target.PlayerId.Value).Battlefield.Any(c => c.Effective.Triggers.Any(t => t.When.Type == TriggerType.PlayerIsDealtDamage && t.When.Player == Side.You));
        }

        /// <summary>How much life a player would lose in the end. This only looks, and nothing happens.</summary>
        /// <param name="player">Who loses it.</param>
        /// <param name="source">What would deal them damage, or null for life that they pay.</param>
        /// <param name="amount">The damage, or the life that is paid.</param>
        private int CountLostLife(PlayerState player, CardInstance source, int amount)
        {
            if (amount <= 0 || State.FindRules(RuleType.LifeCannotChange, player).Any() || State.FindRules(RuleType.CannotLoseLife, player).Any()) return 0;
            if (source != null)
            {
                if (State.FindRules(RuleType.DamageCostsNoLife, player).Any()) return 0;
                // "The next 3 damage" may have been used up by something else until then.
                var rules = State.FindRules(RuleType.Damage).Where(r => r.Ability.Rule.Shield == null).ToList();
                var part = new DamagePart(source, GameTarget.Player(player.PlayerId), amount);
                amount = FindOutcomes(rules, new HeldDamage(new[] { part }, false), part).Min(o => o.Target.Equals(part.Target) ? o.Amount : 0);
            }
            return ReplaceAmount(ReplacementType.LoseLife, player.PlayerId, amount, wantsFew: true);
        }

        // ---------------------------------------------------------------- What has to be decided

        /// <summary>
        /// Works out what becomes of the damage as far as that is possible without asking anybody. Nobody has been dealt anything after that.
        /// Players decide in turn order (101.4), and after damage has gone to somebody else, that player goes on with it.
        /// </summary>
        private HeldQuestion FindQuestion(HeldDamage damage)
        {
            var rules = State.FindRules(RuleType.Damage).ToList();
            while (true)
            {
                foreach (var part in damage.Parts.Where(p => !p.IsDecided && !IsStillThere(p.Target))) (part.Amount, part.IsDecided) = (0, true);
                var open = damage.Parts.Where(p => !p.IsDecided).ToList();
                if (open.Count == 0) return null;
                var player = State.TurnOrderFrom(State.ActivePlayerId).First(p => open.Any(o => FindWhoDecides(o.Target) == p.PlayerId));
                if (damage.Divided != null)
                {
                    if (AskHowMuch(player, damage.Divided) is HeldQuestion share) return share;
                    damage.Divided = null;
                }
                var own = open.Where(p => FindWhoDecides(p.Target) == player.PlayerId).Select(p => new OpenDamage(p, FindChoices(rules, damage, p))).ToList();
                if (own.Find(o => o.Part == damage.Next) is OpenDamage next)
                {
                    if (next.Choices.Count > 1) return AskWhatHappens(damage, player, new[] { next });
                    Decide(damage, next.Part, next.Choices[0]);
                    continue;
                }
                // What is clear, and does not use up what somebody could want for something else.
                var shield = FindSharedShield(own);
                var clear = own.Where(o => o.Choices.Count == 1 && !o.Uses(shield)).ToList();
                if (clear.Count > 0) foreach (var part in clear) Decide(damage, part.Part, part.Choices[0]);
                else if (shield == null) return AskWhatHappens(damage, player, own);
                else if (AskWhichDamage(damage, player, shield, own.Where(o => o.Uses(shield)).Select(o => o.Part).ToList()) is HeldQuestion question) return question;
            }
        }

        /// <summary>Damage about which something is still open, and what can become of it.</summary>
        private sealed class OpenDamage
        {
            public OpenDamage(DamagePart part, List<DamageOutcome> choices) => (Part, Choices) = (part, choices);

            public DamagePart Part { get; }
            public List<DamageOutcome> Choices { get; }

            /// <summary>Those that count only for a certain amount of damage, if nobody has divided it yet.</summary>
            public IEnumerable<DamageChange> Shields => Choices.SelectMany(c => c.Steps).Select(s => s.Change).Where(c => c.Left != null && !Part.Shares.ContainsKey(c.By.Ability.Rule.Shield));
            public bool Uses(DamageChange shield) => shield != null && Shields.Any(s => s.Key.Equals(shield.Key));
        }

        private bool IsStillThere(GameTarget target) => target.PlayerId is int id ? !State.GetPlayer(id).HasLost : State.TryGetCard(target.CardId.Value, out var card) && CanBeDealtDamage(card);

        /// <summary>A shield against "the next 3 damage" that could be used for the damage of more than one source. Null for none.</summary>
        private static DamageChange FindSharedShield(IReadOnlyList<OpenDamage> own) => own.SelectMany(o => o.Shields.GroupBy(s => s.Key).Select(g => g.First())).GroupBy(s => s.Key).FirstOrDefault(g => g.Count() > 1)?.First();

        /// <summary>
        /// Which damage a shield is used for, when several sources deal more than it can take at the same time (615.7). The one that is chosen comes
        /// next, and is not asked about when it makes no difference.
        /// </summary>
        private HeldQuestion AskWhichDamage(HeldDamage damage, PlayerState player, DamageChange change, IReadOnlyList<DamagePart> parts)
        {
            var shield = change.By.Ability.Rule.Shield;
            if (parts.Sum(p => p.Amount) <= shield.Left || parts.GroupBy(p => (p.Source.Name, p.Target, p.Amount, p.Source.IsCommander, string.Join(",", p.Keywords))).Count() == 1)
            {
                damage.Next = parts[0];
                return null;
            }
            var hasSeveral = parts.Select(p => p.Target).Distinct().Count() > 1;
            var options = parts.Select((p, i) => new ChoiceOption($"{Math.Min(p.Amount, shield.Left.Value)} from {p.Source.Name}{(hasSeveral ? $" to {NameFor(p.Target, player)}" : "")}", value: i)).ToList();
            if (shield.Left > 1 && parts.Any(p => p.Amount > 1)) options.Add(new ChoiceOption("Divide it", value: parts.Count));
            var what = change.To is GameTarget to ? $"of this damage is dealt to {NameFor(to, player)} instead" : "of this damage is prevented";
            return new HeldQuestion(ChoiceType.ShieldedDamage, player, $"{change.Name}: {shield.Left} {what}. Which damage?", options, answer =>
            {
                if (answer.Value < parts.Count) damage.Next = parts[answer.Value];
                else damage.Divided = new DividedShield(shield, parts, change.By.Source, what);
            }, change.By.Source.InstanceId);
        }

        /// <summary>A shield that a player divides among the damage of several sources, one after the other.</summary>
        private HeldQuestion AskHowMuch(PlayerState player, DividedShield divided)
        {
            var shield = divided.Shield;
            while (divided.Parts.FirstOrDefault(p => !p.Shares.ContainsKey(shield)) is DamagePart part)
            {
                var others = divided.Parts.Where(p => p != part).ToList();
                var left = shield.Left.Value - others.Where(p => p.Shares.ContainsKey(shield)).Sum(p => p.Shares[shield]);
                var most = Math.Min(part.Amount, left);
                var least = Math.Max(0, left - others.Where(p => !p.Shares.ContainsKey(shield)).Sum(p => p.Amount));
                if (least < most)
                {
                    return new HeldQuestion(ChoiceType.ShieldedDamage, player, $"{divided.By.Name}: {left} {divided.What}. How much of the {part.Amount} from {part.Source.Name} to {NameFor(part.Target, player)}?",
                        Enumerable.Range(least, most - least + 1).Reverse().Select(n => new ChoiceOption(n.ToString(), value: n)), answer => part.Shares[shield] = answer.Value, divided.By.InstanceId);
                }
                part.Shares[shield] = most;
            }
            return null;
        }

        private string NameFor(GameTarget target, PlayerState player) => target.PlayerId == player.PlayerId ? "you" : State.NameOf(target);

        private HeldQuestion AskWhatHappens(HeldDamage damage, PlayerState player, IReadOnlyList<OpenDamage> open)
        {
            var (part, choices) = (open[0].Part, open[0].Choices);
            object[] Kinds(DamageOutcome outcome) => outcome.Steps.Select(s => s.Change.Kind).ToArray();
            var alike = open.Where(o => o.Choices.Count == choices.Count && o.Choices.Zip(choices, (a, b) => Kinds(a).SequenceEqual(Kinds(b))).All(isSame => isSame)).ToList();
            // It can only be different for each source when an effect counts for each of them.
            var isOneByOne = choices.Any(c => c.Steps.Any(s => s.Change.IsForEachSource && choices.Any(o => !Kinds(o).Contains(s.Change.Kind))));
            var together = isOneByOne ? new List<OpenDamage> { open[0] } : alike.Where(o => o.Part.Target.Equals(part.Target)).ToList();
            // When only the permanent matters that is dealt the damage, or would be, it can be chosen on the table.
            var takers = choices.Where(c => (c.Amount > 0 || c.Extras.Any(s => s.Change.IsAboutTarget)) && c.Target.CardId != null).Select(c => c.Target).Distinct().ToList();
            var isAboutTakers = alike.Count == together.Count && takers.Count == choices.Count;
            List<string> Find(List<OpenDamage> those) => choices.Select((_, i) => Describe(those.Select(o => o.Choices[i]).ToList(), player, choices.Select(c => c.Amount).Distinct().Count() > 1)).ToList();
            var options = Find(together).Select((t, i) => new ChoiceOption(Wording.Capitalize(t), isAboutTakers ? takers[i].CardId : null, i)).ToList();
            if (alike.Count > together.Count) options.AddRange(Find(alike).Select((t, i) => new ChoiceOption($"The same for all {alike.Count} that would be dealt damage or deal it now: {t}", value: choices.Count + i)));
            var names = together.Select(o => o.Part.Source.Name).Distinct().ToList();
            var who = names.Count > 3 ? $"{together.Count} sources" : names.Count > 1 ? $"{string.Join(", ", names.Take(names.Count - 1))} and {names.Last()}" : together.Count > 1 ? $"{together.Count} times {names[0]}" : names[0];
            return new HeldQuestion(ChoiceType.InsteadOfDamage, player, $"{who} would deal {together.Sum(o => o.Part.Amount)} damage to {NameFor(part.Target, player)}. What happens?", options, answer =>
            {
                foreach (var one in answer.Value < choices.Count ? together : alike) Decide(damage, one.Part, one.Choices[answer.Value % choices.Count]);
            }, part.Source.InstanceId);
        }

        /// <param name="outcomes">The same for each of several sources. What they do is added up.</param>
        /// <param name="player">Who reads it.</param>
        /// <param name="hasAmount">Whether to say how much damage is dealt in the end.</param>
        private string Describe(IReadOnlyList<DamageOutcome> outcomes, PlayerState player, bool hasAmount)
        {
            var steps = outcomes[0].Steps.Select((s, i) => new DamageStep(s.Change, s.Target, outcomes.Sum(o => o.Steps[i].Before), outcomes.Sum(o => o.Steps[i].After))).ToList();
            // Only the last one matters of those that hand on all of the damage.
            var parts = steps.Where((s, i) => !(s.IsHandedOn && i + 1 < steps.Count && steps[i + 1].IsHandedOn)).Select(s =>
            {
                var change = s.Change;
                if (change.To is GameTarget to)
                {
                    var why = to.CardId is int id && State.GetCard(id) == change.By.Source ? "" : $" ({change.Name})";
                    return s.IsHandedOn ? $"{NameFor(to, player)} {(to.PlayerId == player.PlayerId ? "take" : "takes")} it instead{why}" : $"{s.Before - s.After} of it goes to {NameFor(to, player)} instead{why}";
                }
                if (!change.IsPrevention) return $"{change.Name} makes it {s.After}";
                var prevents = s.After == s.Before ? change.Name : s.After == 0 ? $"{change.Name} prevents it" : $"{change.Name} prevents {s.Before - s.After} of it";
                return change.Then == null ? prevents : $"{prevents}: {change.Then}";
            }).ToList();
            if (hasAmount || parts.Count == 0) parts.Add($"{outcomes.Sum(o => o.Amount)} damage in the end");
            return string.Join(", then ", parts);
        }

        /// <summary>Settles what becomes of the damage of one source. It is still not dealt.</summary>
        private void Decide(HeldDamage damage, DamagePart part, DamageOutcome outcome)
        {
            var deciderId = FindWhoDecides(part.Target);
            damage.Next = null;
            foreach (var step in outcome.Steps)
            {
                var (change, taken) = (step.Change, step.Before - step.After);
                var shield = change.IsUsedUp ? change.By.Ability?.Rule.Shield : null;
                part.Changed.Add(change.Key);
                if (step.EndsAll && (change.IsPrevention || change.To != null)) damage.Ends.Add((step.Target, change.Key));
                if (shield != null) damage.Shields.Add(shield);
                if (shield?.Left is int left) shield.Left = left - taken;
                if (change.To is GameTarget to)
                {
                    damage.Log.Add($"{taken} damage from {part.Source.Name} is dealt to {State.NameOf(to)} instead.");
                    if (step.After > 0) damage.Parts.Add(new DamagePart(part.Source, to, taken, part.LastKnown, part.Changed));
                }
                else if (change.IsPrevention)
                {
                    damage.Prevented.Add(new PreventedDamage(change.By, change.Key, part, step.Target, step.Much, change.By.Ability?.Rule.IsReplacement == true ? 0 : taken));
                    if (change.Kind.Equals(CounterType.Shield)) damage.Shielded.Add(State.GetCard(step.Target.CardId.Value));
                    else if (change.By.Ability == null) damage.Log.Add($"{State.NameOf(step.Target)} has protection from {part.Source.Name}.");
                    else if (taken > 0 && !change.By.Ability.Rule.IsReplacement) damage.Log.Add(step.After == 0 ? $"The damage from {part.Source.Name} is prevented." : $"{taken} damage from {part.Source.Name} is prevented.");
                }
            }
            (part.Target, part.Amount) = (outcome.Target, outcome.Amount);
            // Otherwise it has gone to somebody who decides about the rest.
            part.IsDecided = part.Amount == 0 || FindWhoDecides(part.Target) == deciderId;
        }

        // ---------------------------------------------------------------- Dealing it

        private DealtDamage DealDamage(IEnumerable<DamagePart> parts, bool isCombatDamage)
        {
            // What one source deals to the same player or permanent is one thing: a creature that fights itself deals twice its power (701.14c).
            var together = parts.Where(p => p.Amount > 0).GroupBy(p => (p.Source, p.Target)).Select(same => new DamagePart(same.Key.Source, same.Key.Target, same.Sum(p => p.Amount), same.First().LastKnown));
            var damage = new HeldDamage(together, isCombatDamage);
            Begin(damage);
            return damage.Dealt;
        }

        /// <summary>
        /// Deals the damage. What one source does to several players and permanents at the same moment is one event: its controller gains life
        /// once with lifelink, and "whenever this creature deals damage" triggers once.
        /// </summary>
        private void Finish(HeldDamage damage)
        {
            var (moment, isCombatDamage) = (damage.Moment, damage.IsCombat);
            foreach (var line in damage.Log) WriteLog(line);
            foreach (var card in damage.Shielded) UseShieldCounter(card);
            foreach (var shield in damage.Shields) shield.IsUsed = !(shield.Left > 0);

            // Looked up first, because the damage itself may change them.
            var dealtToPlayers = new Dictionary<int, int>();
            var dealtToCards = new Dictionary<CardInstance, (int Amount, int Excess, CardInstance Source, CardSnapshot Then)>();
            var lost = _lostTogether = new Dictionary<int, int>();
            _rescued.Clear();
            var keepers = _lossOfKeepers = damage.Parts.Where(p => p.Target.PlayerId != null).Select(p => p.Target.PlayerId.Value).Distinct()
                .Where(id => FindLeastLife(State.GetPlayer(id)) != null).ToDictionary(id => id, id => 0);
            var least = keepers.Keys.ToDictionary(id => id, id => FindLeastLife(State.GetPlayer(id)).Value);
            var sources = damage.Parts.Where(p => p.Amount > 0 && IsStillThere(p.Target)).GroupBy(p => p.Source).Select(own => (Card: own.Key, Then: own.First().LastKnown ?? new CardSnapshot(own.Key), own.First().Keywords,
                Hits: own.GroupBy(p => p.Target).Select(same => (Target: same.Key, Amount: same.Sum(p => p.Amount))).ToList())).ToList();
            HealFirst(sources.SelectMany(s => s.Hits).Where(h => h.Target.CardId != null).Select(h => State.GetCard(h.Target.CardId.Value)));
            foreach (var (card, then, keywords, hits) in sources)
            {
                bool Has(string keyword) => keywords.Any(k => Keyword.Is(k, keyword)) || GivesDamageKeyword(card, keyword);
                var excess = new Dictionary<GameTarget, int>();
                foreach (var (target, amount) in hits)
                {
                    var before = State.ExcessDamage;
                    PutTogether(moment, () => DealTo(card, keywords, target, amount, isCombatDamage));
                    excess[target] = State.ExcessDamage - before;
                }
                if (!card.HasDealtDamage)
                {
                    card.HasDealtDamage = true;
                    State.Touch();
                }
                foreach (var hit in hits.Where(h => h.Target.PlayerId != null))
                {
                    dealtToPlayers.TryGetValue(hit.Target.PlayerId.Value, out var already);
                    dealtToPlayers[hit.Target.PlayerId.Value] = already + hit.Amount;
                    if (isCombatDamage) State.CombatDamageThisGame.Add((then.Name, hit.Target.PlayerId.Value));
                }

                // Lifelink is part of the damage itself and does not use the stack.
                var total = hits.Sum(h => h.Amount);
                damage.Dealt.Total += total;
                if (Has(Keyword.Lifelink)) ChangeLife(State.GetPlayer(then.ControllerId), total);
                foreach (var type in isCombatDamage ? new[] { TriggerType.DealsDamage, TriggerType.DealsCombatDamage } : new[] { TriggerType.DealsDamage })
                {
                    Trigger(new TriggerEvent(type) { Card = card, Snapshot = then, Amount = total, IsAllDamage = true, Moment = moment, IsCombatDamage = isCombatDamage });
                    foreach (var hit in hits)
                    {
                        var isToBattle = hit.Target.CardId is int id && State.GetCard(id).IsBattle;
                        Trigger(new TriggerEvent(type)
                        {
                            Card = card, Snapshot = then, PlayerId = hit.Target.PlayerId, Amount = hit.Amount, IsCombatDamage = isCombatDamage, IsToBattle = isToBattle,
                            IsToPlaneswalker = hit.Target.CardId is int planeswalkerId && State.GetCard(planeswalkerId).IsPlaneswalker, Moment = moment
                        });
                    }
                }
                foreach (var hit in hits.Where(h => h.Target.CardId != null))
                {
                    var harmed = State.GetCard(hit.Target.CardId.Value);
                    dealtToCards.TryGetValue(harmed, out var sum);
                    dealtToCards[harmed] = (sum.Amount + hit.Amount, sum.Excess + excess[hit.Target], sum.Source ?? card, sum.Then ?? then);
                    Trigger(new TriggerEvent(TriggerType.IsDealtDamage)
                    {
                        Card = harmed, PlayerId = harmed.ControllerId, Amount = hit.Amount, Excess = excess[hit.Target], Moment = moment, Source = card, SourceThen = then, IsCombatDamage = isCombatDamage,
                        DoneBy = then.ControllerId, SourceItem = isCombatDamage ? null : State.Resolving
                    });
                }
            }
            foreach (var (harmed, sum) in dealtToCards.Select(p => (p.Key, p.Value)))
            {
                Trigger(new TriggerEvent(TriggerType.IsDealtDamage)
                {
                    Card = harmed, PlayerId = harmed.ControllerId, Amount = sum.Amount, Excess = sum.Excess, IsAllDamage = true, Moment = moment, Source = sum.Source, SourceThen = sum.Then,
                    IsCombatDamage = isCombatDamage, DoneBy = sum.Then.ControllerId
                });
            }
            _lostTogether = null;
            _lossOfKeepers = null;
            if (keepers.Count > 0)
            {
                // Life that they gain for prevented damage counts as well.
                FinishPrevention(damage.Prevented);
                _lostTogether = lost;
                foreach (var keeper in keepers)
                {
                    var player = State.GetPlayer(keeper.Key);
                    var loss = ReplaceAmount(ReplacementType.LoseLife, keeper.Key, keeper.Value, wantsFew: true);
                    ChangeLife(player, -Math.Min(loss, Math.Max(0, player.Life - least[keeper.Key])), isReplaced: true);
                }
                _lostTogether = null;
            }
            foreach (var pair in lost) Trigger(new TriggerEvent(TriggerType.LoseLife) { PlayerId = pair.Key, Amount = pair.Value, Moment = moment });
            foreach (var pair in dealtToPlayers) Trigger(new TriggerEvent(TriggerType.PlayerIsDealtDamage) { PlayerId = pair.Key, Amount = pair.Value, Moment = moment, IsCombatDamage = isCombatDamage });
            if (keepers.Count == 0) FinishPrevention(damage.Prevented);
        }

        /// <summary>
        /// What damage of this moment costs the players who keep some life of it, while it is dealt. They lose it at the end, because all that happens to
        /// their life at the same time counts, such as life that they gain with lifelink (120.4d).
        /// </summary>
        private Dictionary<int, int> _lossOfKeepers;

        /// <summary>For "damage that would reduce your life total to less than 1 reduces it to 1 instead". Null without it, or for a player who has less already.</summary>
        private int? FindLeastLife(PlayerState player) =>
            State.FindRules(RuleType.DamageLeavesLife, player).Select(r => (int?)r.Ability.Rule.Number).Where(least => least <= player.Life).Max();

        /// <summary>Removes the damage that is already on a creature which heals as it is dealt more (701.69a).</summary>
        private void HealFirst(IEnumerable<CardInstance> harmed)
        {
            var rules = State.FindRules(RuleType.HealsFirst).ToList();
            if (rules.Count == 0) return;
            foreach (var card in harmed.Distinct().Where(c => c.DamageMarked > 0 && rules.Any(r => r.Fits(r.Ability.Rule.Cards, c))).ToList())
            {
                WriteLog($"{card.DamageMarked} damage on {card.Name} is healed.");
                card.DamageMarked = 0;
            }
        }

        /// <summary>615.5: what else happens for prevented damage, right after the rest of it has been dealt.</summary>
        private void FinishPrevention(List<PreventedDamage> prevented)
        {
            foreach (var group in prevented.Where(p => p.By.Ability?.Rule.WhenPrevented != null)
                .GroupBy(p => (p.Key, To: p.By.Ability.Rule.CountsTogether ? GameTarget.None : p.Target, From: p.By.Ability.Rule.IsForEachSource ? p.Part.Source : null)).ToList())
            {
                var first = group.First();
                first.By.Ability.Rule.WhenPrevented(this, new EffectContext(State, first.By.Source, first.By.ControllerId) { Prevented = first.Part }, first.Part.Source, first.Target, group.Sum(p => p.Amount));
            }
            // Once for each effect that has prevented some of what is dealt at the same time (615.13).
            foreach (var group in prevented.Where(p => p.Really > 0 && p.Target.PlayerId != null).GroupBy(p => (p.Key, p.Target.PlayerId)))
            {
                Trigger(new TriggerEvent(TriggerType.DamagePrevented) { PlayerId = group.Key.PlayerId, Amount = group.Sum(p => p.Really) });
            }
        }

        /// <summary>Damage beyond what is lethal, or beyond the loyalty or defense counters. The greatest of these counts (120.4a).</summary>
        private static int FindExcess(CardInstance card, int amount, bool isDeathtouch)
        {
            var limits = new List<int>();
            if (card.IsCreature)
            {
                var lethal = Math.Max(0, card.Toughness - card.DamageMarked);
                limits.Add(isDeathtouch ? Math.Min(1, lethal) : lethal);
            }
            if (card.IsPlaneswalker) limits.Add(card.Loyalty);
            if (card.IsBattle) limits.Add(card.GetCounters(CounterType.Defense));
            return limits.Count == 0 ? 0 : Math.Max(0, amount - limits.Min());
        }

        /// <summary>"Instant and sorcery spells you control have lifelink."</summary>
        private bool GivesDamageKeyword(CardInstance source, string keyword) => State.FindRules(RuleType.DamageHasKeyword).Any(r =>
            r.Ability.Rule.Cards != null && r.Ability.Rule.Keyword == keyword && source.Zone == ZoneType.Stack && r.Fits(r.Ability.Rule.Cards, source));

        private void DealTo(CardInstance source, IReadOnlyList<string> keywords, GameTarget target, int amount, bool isCombatDamage)
        {
            bool Has(string keyword) => keywords.Any(k => Keyword.Is(k, keyword)) ||
                GivesDamageKeyword(source, keyword) || State.FindRules(RuleType.DamageHasKeyword).Any(r => r.Ability.Rule.Cards == null && r.Ability.Rule.Keyword == keyword && (!r.Ability.Rule.OnlyToPlayers || (target.PlayerId is int id && RuleChange.IsAbout(r.Ability.Rule.Harmed, r.ControllerId, id))));
            if (target.PlayerId is int playerId)
            {
                var player = State.GetPlayer(playerId);
                Raise(new DamageDealt(source.InstanceId, source.ControllerId, target, amount, isCombatDamage), $"{source.Name} deals {amount} damage to {player.Name}.");
                if (isCombatDamage && source.IsCommander) player.AddCommanderDamage(source.CommanderPart.InstanceId, amount);

                var poison = isCombatDamage ? keywords.Sum(ParseToxic) : 0;
                if (Has(Keyword.Infect)) poison += amount;
                else if (!State.FindRules(RuleType.DamageCostsNoLife, player).Any())
                {
                    if (_lossOfKeepers != null && _lossOfKeepers.TryGetValue(playerId, out var already)) _lossOfKeepers[playerId] = Numbers.Add(already, amount);
                    else ChangeLife(player, -amount);
                }
                if (poison > 0) DoAs(source.ControllerId, () => AddPoison(player, poison));
                return;
            }

            var card = State.GetCard(target.CardId.Value);
            Raise(new DamageDealt(source.InstanceId, source.ControllerId, target, amount, isCombatDamage), $"{source.Name} deals {amount} damage to {card.Name}.");
            // Looked up first, because removing the last loyalty counter does not change what it was.
            var (isPlaneswalker, isBattle) = (card.IsPlaneswalker, card.IsBattle);
            State.ExcessDamage += FindExcess(card, amount, Has(Keyword.Deathtouch));
            if (card.IsCreature)
            {
                if (Has(Keyword.Infect) || Has(Keyword.Wither)) PutCounters(card, CounterType.MinusOneMinusOne, amount, source.ControllerId);
                else card.DamageMarked = Numbers.Add(card.DamageMarked, amount);
                if (Has(Keyword.Deathtouch)) card.HasDeathtouchDamage = true;
            }
            if (isPlaneswalker)
            {
                var keepsOne = amount >= card.Loyalty && card.Loyalty > 0 && State.FindRules(RuleType.KeepsLastLoyalty).Any(r => r.Fits(r.Ability.Rule.Cards, card));
                ChangeCounters(card, CounterType.Loyalty, keepsOne ? 1 - card.Loyalty : -amount);
            }
            if (isBattle) ChangeCounters(card, CounterType.Defense, -amount);
        }
    }
}

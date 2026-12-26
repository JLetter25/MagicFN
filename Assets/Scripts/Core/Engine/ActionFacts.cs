using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// What a player should know about a spell, an ability or an answer before they choose it: what it costs now, what it does, and what it could be
    /// aimed at. It is taken from the text of the card and from the state of the game, and changes nothing.
    /// </summary>
    public sealed class ActionFacts
    {
        private const string ByHand = "You make the mana for it yourself.";
        private const RegexOptions Options = RegexOptions.CultureInvariant;

        /// <summary>The most letters of a whole card, because its picture is there as well.</summary>
        private const int MostOfCard = 260;
        private static readonly Regex Reminder = new Regex(@"\s*\([^)]*\)", Options);

        // "{2}, {T}: Draw a card." and "+1: Untap two target lands." Quoted abilities and sentences have colons, too.
        private static readonly Regex CostAndEffect = new Regex(@"^(?<cost>[^:.""\u2022]+): (?<effect>.+)$", Options | RegexOptions.Singleline);

        // "Equip {2}", "Crew 3", "Equip\u2014Pay 3 life"
        private static readonly Regex KeywordAndCost = new Regex(@"^(?<name>[A-Z][A-Za-z' -]*?)(?: ?\u2014 ?| (?=[{\d]))(?<cost>.+)$", Options);
        private static readonly Regex NextPart = new Regex(@"(?<=\}, )[a-z]", Options);
        private static readonly Regex Symbol = new Regex(@"\{[^{}]+\}", Options);
        private static readonly Regex Target = new Regex(@"\btarget\b", Options);
        private static readonly Regex ClassLevel = new Regex(@"^Level \d+$", Options);
        private static readonly Regex Limits = new Regex(@"\s*Activate only (?![^.]*\bonce\b)[^.]+\.", Options);
        private static readonly Regex Sentence = new Regex(@"[^.\n]+(?:\.(?=\s|$|"")""?|$)", Options | RegexOptions.Multiline);

        // What a card says about having been cast in another way than usual.
        private static readonly Regex AboutOption = new Regex(@"\b(?:kicked|bargained|gift was(?:n't| not)? promised|cost was(?:n't| not)? paid|was(?:n't| not)? cast (?:for|using)|if (?:evidence was(?:n't| not)? collected|you (?:paid|sacrificed|revealed|discarded|blighted|collected|beheld)\b))", Options | RegexOptions.IgnoreCase);

        // Numbers that anybody can count on the table, and that do not depend on what is still going to be chosen.
        private static readonly Regex Countable = new Regex(@"^the (?:number of|greatest) (?!.*(?:\b(?:targets?|targeted|that|this|it|its|them|their|they|those|sacrificed|chosen|spent|paid|exiled|discarded|library|libraries|X|equipped|enchanted)\b|[~+]))(?:.*\b(?:you control|on the battlefield|in your (?:graveyard|hand)|in all graveyards))$", Options);
        private static readonly Dictionary<Type, FieldInfo[]> Fields = new Dictionary<Type, FieldInfo[]>();

        private static readonly IReadOnlyList<GameTarget> NoTargets = Array.Empty<GameTarget>();

        /// <summary>For example "Equip" or "Cast Fire". Empty for an ability without a name.</summary>
        public string Name { get; private set; } = "";

        /// <summary>What to pay now, in symbols and words, such as "{1}, {T}, Sacrifice a creature". Empty when it costs nothing.</summary>
        public string Cost { get; private set; } = "";

        /// <summary>What it does. Empty when only the keyword says that.</summary>
        public string Effect { get; private set; } = "";

        /// <summary>The keyword behind it, such as "Equip" or "Overload", or null.</summary>
        public string Keyword { get; private set; }

        /// <summary>What comes of it in this game, such as "Its loyalty goes from 3 to 4." or how many creatures there are to count. Empty when there is nothing to say.</summary>
        public string Now { get; private set; } = "";

        /// <summary>What can be chosen as the first target. Empty without a target, and when it is not certain yet.</summary>
        public IReadOnlyList<GameTarget> Targets { get; private set; } = NoTargets;

        /// <summary>Why it cannot be used now, or null when it can.</summary>
        public string Problem { get; private set; }

        // ---------------------------------------------------------------- Playing cards and using abilities

        /// <returns>Null for actions that need no explanation.</returns>
        public static ActionFacts Of(GameState state, GameAction action)
        {
            switch (action)
            {
                case PlayLand play:
                    var land = state.GetCard(play.CardId).GetFace(play.FaceIndex);
                    return new ActionFacts { Name = "Play " + land.Name, Effect = "It is your land for this turn. " + DescribeFace(land) };
                case CastSpell cast: return state.Ask(() => OfSpell(state, cast));
                case ActivateAbility use: return state.Ask(() => OfAbility(state, use));
                case TapForMana tap:
                    var card = state.GetCard(tap.CardId);
                    return OfMana(state, card, card.Effective.ManaOptions[tap.OptionIndex]);
                case ResolveChoice answer when state.PendingChoice is PendingChoice asked && asked.Id == answer.ChoiceId && answer.OptionIndex >= 0 && answer.OptionIndex < asked.Options.Count:
                    var option = asked.Options[answer.OptionIndex];
                    return option.Way != null ? state.Ask(() => OfWay(option.Way)) : option.Mode != null ? state.Ask(() => OfMode(state, asked, option.Mode)) : null;
                default: return null;
            }
        }

        /// <summary>The abilities of a permanent or a commander that its player cannot use now, with the reason.</summary>
        public static IReadOnlyList<ActionFacts> FindClosedAbilities(GameState state, int playerId, int cardId)
        {
            if (!state.TryGetCard(cardId, out var card) || card.ControllerId != playerId || (card.Zone != ZoneType.Battlefield && card.Zone != ZoneType.Command)) return Array.Empty<ActionFacts>();
            return state.Ask(() =>
            {
                var closed = new List<ActionFacts>();
                var abilities = card.Effective.Activated;
                for (var i = 0; i < abilities.Count; i++)
                {
                    if (abilities[i].Zone != card.Zone || abilities[i].IsOnlyForOthers) continue;
                    var use = new ActivateAbility(playerId, cardId, i) { TapsForMana = true };
                    if (!(ActionRules.GetError(state, use) is string problem)) continue;
                    var facts = OfAbility(state, use);
                    (facts.Problem, facts.Targets) = (problem, NoTargets);
                    closed.Add(facts);
                }
                return closed;
            });
        }

        private static ActionFacts OfSpell(GameState state, CastSpell cast)
        {
            var card = state.GetCard(cast.CardId);
            var face = card.GetFace(cast.FaceIndex);
            var player = state.GetPlayer(cast.PlayerId);
            var ways = ActionRules.GetWaysToCast(state, player, card, cast).ToList();
            var open = ways.Where(w => w.FindProblem() == null).ToList();
            var way = open.Count == 1 ? open[0] : open.Count == 0 && ways.Count == 1 ? ways[0] : null;
            var isFaceDown = face.Name == FaceDown.Name;
            var facts = new ActionFacts
            {
                Name = $"Cast {(isFaceDown ? card.GetFace(0).Name + " face down" : face.Name)}",
                // With several ways, the question about them has their prices.
                Cost = way != null ? DescribePrice(way) : face.ManaCost?.Text ?? "",
                Effect = isFaceDown ? "A 2/2 creature without a name. Nobody else sees which card it is." : DescribeFace(face)
            };
            if (way?.Option != null && way.Option.Name != null)
            {
                facts.Name += $" ({way.Option.Name})";
                facts.Keyword = FindKeyword(way.Option.Name);
            }
            if (cast.PaysByHand) facts.Now = ByHand;
            if (way != null) facts.Add(state, way, ActionRules.GetImpliedModes(way.Ability, Array.Empty<int>()));
            return facts;
        }

        private static ActionFacts OfAbility(GameState state, ActivateAbility use)
        {
            var card = state.GetCard(use.CardId);
            var player = state.GetPlayer(use.PlayerId);
            var ability = card.Effective.Activated[use.AbilityIndex];
            var announcement = Announcement.ForActivated(state, player, card, ability, tapsForMana: true);
            var facts = Read(ability);
            // Other cards can change what it costs.
            if (ability.Cost.Mana != null && announcement.FindPriceNow() is ManaCost price && price.Text != ability.Cost.Mana.Text)
            {
                facts.Cost = facts.Cost.Contains(ability.Cost.Mana.Text) ? facts.Cost.Replace(ability.Cost.Mana.Text, price.ManaValue == 0 && price.XCount == 0 ? "{0}" : price.Text) : facts.Cost;
            }
            // A Class says under "{1}{W}: Level 2" what comes with that level.
            if (ClassLevel.IsMatch(facts.Effect)) (facts.Name, facts.Effect) = (facts.Effect, FindLevel(card.Face.OracleText, facts.Effect));
            if (use.PaysByHand) facts.Now = ByHand;
            facts.Add(state, announcement, ActionRules.GetImpliedModes(ability, Array.Empty<int>()));
            if (ability.Cost.Loyalty is int change && !ability.Cost.IsLoyaltyX && change + ActionRules.FindMoreLoyalty(state, player) is var more && more != 0)
            {
                var left = card.Loyalty + more;
                facts.Now = Join(left < 0 ? "" : left == 0 ? $"{card.Name} has no loyalty left then, and goes away." : $"Loyalty {card.Loyalty}, then {left}.", facts.Now);
            }
            return facts;
        }

        /// <summary>Divides the text of an ability into what it costs and what it does.</summary>
        internal static ActionFacts Read(ActivatedAbility ability)
        {
            var text = Reminder.Replace(ability.Text, "").Trim();
            var facts = new ActionFacts();
            var parts = CostAndEffect.Match(text);
            if (parts.Success)
            {
                (facts.Cost, facts.Effect) = (parts.Groups["cost"].Value, Limits.Replace(parts.Groups["effect"].Value, "").Trim());
                return facts;
            }
            if (text.StartsWith("\u2022", StringComparison.Ordinal))
            {
                facts.Effect = text.TrimStart('\u2022', ' ');
                return facts;
            }
            var named = KeywordAndCost.Match(text);
            facts.Name = named.Success ? named.Groups["name"].Value : text.TrimEnd('.');
            facts.Keyword = FindKeyword(facts.Name);
            facts.Cost = NextPart.Replace(Wording.Capitalize(ability.Cost.Text), part => part.Value.ToUpperInvariant());
            // What has neither a colon nor a cost behind it is a sentence of its own.
            if (named.Success || facts.Name.IndexOf(' ') < 0) return facts;
            (facts.Effect, facts.Name, facts.Keyword) = (text, "", null);
            return facts;
        }

        private static string FindLevel(string text, string level) => string.Join(" ", Reminder.Replace(text ?? "", "").Split('\n').SkipWhile(l => !l.EndsWith(": " + level, StringComparison.Ordinal)).Skip(1)
            .TakeWhile(l => !Regex.IsMatch(l, @": Level \d+$", Options)));

        private static ActionFacts OfMana(GameState state, CardInstance card, ManaOption option)
        {
            var costs = new List<string>();
            var price = option.Cost == null ? null : Announcement.ForMana(state, state.GetPlayer(card.ControllerId), card, option).FindPriceNow();
            if (price != null && price.ManaValue > 0) costs.Add(price.Text);
            if (option.TapsSource) costs.Add("{T}");
            if (option.LifeCost > 0) costs.Add($"Pay {option.LifeCost} life");
            if (option.Extra != null) costs.Add(Wording.Capitalize(option.Extra.Text));
            if (option.SacrificesSource) costs.Add("Sacrifice it");
            if (option.Sacrifice != null) costs.Add($"Sacrifice {Wording.One(option.Sacrifice.Text)}");
            var mana = TapForMana.DescribeMana(state, card, option);
            return new ActionFacts
            {
                Cost = string.Join(", ", costs),
                Effect = (option.IsForAnother ? "Another player gets " : "Add ") + mana + ".",
                Now = Join(option.Restriction == null ? "" : FloatingMana.DescribeLimit("This mana", option.Restriction.For(card).Text),
                    option.DamageToController > 0 ? $"You take {option.DamageToController} damage." : "", option.LifeGain > 0 ? $"You gain {option.LifeGain} life." : "")
            };
        }

        // ---------------------------------------------------------------- Answers

        private static ActionFacts OfWay(Announcement way)
        {
            var text = SplitFace(way.Face);
            var option = way.Option;
            var isUsual = option == null && way.Permission?.Name == null;
            var facts = new ActionFacts { Cost = DescribePrice(way) };
            if (isUsual)
            {
                facts.Name = way.FaceIndex == SpecialFace.Alternate ? AlternateFace.Prototype : way.Permission?.IsFree == true ? "For free" : "Cast it normally";
                facts.Effect = text.Usual;
            }
            else
            {
                facts.Name = CastingOption.JoinNames(way.Permission?.Name, option?.Name);
                facts.Keyword = FindKeyword(option?.Parts[0].Name ?? facts.Name);
                // "Sacrifice a creature" stands for itself, and so does one of the things to choose from.
                if (facts.Name.StartsWith("\u2022", StringComparison.Ordinal)) (facts.Effect, facts.Name) = (facts.Name.TrimStart('\u2022', ' '), "");
                else if (option?.Ability != null && option.Ability.Text.Length > 0 && option.Ability.Text != option.Name) facts.Effect = Wording.Capitalize(option.Ability.Text);
                // Its text says "each" instead of "target" then (702.96a).
                else if (facts.Keyword == "Overload") facts.Effect = Target.Replace(text.Usual, "each");
                else facts.Effect = text.WithOption;
                if (facts.Name.StartsWith("{", StringComparison.Ordinal)) facts.Name = ""; // The price says it.
                if (facts.Name == "Alternative cost") facts.Name = "For another cost";
            }
            // The question names only one face, so that the others say which they are.
            if (way.Permission?.From is string from) facts.Now = $"{from} allows this.";
            facts.Add(way.State, way, ActionRules.GetImpliedModes(way.Ability, Array.Empty<int>()));
            return facts;
        }

        private static ActionFacts OfMode(GameState state, PendingChoice asked, Mode mode)
        {
            var facts = new ActionFacts { Effect = mode.Text, Cost = mode.Cost?.Text ?? "" };
            if (asked.CardId is int id && state.TryGetCard(id, out var card)) facts.Add(mode, new EffectContext(state, card, asked.PlayerId));
            return facts;
        }

        /// <summary>For "choose one": what is on the card but cannot be chosen, or was chosen already.</summary>
        internal static IReadOnlyList<(string Text, string Reason)> FindClosedModes(Announcement a)
        {
            var open = a.GetPossibleModes().ToList();
            var closed = new List<(string, string)>();
            for (var i = 0; i < a.Ability.Modes.Count; i++)
            {
                var mode = a.Ability.Modes[i];
                if (a.Modes.Contains(i) && !a.Ability.MayRepeatModes) closed.Add((mode.Text, "Chosen"));
                else if (!open.Contains(i)) closed.Add((mode.Text, !Targeting.CanChooseAll(mode.Targets, a.Context) ? "There is no target for this now." : a.Ability.OnlyNewModes ? "It was chosen before." : "You cannot pay for this as well."));
            }
            return closed;
        }

        /// <summary>What will happen with the choices that were made so far, for the questions that come after them, or null.</summary>
        internal static string DescribeOutcome(Announcement a)
        {
            string text;
            if (a.Ability == null) text = a.Face == null ? "" : DescribeFace(a.Face);
            else if (a.Ability.HasModesToChoose) text = string.Join(" ", a.Modes.Select(m => a.Ability.Modes[m].Text));
            else if (a.Ability is ActivatedAbility used) text = Read(used).Effect;
            else if (a.Ability.Text.Length > 0) text = a.Ability.Text;
            else text = a.Face == null ? "" : a.Option == null ? SplitFace(a.Face).Usual : DescribeFace(a.Face);
            text = Reminder.Replace(text, "").Trim();
            return text.Length == 0 ? null : Wording.Capitalize(text);
        }

        // ---------------------------------------------------------------- Parts of it

        private void Add(GameState state, Announcement a, IReadOnlyList<int> modes)
        {
            if (a.Ability == null)
            {
                if (a.TargetSpecs.Count > 0) Targets = Targeting.GetLegalTargets(a.TargetSpecs[0], a.Context).ToList();
                return;
            }
            if (modes == null || modes.Count == 0) return;
            foreach (var mode in modes) Add(a.Ability.Modes[mode], a.Context);
        }

        private void Add(Mode mode, EffectContext context)
        {
            if (Targets.Count == 0 && mode.Targets.Count > 0 && mode.Targets[0].ChosenBy == null) Targets = Targeting.GetLegalTargets(mode.Targets[0], context).ToList();
            Now = Join(new[] { Now }.Concat(FindNumbers(mode.Effect).Select(n => $"{DescribeNumber(n.Text)} is {n.Evaluate(context)} now.")).Distinct().ToArray());
        }

        private const string NumberOf = "the number of ";

        /// <summary>The parser also has texts such as "the number of creature you control".</summary>
        private static string DescribeNumber(string text) => Wording.Capitalize(text.StartsWith(NumberOf, StringComparison.Ordinal) ? NumberOf + Wording.Several(text.Substring(NumberOf.Length)) : text);

        /// <summary>The amounts in an effect that can be counted on the table before it happens.</summary>
        internal static IReadOnlyList<Amount> FindNumbers(Effect effect)
        {
            var found = new List<Amount>();
            if (effect != null) Collect(effect, found, new HashSet<object>(), 0);
            return found.GroupBy(a => a.Text).Select(g => g.First()).ToList();
        }

        private static void Collect(object part, List<Amount> found, HashSet<object> seen, int depth)
        {
            if (part == null || depth > 6 || !seen.Add(part)) return;
            if (part is Amount amount)
            {
                if (Countable.IsMatch(amount.Text)) found.Add(amount);
                return;
            }
            if (part is System.Collections.IEnumerable list && !(part is string))
            {
                foreach (var item in list) if (item is Effect || item is Amount) Collect(item, found, seen, depth + 1);
                return;
            }
            if (!(part is Effect)) return;
            foreach (var field in FindFields(part.GetType())) Collect(field.GetValue(part), found, seen, depth + 1);
        }

        private static FieldInfo[] FindFields(Type type)
        {
            lock (Fields)
            {
                if (Fields.TryGetValue(type, out var known)) return known;
                var fields = new List<FieldInfo>();
                for (var t = type; t != null && t != typeof(object); t = t.BaseType)
                {
                    fields.AddRange(t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Where(f => typeof(Effect).IsAssignableFrom(f.FieldType) || f.FieldType == typeof(Amount) || (f.FieldType != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(f.FieldType))));
                }
                return Fields[type] = fields.ToArray();
            }
        }

        /// <summary>All that is paid for a spell, with what other cards add or take off.</summary>
        private static string DescribePrice(Announcement way)
        {
            var costs = way.Costs.Select(c => c.TextWithoutMana).Where(t => t.Length > 0).Select(Wording.DescribePayment).ToList();
            var mana = way.FindPriceNow();
            if (mana != null && (mana.ManaValue > 0 || mana.XCount > 0 || costs.Count == 0)) costs.Insert(0, mana.Text.Length == 0 ? "{0}" : SumUp(mana.Text));
            return string.Join(", ", costs);
        }

        /// <summary>{7}{U}{U} for {2}{U}{U} and {5} more.</summary>
        private static string SumUp(string mana)
        {
            var symbols = Symbol.Matches(mana).Cast<Match>().Select(m => m.Value).ToList();
            var numbers = symbols.Where(s => int.TryParse(s.Trim('{', '}'), out _)).ToList();
            if (numbers.Count == 0) return mana;
            var isX = symbols.ToLookup(s => s == "{X}");
            return $"{string.Concat(isX[true])}{{{numbers.Sum(n => int.Parse(n.Trim('{', '}')))}}}{string.Concat(isX[false].Where(s => !numbers.Contains(s)))}";
        }

        private static string DescribeFace(CardCharacteristics face)
        {
            // What the card can do in the hand or the graveyard is not a part of playing it.
            var others = face.Behavior.Activated.Where(a => a.Zone != ZoneType.Battlefield).Select(a => Read(a).Name).Where(n => n.Length > 0).ToList();
            var lines = Reminder.Replace(face.OracleText ?? "", "").Split('\n').Select(l => l.Trim())
                .Where(l => l.Length > 0 && !others.Any(o => l.StartsWith(o, StringComparison.Ordinal)) && !(others.Count > 0 && l.StartsWith("When you cycle ", StringComparison.Ordinal)));
            var text = string.Join("\n", (face.HasType("Creature") ? new[] { $"A {face.Power}/{face.Toughness} creature." } : new string[0]).Concat(lines));
            return Wording.Shorten(text, MostOfCard);
        }

        /// <summary>What a permanent becomes when it transforms, such as "Lost Vale, a land. It says: ...". Null when it has no other side.</summary>
        public static string DescribeOtherSide(CardInstance card)
        {
            if (!card.IsDoubleFaced || card.CurrentFaceIndex > 1) return null;
            var other = card.GetFace(1 - card.CurrentFaceIndex);
            var types = other.TypeLine.Split('\u2014')[0].Trim().ToLowerInvariant();
            var kind = Wording.AddArticle(other.HasType("Creature") ? $"{other.Power}/{other.Toughness} {types}" : types);
            var text = Reminder.Replace(other.OracleText ?? "", "").Replace('\n', ' ').Trim();
            return $"{other.Name}, {kind}." + (text.Length == 0 ? "" : $" It says: \"{Wording.Shorten(text, MostOfCard)}\"");
        }

        /// <summary>What a card does when it is cast for its mana cost, and what is different with another way to cast it.</summary>
        private static (string Usual, string WithOption) SplitFace(CardCharacteristics face)
        {
            var (usual, with) = (new List<string>(), new List<string>());
            foreach (var line in Reminder.Replace(face.OracleText ?? "", "").Split('\n'))
            {
                // "Kicker {5}" is what the question is about.
                if (face.Behavior.CastingOptions.Any(o => o.Parts.Any(p => line.StartsWith(FindKeyword(p.Name), StringComparison.OrdinalIgnoreCase)))) continue;
                foreach (Match sentence in Sentence.Matches(line)) (AboutOption.IsMatch(sentence.Value) ? with : usual).Add(sentence.Value.Trim());
            }
            var start = face.HasType("Creature") ? $"A {face.Power}/{face.Toughness} creature. " : "";
            return (Wording.Shorten((start + string.Join(" ", usual.Where(s => s.Length > 0))).Trim(), MostOfCard), Wording.Shorten(string.Join(" ", with), MostOfCard));
        }

        /// <summary>"Kicker" for "Kicker {2}", and "Gift" for "Gift a card".</summary>
        private static string FindKeyword(string name)
        {
            var end = name.IndexOfAny(new[] { '{', '\u2014' });
            var word = (end > 0 ? name.Substring(0, end) : name).Trim();
            while (word.Length > 0 && char.IsDigit(word[word.Length - 1])) word = word.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').Trim();
            return word.StartsWith("Gift ", StringComparison.Ordinal) ? "Gift" : word.Length == 0 ? name : word;
        }

        private static string Join(params string[] sentences) => string.Join(" ", sentences.Where(s => !string.IsNullOrEmpty(s)));
    }
}

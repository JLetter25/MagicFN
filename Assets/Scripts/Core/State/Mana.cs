using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Models;

namespace Commander.Core.State
{
    public enum ManaType { W, U, B, R, G, C }

    /// <summary>What mana is about to be spent on: a spell, an ability or a special action.</summary>
    public sealed class ManaPurpose
    {
        private readonly int _faceIndex;

        private ManaPurpose(CardInstance spellCard, int faceIndex, CardInstance abilitySource) => (SpellCard, _faceIndex, AbilitySource) = (spellCard, faceIndex, abilitySource);

        /// <summary>The face that is cast, or null for an ability.</summary>
        public CardCharacteristics Spell => SpellCard?.GetFace(_faceIndex);
        public CardInstance AbilitySource { get; }

        /// <summary>The card of a special action (116.2), such as turning it face up or foretelling it. That is no ability.</summary>
        internal CardInstance ActionSource { get; private set; }

        /// <summary>The ability, unless it is a mana ability.</summary>
        internal Cards.ActivatedAbility Ability { get; private set; }

        /// <param name="card">The card, which may still be where it is cast from.</param>
        /// <param name="faceIndex">The face that is cast.</param>
        public static ManaPurpose Cast(CardInstance card, int faceIndex) => new ManaPurpose(card, faceIndex, null);
        public static ManaPurpose Activate(CardInstance source) => new ManaPurpose(null, 0, source);
        internal static ManaPurpose Activate(CardInstance source, Cards.ActivatedAbility ability) =>
            ability.IsNoAbility ? new ManaPurpose(null, 0, null) { ActionSource = source } : new ManaPurpose(null, 0, source) { Ability = ability };

        /// <summary>Whether what is paid contains {X}.</summary>
        internal bool HasX { get; set; }

        /// <summary>How the spell is cast, such as "Kicker", or null.</summary>
        internal string Option { get; set; }

        /// <summary>Who casts the spell. Until it is on the stack, its card still belongs to whoever owns it.</summary>
        internal int? CasterId { get; set; }
        internal CardInstance SpellCard { get; }

        /// <summary>The colors of the spell, with what effects do to them.</summary>
        internal IReadOnlyCollection<ManaType> SpellColors => SpellCard.AsSpell(_faceIndex, () => SpellCard.Effective.Colors);

        internal bool IsSpellOfOnly(ManaType color) => SpellCard != null && SpellColors.Distinct().SequenceEqual(new[] { color });
        internal bool IsSpellOf(string type) => SpellCard != null && type != null && SpellCard.AsSpell(_faceIndex, () => SpellCard.Effective.HasType(type));
        internal bool IsAbilityOf(string type) => AbilitySource != null && type != null && AbilitySource.Effective.HasType(type);

        /// <summary>For "abilities of Dragons": without the word "source" or "card" that means permanents (109.2).</summary>
        internal bool IsAbilityOfPermanent => AbilitySource?.Zone == ZoneType.Battlefield;

        /// <summary>For spells and sources of abilities that a filter describes. It only looks at the card itself, so it does not matter whose point of view it is.</summary>
        /// <param name="fits">What the spell has to be.</param>
        /// <param name="context">Who asks, or null when that makes no difference.</param>
        internal bool IsSpellThat(Effects.CardFilter fits, Effects.EffectContext context = null) => SpellCard != null &&
            SpellCard.WhenCastWith(Option, () => fits.MatchesSpell(SpellCard, _faceIndex, context ?? new Effects.EffectContext(SpellCard.Game, SpellCard, SpellCard.ControllerId)));
        internal bool IsAbilityOf(Effects.CardFilter fits) => AbilitySource != null && fits.Matches(AbilitySource, new Effects.EffectContext(AbilitySource.Game, AbilitySource, AbilitySource.ControllerId));
    }

    /// <summary>A limit on what mana may pay for, as in "Spend this mana only to cast creature spells."</summary>
    public sealed class ManaRestriction
    {
        /// <summary>How <see cref="Text"/> refers to a type that is only known once the source has entered.</summary>
        internal const string ChosenType = "the chosen type";
        internal const string ChosenColor = "the chosen color";

        private readonly Func<ManaPurpose, string, bool> _allows;
        private readonly string _chosenType;

        public ManaRestriction(string text, Func<ManaPurpose, bool> allows) : this(text, (purpose, _) => allows(purpose)) { }

        /// <param name="text">What players read.</param>
        /// <param name="allows">Gets the purpose and the creature type that was chosen for the source of the mana.</param>
        internal ManaRestriction(string text, Func<ManaPurpose, string, bool> allows, string chosenType = null)
        {
            Text = text;
            _allows = allows;
            _chosenType = chosenType;
        }

        public string Text { get; }

        /// <summary>For "When that mana is spent to cast a creature spell, scry 1.": which spells, and what happens.</summary>
        internal (Effects.CardFilter Spells, Cards.TriggeredAbility Ability)? WhenSpent { get; set; }

        /// <summary>For "When you spend this mana to cast a spell or activate an ability, ...".</summary>
        internal bool SpentOnAbilities { get; set; }

        /// <summary>For "If that mana is spent on a creature spell, it gains haste."</summary>
        internal ManaGift Gift { get; set; }

        /// <summary>For "This mana can't be spent to pay generic mana costs."</summary>
        internal bool IsNotForGeneric { get; set; }

        /// <summary>For "and that spell can't be countered".</summary>
        public bool MakesUncounterable { get; internal set; }

        /// <summary>Whether there is anything that the mana cannot pay for. If it only does more for some spells, it is no limit.</summary>
        internal bool IsLimit => !AllowsOtherCosts || (WhenSpent == null && Gift == null);

        /// <summary>The restriction for mana from one permanent, whose chosen type no longer changes.</summary>
        internal ManaRestriction For(CardInstance source) => source.ChosenType == null || (!Text.Contains(ChosenType) && !Text.Contains(ChosenColor)) ? this
            : new ManaRestriction(Text.Replace(ChosenType, "type " + source.ChosenType).Replace(ChosenColor, "the color " + source.ChosenType.ToLowerInvariant()), _allows, source.ChosenType) { MakesUncounterable = MakesUncounterable, AllowsOtherCosts = AllowsOtherCosts, IsNotForGeneric = IsNotForGeneric, WhenSpent = WhenSpent, SpentOnAbilities = SpentOnAbilities, Gift = Gift };

        /// <summary>Costs without a purpose, such as "unless you pay {1}", never accept restricted mana.</summary>
        public bool Allows(ManaPurpose purpose) => purpose == null ? AllowsOtherCosts : _allows(purpose, _chosenType);

        /// <summary>For "this mana can't be spent to cast ...": it can still pay for "unless you pay {1}".</summary>
        internal bool AllowsOtherCosts { get; set; }

        internal bool Allows(ManaPurpose purpose, string chosenType) => _allows(purpose, chosenType);

        public static ManaRestriction ToCast(string type) =>
            new ManaRestriction($"only to cast {type.ToLowerInvariant()} spells", p => p.IsSpellOf(type));
    }

    /// <summary>
    /// What mana does for the spell that it pays for. It is not a limit: the mana can still pay for anything. What lets a player
    /// cast a card from somewhere can give the same.
    /// </summary>
    internal sealed class ManaGift
    {
        public Effects.CardFilter Spells { get; set; }
        public bool GivesHaste { get; set; }

        /// <summary>For "until end of turn".</summary>
        public bool IsOnlyThisTurn
        {
            get => Lasts == Duration.EndOfTurn;
            set => Lasts = value ? Duration.EndOfTurn : Duration.Permanent;
        }

        /// <summary>For how long the permanent has what it gets, counted from when it enters.</summary>
        public Duration Lasts { get; set; } = Duration.Permanent;

        /// <summary>Whose turn "until your next turn" is about. Null for the controller of the permanent.</summary>
        public int? PlayerId { get; set; }
        public bool CannotBeCountered { get; set; }

        /// <summary>The kind of counter that the permanent enters with, or null.</summary>
        public string Counter { get; set; }

        /// <summary>For "that artifact enters tapped".</summary>
        public bool EntersTapped { get; set; }

        /// <summary>For "If you do, it gains ...": what else the permanent gets, or null.</summary>
        public Cards.Modification Change { get; set; }

        /// <summary>For "it is a Vampire in addition to its other types": the spell gets the types of <see cref="Change"/> as well.</summary>
        public bool AlsoChangesSpell { get; set; }

        /// <summary>For Opal Palace: as many counters as the commander was cast from the command zone.</summary>
        public bool IsForEachCast { get; set; }

        public bool Fits(CardInstance spell, GameState state, int playerId) => Spells?.Matches(spell, new Effects.EffectContext(state, spell, playerId)) != false;
    }

    /// <summary>One unit of mana together with what the rules still need to know about where it came from.</summary>
    public readonly struct ManaUnit
    {
        public ManaUnit(ManaType type, bool isSnow = false, ManaRestriction restriction = null, bool isKept = false, bool isForCombat = false, bool isFromTreasure = false, CardInstance from = null)
        {
            From = from;
            FromZoneChanges = from?.ZoneChangeCount ?? 0;
            IsFromCreature = from?.IsCreature == true;
            IsFromArtifact = from?.Effective.HasType("Artifact") == true;
            IsFromTreasure = isFromTreasure;
            Type = type;
            IsSnow = isSnow;
            Restriction = restriction;
            IsHelp = false;
            IsKept = isKept;
            IsForCombat = isForCombat;
        }

        /// <summary>For convoke, improvise and delve. Colorless help only pays for generic mana.</summary>
        internal ManaUnit(ManaType type, bool isHelp) : this(type)
        {
            IsHelp = isHelp;
        }

        private ManaUnit(ManaUnit like, ManaType type, ManaRestriction restriction, bool isKept, bool isForCombat)
        {
            this = like;
            Type = type;
            Restriction = restriction;
            IsKept = isKept;
            IsForCombat = isForCombat;
        }

        /// <summary>Mana of another type that is the same in everything else.</summary>
        internal ManaUnit As(ManaType type) => new ManaUnit(this, type, Restriction, IsKept, IsForCombat);

        /// <summary>Mana from the same permanent, with what an effect says about it.</summary>
        internal ManaUnit As(ManaType type, ManaRestriction restriction, bool isKept) => new ManaUnit(this, type, restriction, isKept, IsForCombat);

        /// <summary>What it is after another card has kept it at the end of a step. From then on it lasts only as long as that card keeps it.</summary>
        internal ManaUnit AfterStep(ManaType type) => new ManaUnit(this, type, Restriction, false, false);

        public ManaType Type { get; }

        /// <summary>Produced by a snow permanent, so it can pay {S}.</summary>
        public bool IsSnow { get; }
        public ManaRestriction Restriction { get; }

        /// <summary>For cards that ask whether mana from a Treasure was spent.</summary>
        internal bool IsFromTreasure { get; }

        /// <summary>The permanent that produced it, if a mana ability did.</summary>
        internal CardInstance From { get; }

        /// <summary>The zone changes of that permanent then, because it can have left before the mana is spent.</summary>
        internal int FromZoneChanges { get; }

        /// <summary>Whether that was a creature when it did.</summary>
        internal bool IsFromCreature { get; }
        internal bool IsFromArtifact { get; }

        /// <summary>Not really mana: a creature that was tapped for convoke, or a card that was exiled for delve.</summary>
        internal bool IsHelp { get; }

        /// <summary>For "Until end of turn, you don't lose this mana as steps and phases end."</summary>
        internal bool IsKept { get; }

        /// <summary>For firebending: "This mana lasts until end of combat."</summary>
        internal bool IsForCombat { get; }

        /// <summary>For delve and improvise, which only pay for generic mana.</summary>
        internal bool IsOnlyGeneric => IsHelp && Type == ManaType.C;

        internal bool IsSameAs(ManaUnit other) =>
            IsHelp == other.IsHelp && IsOnlyGeneric == other.IsOnlyGeneric && Type == other.Type && IsSnow == other.IsSnow && IsKept == other.IsKept && IsForCombat == other.IsForCombat && IsFromTreasure == other.IsFromTreasure && Restriction?.Text == other.Restriction?.Text;
    }

    /// <summary>A player's unspent mana.</summary>
    public sealed class ManaPool
    {
        private readonly List<ManaUnit> _units = new List<ManaUnit>();

        public int this[ManaType type] => _units.Count(u => u.Type == type);
        public int Total => _units.Count;
        public IReadOnlyList<ManaUnit> Units => _units;

        internal void Add(ManaType type) => _units.Add(new ManaUnit(type));
        internal void Add(ManaUnit unit) => _units.Add(unit);
        internal void Clear() => _units.Clear();

        /// <summary>Mana is lost as each step ends, unless an effect keeps it until the turn does.</summary>
        /// <param name="isEndOfTurn">Whether the turn ends with it.</param>
        /// <param name="isEndOfCombat">Whether combat ends with it.</param>
        /// <param name="keep">What mana becomes that a permanent keeps from being lost, or null when it is lost.</param>
        internal void EndStep(bool isEndOfTurn, bool isEndOfCombat, Func<ManaType, ManaType?> keep)
        {
            for (var i = _units.Count - 1; i >= 0; i--)
            {
                var unit = _units[i];
                if (!isEndOfTurn && (unit.IsKept || (unit.IsForCombat && !isEndOfCombat))) continue;
                if (keep(unit.Type) is ManaType type) _units[i] = unit.AfterStep(type);
                else _units.RemoveAt(i);
            }
        }

        internal void Spend(IEnumerable<ManaUnit> mana)
        {
            // Mana from the same permanent first, because what it does afterwards comes from there.
            var left = mana.ToList();
            TakeOut(left, (a, b) => a.IsSameAs(b) && a.From == b.From);
            TakeOut(left, (a, b) => a.IsSameAs(b));
            if (left.Count > 0) throw new InvalidOperationException("There is not so much mana.");
        }

        /// <summary>Takes the same mana out of the pool and out of what is left to spend. This stays quick for thousands of mana.</summary>
        private void TakeOut(List<ManaUnit> left, Func<ManaUnit, ManaUnit, bool> isSame)
        {
            var kinds = new List<(ManaUnit Unit, int Count)>();
            foreach (var unit in left)
            {
                var kind = kinds.FindIndex(k => isSame(k.Unit, unit));
                if (kind < 0) kinds.Add((unit, 1));
                else kinds[kind] = (kinds[kind].Unit, kinds[kind].Count + 1);
            }
            var found = kinds.Select(k => 0).ToList();
            _units.RemoveAll(unit =>
            {
                var kind = kinds.FindIndex(k => isSame(k.Unit, unit));
                if (kind < 0 || found[kind] == kinds[kind].Count) return false;
                found[kind]++;
                return true;
            });
            left.RemoveAll(unit => found[kinds.FindIndex(k => isSame(k.Unit, unit))]-- > 0);
        }

        /// <summary>Whether all of this mana is there at the same time.</summary>
        internal bool Contains(IReadOnlyCollection<ManaUnit> mana) => mana.All(unit => _units.Count(u => u.IsSameAs(unit)) >= mana.Count(u => u.IsSameAs(unit)));

        public override string ToString()
        {
            var free = ManaCost.Format(_units.Where(u => u.Restriction == null).Select(u => u.Type).OrderBy(t => t));
            var limited = _units.Where(u => u.Restriction != null).GroupBy(u => u.Restriction.Text)
                .Select(g => $"{ManaCost.Format(g.Select(u => u.Type).OrderBy(t => t))} {g.Key}");
            return string.Join(", ", new[] { free }.Concat(limited).Where(t => t.Length > 0));
        }
    }

    /// <summary>The decisions and circumstances that change what a mana cost comes to.</summary>
    public sealed class PaymentTerms
    {
        /// <summary>Added to the generic part, for example commander tax. Negative for cost reductions.</summary>
        public int ExtraGeneric { get; set; }

        /// <summary>The value chosen for {X}.</summary>
        public int X { get; set; }

        /// <summary>How many Phyrexian symbols are paid with 2 life each instead of mana.</summary>
        public int PhyrexianPaidWithLife { get; set; }
        public ManaPurpose Purpose { get; set; }

        /// <summary>For "Spend only mana of the chosen color": the only color that pays, or null.</summary>
        internal ManaType? OnlyColor { get; set; }

        /// <summary>For cards that count the {S} spent on them. Otherwise snow mana is saved for costs that need it.</summary>
        internal bool PrefersSnow { get; set; }

        /// <summary>The mana that a spell does more for when it is spent on it. See <see cref="Cards.CardBehavior.ManaWishes"/>.</summary>
        internal IReadOnlyList<IReadOnlyList<ManaType>> Wishes { get; set; } = Array.Empty<IReadOnlyList<ManaType>>();

        /// <summary>How many of the wishes this payment fulfills.</summary>
        internal int CountGranted(IReadOnlyCollection<ManaUnit> payment) => Wishes.Count(wish => wish.GroupBy(type => type).All(g => payment.Count(u => !u.IsHelp && u.Type == g.Key) >= g.Count()));

        internal bool Accepts(ManaUnit unit) => (OnlyColor == null || unit.Type == OnlyColor) && (unit.Restriction == null || unit.Restriction.Allows(Purpose));

        /// <summary>The same with less generic mana, because another player pays for that.</summary>
        internal PaymentTerms WithLess(int generic)
        {
            var terms = (PaymentTerms)MemberwiseClone();
            terms.ExtraGeneric -= generic;
            return terms;
        }
    }

    /// <summary>What mana may pay for besides itself, as cards say it. Each of them allows all that the ones before it do.</summary>
    public enum ManaUse
    {
        AsItIs,

        /// <summary>"You may spend colorless mana as though it were mana of any color."</summary>
        ColorlessAsAnyColor,

        /// <summary>"You may spend mana as though it were mana of any color."</summary>
        AnyColor,

        /// <summary>"Mana of any type can be spent." Colorless is a type and not a color, so only this pays for {C} as well.</summary>
        AnyType
    }

    /// <summary>A mana cost such as "{X}{2}{G}{W/U}{B/P}{S}".</summary>
    /// <remarks>A cost with a symbol the engine does not know is not supported and can never be paid.</remarks>
    public sealed class ManaCost
    {
        public const int LifePerPhyrexianSymbol = 2;

        private static readonly Regex SymbolText = new Regex(@"\{([^}]*)\}", RegexOptions.CultureInvariant);

        private readonly List<Symbol> _symbols = new List<Symbol>();

        private ManaCost(string text)
        {
            Text = text;
            foreach (Match match in SymbolText.Matches(text)) IsSupported &= TryAdd(match.Groups[1].Value);
            // Symbols with the fewest ways to pay go first, which keeps the search in TryPay short.
            _symbols.Sort((a, b) => a.Types.Count.CompareTo(b.Types.Count));
        }

        public string Text { get; }
        public int Generic { get; private set; }

        /// <summary>Everything but the generic part and {X}. Those with the fewest ways to pay come first.</summary>
        internal IReadOnlyList<Symbol> Symbols => _symbols;

        /// <summary>How many {X} symbols the cost has.</summary>
        public int XCount { get; private set; }

        /// <summary>
        /// Written {X-4}: that much less is paid for {X}, which is generic mana as well (107.4b). For the miracle cost of The Meathook
        /// Massacre when it is "its mana cost reduced by {4}".
        /// </summary>
        public int LessForX { get; private set; }

        /// <summary>The generic mana that this cost asks for with a value of X.</summary>
        internal int FindGeneric(int x) => Generic + Math.Max(0, x * XCount - LessForX);

        /// <summary>How many symbols can be paid with this mana, as devotion counts them.</summary>
        internal int CountSymbols(ManaType type) => _symbols.Count(s => s.Types.Contains(type));

        /// <summary>A symbol with two colors is one colored symbol, and so are {2/W} and {W/P} (107.4e, 107.4f).</summary>
        internal int ColoredCount => _symbols.Count(s => s.Types.Any(t => t != ManaType.C));

        public int PhyrexianCount => _symbols.Count(s => s.IsPhyrexian);
        public bool IsSupported { get; private set; } = true;

        /// <summary>The mana value with X counted as 0.</summary>
        public int ManaValue => Generic + _symbols.Sum(s => Math.Max(1, s.GenericAlternative));

        public IEnumerable<ManaType> Colors => _symbols.SelectMany(s => s.Types).Where(t => t != ManaType.C).Distinct();

        /// <summary>Returns null for an empty text: a card without a mana cost cannot be cast by paying one.</summary>
        public static ManaCost Parse(string text) => string.IsNullOrWhiteSpace(text) ? null : new ManaCost(text);

        private static readonly string[] ColorNames = { "White", "Blue", "Black", "Red", "Green" };

        /// <summary>"White" to W, for colors that a player has chosen or that a text names.</summary>
        internal static bool TryParseColor(string name, out ManaType color)
        {
            var index = Array.FindIndex(ColorNames, c => c.Equals(name, StringComparison.OrdinalIgnoreCase));
            color = (ManaType)Math.Max(0, index);
            return index >= 0;
        }

        public static string Format(IEnumerable<ManaType> mana) => string.Concat(mana.Select(m => "{" + m + "}"));

        /// <summary>The same cost, with more kinds of mana that can pay for its symbols.</summary>
        /// <param name="use">What all mana can be spent as.</param>
        /// <param name="asAnyColor">For "you may spend blue mana as though it were mana of any color": the colors that this is said of.</param>
        internal ManaCost PaidWith(ManaUse use, IReadOnlyCollection<ManaType> asAnyColor)
        {
            if (use == ManaUse.AsItIs && asAnyColor.Count == 0) return this;
            var cost = new ManaCost(Text);
            // Only "mana of any type" can also pay for {C}. Snow stays snow.
            foreach (var symbol in cost._symbols.Where(s => s.Types.Any(t => t != ManaType.C) || (use == ManaUse.AnyType && !s.IsSnow)))
            {
                var more = use == ManaUse.AsItIs ? Array.Empty<ManaType>() : use == ManaUse.ColorlessAsAnyColor ? new[] { ManaType.C } : (ManaType[])Enum.GetValues(typeof(ManaType));
                symbol.Types.AddRange(more.Concat(asAnyColor).Except(symbol.Types).ToList());
            }
            return cost;
        }

        /// <summary>For "For each {B} in a cost, you may pay 2 life rather than pay that mana."</summary>
        internal ManaCost WithPhyrexianBlack() => new ManaCost(SymbolText.Replace(Text, m => IsFor(m.Groups[1].Value, "B") ? $"{{{m.Groups[1].Value}/P}}" : m.Value));

        /// <summary>Lets 2 life be paid for one symbol of a color, such as "{G}".</summary>
        internal ManaCost WithOnePhyrexian(string symbol)
        {
            var found = SymbolText.Matches(Text).Cast<Match>().Where(m => IsFor(m.Groups[1].Value, symbol.Trim('{', '}'))).OrderBy(m => m.Length).FirstOrDefault();
            return found == null ? this : new ManaCost($"{Text.Substring(0, found.Index)}{{{found.Groups[1].Value}/P}}{Text.Substring(found.Index + found.Length)}");
        }

        /// <summary>
        /// Whether a symbol asks for this color. {B/R} and {2/B} do too, because the player chooses one half of them before anything else
        /// is decided about the cost (601.2b). Those that can already be paid with life do not.
        /// </summary>
        private static bool IsFor(string symbol, string color) => symbol.Split('/') is var parts && parts.Contains(color) && !parts.Contains("P");

        public ManaCost Plus(ManaCost other) => other == null ? this : new ManaCost(Text + other.Text);

        /// <summary>For players who read what several costs are together: with one number for all generic mana, such as "{X}{2}{R}{R}" for "{X}{R}{R}{1}{1}".</summary>
        internal string Total
        {
            get
            {
                var symbols = SymbolText.Matches(Text).Cast<Match>().Select(m => m.Groups[1].Value).Where(s => !int.TryParse(s, out _)).ToList();
                var generic = Generic > 0 || symbols.Count == 0 ? new[] { Generic.ToString() } : Array.Empty<string>();
                return string.Concat(symbols.Where(IsX).Concat(generic).Concat(symbols.Where(s => !IsX(s))).Select(s => "{" + s + "}"));
            }
        }

        /// <summary>
        /// Takes a reduction off this cost. Colored mana that the cost does not contain reduces the generic part
        /// instead (118.7b, 118.7c), and nothing goes below zero.
        /// </summary>
        public ManaCost Minus(ManaCost reduction)
        {
            var symbols = FindSymbolsWithout(reduction, out var left);
            var generic = Generic - reduction.Generic - left;
            var x = symbols.FindIndex(IsX);
            if (generic < 0 && x >= 0) symbols[x] = $"X-{-generic + (symbols[x].Length > 1 ? int.Parse(symbols[x].Substring(2)) : 0)}";
            return Create(generic, symbols);
        }

        /// <summary>Takes only the colored mana of a reduction off this cost.</summary>
        /// <param name="reduction">What to take off.</param>
        /// <param name="left">How much of it this cost does not have. That counts as generic mana, unless "this effect reduces only the amount of colored mana you pay".</param>
        internal ManaCost MinusColored(ManaCost reduction, out int left) => Create(Generic, FindSymbolsWithout(reduction, out left));

        private static ManaCost Create(int generic, List<string> symbols) =>
            new ManaCost((generic > 0 || symbols.Count == 0 ? "{" + Math.Max(0, generic) + "}" : "") + string.Concat(symbols.Select(s => "{" + s + "}")));

        /// <summary>
        /// The symbols that are left of this cost. One such as {W/U} or {2/W} is taken off by any of its colors, because the player chooses
        /// that half before the cost is reduced (601.2b). One half of a hybrid symbol of the reduction is chosen as well (118.7e). They are
        /// shared out so that as many as possible are taken off.
        /// </summary>
        private List<string> FindSymbolsWithout(ManaCost reduction, out int left)
        {
            var symbols = SymbolText.Matches(Text).Cast<Match>().Select(m => m.Groups[1].Value).Where(s => !int.TryParse(s, out _)).ToList();
            // Snow in a reduction is just generic mana (118.7g).
            var colors = reduction._symbols.Where(s => s.IsSnow || s.Types.Count != 1 || !symbols.Remove(s.Types[0].ToString())).ToList();
            // A symbol with two halves is easier to pay, so it is only taken off when no other one fits.
            var order = Enumerable.Range(0, symbols.Count).OrderBy(i => symbols[i].IndexOf('/') >= 0).ToList();
            // Which color takes which symbol off. A color that finds none makes another one look for a different symbol.
            var taken = new Dictionary<int, int>();
            bool Take(int color, HashSet<int> tried)
            {
                if (colors[color].IsSnow) return false;
                foreach (var i in order)
                {
                    if (!symbols[i].Split('/').Any(half => colors[color].Types.Any(t => t.ToString() == half)) || !tried.Add(i) || (taken.TryGetValue(i, out var other) && !Take(other, tried))) continue;
                    taken[i] = color;
                    return true;
                }
                return false;
            }
            left = Enumerable.Range(0, colors.Count).Where(i => !Take(i, new HashSet<int>())).Sum(i => Math.Max(1, colors[i].GenericAlternative));
            return symbols.Where((_, i) => !taken.ContainsKey(i)).ToList();
        }

        /// <summary>
        /// The mana to pay with everything that changes it, such as "{5}{R}" for {8}{R} that costs {3} less. A Phyrexian symbol is either left out, because life is
        /// paid for it, or an ordinary one.
        /// </summary>
        internal string Describe(PaymentTerms terms)
        {
            var (symbols, paidWithLife) = (new List<string>(), terms.PhyrexianPaidWithLife);
            foreach (var symbol in SymbolText.Matches(Text).Cast<Match>().Select(m => m.Groups[1].Value).Where(s => !int.TryParse(s, out _) && !IsX(s)))
            {
                var isPhyrexian = symbol.EndsWith("/P", StringComparison.OrdinalIgnoreCase);
                if (isPhyrexian && paidWithLife-- > 0) continue;
                symbols.Add(isPhyrexian ? symbol.Substring(0, symbol.Length - 2) : symbol);
            }
            return Create(FindGeneric(terms).Generic, symbols).Text;
        }

        /// <summary>Works out which mana to spend.</summary>
        /// <param name="pool">The mana that is available.</param>
        /// <param name="extraGeneric">Added to the cost, for example commander tax.</param>
        /// <param name="payment">The mana to spend, or null when the pool cannot pay.</param>
        public bool TryPay(ManaPool pool, int extraGeneric, out List<ManaUnit> payment) =>
            TryPay(pool, new PaymentTerms { ExtraGeneric = extraGeneric }, out payment);

        /// <inheritdoc cref="TryPay(ManaPool, int, out List{ManaUnit})"/>
        public bool TryPay(ManaPool pool, PaymentTerms terms, out List<ManaUnit> payment)
        {
            payment = null;
            if (!IsSupported || terms.PhyrexianPaidWithLife > PhyrexianCount) return false;
            var usable = pool.Units.Where(terms.Accepts).ToList();
            if (usable.Count < CountLeast(terms)) return false;
            var (generic, less) = FindGeneric(terms);

            var spent = new List<ManaUnit>();
            if (!Pay(0, Pile.Sort(usable, terms.PrefersSnow), generic, less, terms.PhyrexianPaidWithLife, spent, terms.PrefersSnow)) return false;
            payment = spent;
            return true;
        }

        /// <summary>
        /// The generic mana to pay, and what is left of a reduction when that is nothing. The rest still counts for symbols such as {2/W} that
        /// are paid with generic mana. (601.2b, 601.2f)
        /// </summary>
        internal (int Generic, int Less) FindGeneric(PaymentTerms terms)
        {
            var generic = FindGeneric(terms.X) + terms.ExtraGeneric;
            return (Math.Max(0, generic), Math.Max(0, -generic));
        }

        /// <summary>So much mana it takes at least.</summary>
        internal int CountLeast(PaymentTerms terms)
        {
            var (generic, less) = FindGeneric(terms);
            return generic + _symbols.Count(s => less == 0 || s.GenericAlternative == 0) - terms.PhyrexianPaidWithLife;
        }

        /// <summary>Whether this mana pays for a part of the cost that the pool does not pay for. With {W} in the pool, {G} is of use for {1}{G}, but {B} is not.</summary>
        internal bool IsServedBy(ManaUnit unit, IReadOnlyList<ManaUnit> pool, PaymentTerms terms) =>
            terms.Accepts(unit) && CountPaid(pool.Append(unit), terms) > CountPaid(pool, terms);

        /// <summary>How much of the cost can be paid with this mana. {2/W} counts as two generic mana here, because anything can help to pay for it.</summary>
        private int CountPaid(IEnumerable<ManaUnit> mana, PaymentTerms terms)
        {
            var symbols = _symbols.Where(s => s.GenericAlternative == 0).ToList();
            var generic = FindGeneric(terms).Generic + _symbols.Sum(s => s.GenericAlternative);
            var payers = new ManaUnit?[symbols.Count];
            // What pays for a symbol already can move to another one, so that as many as possible are paid.
            bool PaysSymbol(ManaUnit unit, bool[] tried)
            {
                for (var i = 0; i < payers.Length; i++)
                {
                    if (tried[i] || !symbols[i].Accepts(unit)) continue;
                    tried[i] = true;
                    if (payers[i] is ManaUnit other && !PaysSymbol(other, tried)) continue;
                    payers[i] = unit;
                    return true;
                }
                return false;
            }
            bool PaysGeneric(ManaUnit unit) => unit.Restriction?.IsNotForGeneric != true;
            var rest = mana.Where(terms.Accepts).OrderBy(PaysGeneric).Count(unit => !PaysSymbol(unit, new bool[payers.Length]) && PaysGeneric(unit));
            return Math.Min(symbols.Count + generic - terms.PhyrexianPaidWithLife, payers.Count(p => p != null) + Math.Min(generic, rest));
        }

        private bool Pay(int index, List<Pile> piles, int generic, int less, int lifeLeft, List<ManaUnit> payment, bool prefersSnow)
        {
            if (index == _symbols.Count) return lifeLeft == 0 && PayGeneric(piles, generic, payment, prefersSnow);

            var symbol = _symbols[index];
            foreach (var pile in piles)
            {
                if (pile.Count == 0 || !symbol.Accepts(pile.Unit)) continue;
                pile.Count--;
                payment.Add(pile.Unit);
                if (Pay(index + 1, piles, generic, less, lifeLeft, payment, prefersSnow)) return true;
                payment.RemoveAt(payment.Count - 1);
                pile.Count++;
            }
            if (symbol.IsPhyrexian && lifeLeft > 0 && Pay(index + 1, piles, generic, less, lifeLeft - 1, payment, prefersSnow)) return true;
            var alternative = symbol.GenericAlternative;
            return alternative > 0 && Pay(index + 1, piles, generic + Math.Max(0, alternative - less), Math.Max(0, less - alternative), lifeLeft, payment, prefersSnow);
        }

        /// <summary>Spends restricted mana first, then colorless mana, and then whichever color there is most of.</summary>
        private static bool PayGeneric(List<Pile> piles, int generic, List<ManaUnit> payment, bool prefersSnow)
        {
            piles = piles.Where(p => p.Unit.Restriction?.IsNotForGeneric != true).ToList();
            if (piles.Sum(p => p.Count) < generic) return false;
            var left = piles.ToDictionary(p => p, p => p.Count);
            while (generic > 0)
            {
                var pile = piles.Where(p => left[p] > 0).OrderByDescending(p => p.GetRank(prefersSnow)).ThenByDescending(p => left[p]).First();
                // All that this pile pays before it is another one's turn, so that thousands of mana are paid quickly.
                var next = piles.Where(p => p != pile && p.GetRank(prefersSnow) == pile.GetRank(prefersSnow)).Select(p => left[p]).DefaultIfEmpty(0).Max();
                var count = Math.Min(generic, Math.Max(1, left[pile] - next));
                left[pile] -= count;
                generic -= count;
                payment.AddRange(Enumerable.Repeat(pile.Unit, count));
            }
            return true;
        }

        /// <summary>"X", or "X-4" for one that costs less.</summary>
        private static bool IsX(string symbol) => symbol == "X" || (symbol.StartsWith("X-", StringComparison.Ordinal) && int.TryParse(symbol.Substring(2), out _));

        private bool TryAdd(string text)
        {
            if (IsX(text))
            {
                XCount++;
                if (text.Length > 1) LessForX += int.Parse(text.Substring(2));
                return true;
            }
            if (int.TryParse(text, out var number))
            {
                Generic += number;
                return true;
            }

            var symbol = new Symbol { IsSnow = text == "S" };
            foreach (var part in symbol.IsSnow ? Array.Empty<string>() : text.Split('/'))
            {
                if (TryParseType(part, out var type)) symbol.Types.Add(type);
                else if (int.TryParse(part, out var alternative)) symbol.GenericAlternative = alternative;
                else if (part == "P") symbol.IsPhyrexian = true;
                else return false;
            }
            _symbols.Add(symbol);
            return symbol.IsSnow || symbol.Types.Count > 0;
        }

        internal static bool TryParseType(string text, out ManaType type)
        {
            type = default;
            var index = text.Length == 1 ? "WUBRGC".IndexOf(text[0]) : -1;
            if (index < 0) return false;
            type = (ManaType)index;
            return true;
        }

        public override string ToString() => Text;

        internal sealed class Symbol
        {
            public readonly List<ManaType> Types = new List<ManaType>();
            /// <summary>For symbols such as {2/W}: how much generic mana pays for it instead.</summary>
            public int GenericAlternative;
            public bool IsPhyrexian;
            public bool IsSnow;

            public bool Accepts(ManaUnit unit) => !unit.IsOnlyGeneric && (IsSnow ? unit.IsSnow : Types.Contains(unit.Type));

            /// <summary>Whether everything that pays for one of them pays for the other.</summary>
            public bool IsLike(Symbol other) => IsSnow == other.IsSnow && IsPhyrexian == other.IsPhyrexian && GenericAlternative == other.GenericAlternative && Types.SequenceEqual(other.Types);
        }

        /// <summary>Interchangeable units of mana, so that the search does not try each one separately.</summary>
        private sealed class Pile
        {
            public ManaUnit Unit;
            public int Count;

            /// <summary>The higher, the sooner it pays for generic mana.</summary>
            public int GetRank(bool prefersSnow) => (Unit.IsHelp ? 16 : 0) + (Unit.Restriction != null ? 8 : 0) + (prefersSnow && Unit.IsSnow ? 4 : 0)
                + (Unit.Type == ManaType.C ? 2 : 0) + (Unit.IsSnow ? 0 : 1);

            /// <summary>Restricted mana comes first, because it is the hardest to use up later, and snow mana last, unless the card counts it.</summary>
            public static List<Pile> Sort(IEnumerable<ManaUnit> units, bool prefersSnow)
            {
                var piles = new List<Pile>();
                foreach (var unit in units)
                {
                    var pile = piles.Find(p => p.Unit.IsSameAs(unit));
                    if (pile == null) piles.Add(pile = new Pile { Unit = unit });
                    pile.Count++;
                }
                return piles.OrderByDescending(p => p.Unit.IsHelp).ThenByDescending(p => p.Unit.Restriction != null).ThenBy(p => p.Unit.IsSnow != prefersSnow).ToList();
            }
        }
    }

    /// <summary>What is chosen while a mana ability is used.</summary>
    internal sealed class ManaChoices
    {
        public ManaChoices(IReadOnlyList<ManaUnit> price, int paidWithLife, IReadOnlyList<ManaType> types)
        {
            Price = price;
            PaidWithLife = paidWithLife;
            Types = types;
        }

        /// <summary>The mana that pays for it.</summary>
        public IReadOnlyList<ManaUnit> Price { get; }

        /// <summary>For how many symbols of its price life is paid instead, as with K'rrik, Son of Yawgmoth.</summary>
        public int PaidWithLife { get; }

        /// <summary>
        /// The types of the mana that can be of several, in order: first what the ability makes in any combination, and then what other
        /// cards add to it.
        /// </summary>
        public IReadOnlyList<ManaType> Types { get; }
    }

    /// <summary>One thing a mana ability can produce. A choice of colors gives one option per color.</summary>
    public sealed class ManaOption
    {
        internal ManaOption(params ManaType[] produces)
        {
            Produces = produces;
        }

        /// <summary>Every way to pick that many types, regardless of order.</summary>
        internal static IEnumerable<ManaType[]> FindCombinations(IReadOnlyList<ManaType> types, int count, int start = 0)
        {
            if (count == 0) return new[] { Array.Empty<ManaType>() };
            return Enumerable.Range(start, types.Count - start).SelectMany(i => FindCombinations(types, count - 1, i).Select(rest => new[] { types[i] }.Concat(rest).ToArray()));
        }

        /// <summary>What it adds, or what it adds per unit of <see cref="CountOf"/>.</summary>
        public IReadOnlyList<ManaType> Produces { get; }

        /// <summary>Mana to pay besides tapping, as on Signets, or null.</summary>
        public ManaCost Cost { get; internal set; }

        /// <summary>It comes from a basic land type (305.6), so a card that is no land any more does not have it.</summary>
        internal bool IsOfLandType { get; set; }

        /// <summary>False for "Sacrifice this creature: Add {C}."</summary>
        public bool TapsSource { get; internal set; } = true;

        /// <summary>As on Ancient Tomb and the "pain lands".</summary>
        public int DamageToController { get; internal set; }
        public int LifeCost { get; internal set; }

        /// <summary>As on Treasure tokens.</summary>
        public bool SacrificesSource { get; internal set; }

        /// <summary>For "Sacrifice a creature: Add {C}{C}." The player picks one.</summary>
        public Effects.CardFilter Sacrifice { get; internal set; }

        /// <summary>For "Sacrifice a land: Add one mana of any type the sacrificed land could produce." Without <see cref="Produces"/> it is for lands that could produce nothing.</summary>
        internal bool IsOfSacrificed { get; set; }

        /// <summary>Only for colors in the commander's color identity, as on Command Tower.</summary>
        public bool NeedsCommanderColor { get; internal set; }

        /// <summary>Only for colors that a land of an opponent could produce, as on Fellwar Stone.</summary>
        public bool NeedsOpponentLandColor { get; internal set; }
        public ManaRestriction Restriction { get; internal set; }

        /// <summary>For lands and "any color that a land you control could produce", as on Reflecting Pool.</summary>
        public bool NeedsOwnLandColor { get; internal set; }

        /// <summary>Together with <see cref="NeedsOwnLandColor"/>, for "that a basic land you control could produce".</summary>
        internal Effects.CardFilter OwnLands { get; set; }

        /// <summary>
        /// What else it costs, such as discarding a card or tapping another permanent. The player has to use these
        /// themselves, because the game does not decide what to give up.
        /// </summary>
        internal Cards.Cost Extra { get; set; }

        /// <summary>For "You gain 2 life." after the mana.</summary>
        internal int LifeGain { get; set; }

        /// <summary>For "Put a counter on this artifact" and "Draw a card" after the mana. It happens right away, without the stack.</summary>
        internal Effects.Effect After { get; set; }

        /// <summary>It does more than make mana, so the automatic payment uses other cards first.</summary>
        internal bool DoesMore { get; set; }

        /// <summary>For "A player of your choice adds {C}": this one is for another player, who is chosen while it is used.</summary>
        internal bool IsForAnother { get; set; }

        /// <summary>The same for another player.</summary>
        internal ManaOption ForAnother()
        {
            var copy = (ManaOption)MemberwiseClone();
            copy.IsForAnother = true;
            return copy;
        }

        /// <summary>For "Activate only once each turn": the ability, which may have an option for each color. Null without a limit.</summary>
        internal string OnceFor { get; set; }

        /// <summary>The same with that limit.</summary>
        internal ManaOption OnlyOnce(string limit)
        {
            var copy = (ManaOption)MemberwiseClone();
            copy.OnceFor = limit;
            return copy;
        }

        /// <summary>The same for more life.</summary>
        internal ManaOption ForMoreLife(int life)
        {
            var copy = (ManaOption)MemberwiseClone();
            copy.LifeCost += life;
            return copy;
        }

        /// <summary>For "If there are no depletion counters on this land, sacrifice it." after the mana: which counters.</summary>
        internal string SacrificedWithout { get; set; }

        /// <summary>For "one mana of each color among permanents you control": what it makes now instead of <see cref="Produces"/>.</summary>
        internal Func<Effects.EffectContext, IReadOnlyList<ManaType>> ProducesNow { get; set; }

        /// <summary>For "X mana in any combination of colors". The player chooses each of them, from these.</summary>
        internal IReadOnlyList<ManaType> AnyCombinationOf { get; set; }

        /// <summary>Where the card has to be. "Exile this card from your hand: Add {R}."</summary>
        internal Models.ZoneType Zone { get; set; } = Models.ZoneType.Battlefield;

        /// <summary>For delve, convoke and improvise: not a mana ability, but something that helps to pay for one spell.</summary>
        internal string Help { get; set; }

        /// <summary>The card is tapped or sacrificed for it, or exiled for delve. Without that it can do the same again, or something else as well.</summary>
        internal bool TakesCard => TapsSource || SacrificesSource || Help != null;

        /// <summary>What the automatic payment has decided. Null when the player uses the ability, who is asked then.</summary>
        internal ManaChoices Choices { get; private set; }

        internal ManaOption With(ManaChoices choices)
        {
            var copy = (ManaOption)MemberwiseClone();
            copy.Choices = choices;
            return copy;
        }

        /// <summary>For "Add {G} for each creature you control". Null means once.</summary>
        internal Effects.Amount CountOf { get; set; }

        /// <summary>For "Activate only if ...". Null means always.</summary>
        internal Effects.Condition Condition { get; set; }

        /// <summary>Whether what it makes, or whether it can be used, depends on what is in the game.</summary>
        internal bool DependsOnGame => CountOf != null || ProducesNow != null || Condition != null;

        /// <summary>The condition is about the color, as in "of any color among legendary permanents you control".</summary>
        internal bool IsColorCondition { get; set; }
    }
}

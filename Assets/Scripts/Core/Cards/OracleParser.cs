using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>
    /// Turns rules text into a <see cref="CardBehavior"/>. It knows a limited set of standard wordings and is
    /// strict about them: a line of text works completely or not at all, and every line that was not understood is
    /// kept in <see cref="CardBehavior.UnimplementedLines"/>.
    /// </summary>
    /// <remarks>
    /// One parser handles one face. The sentence patterns are in tables in the other parts of this class, so that
    /// a new wording is usually one more line in one of them.
    /// </remarks>
    internal sealed partial class OracleParser
    {
        private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
        private const int KeptPatterns = 3000;

        private static readonly Regex Reminder = new Regex(@"\s*\([^)]*\)", Options);
        private static readonly Regex ThisCard = new Regex(
            @"\bthis (?:creature|land|artifact|enchantment|aura|equipment|permanent|spell|card|saga|token|planeswalker|vehicle|siege|battle|class|spacecraft|case|emblem|room|mount|artifact creature|enchantment creature)\b", Options);

        // Words in front of an ability that mean nothing by themselves: ability words such as "Landfall", and the names that newer
        // cards give their abilities. Those that do mean something are left in, so that a line is not understood without them.
        private static readonly Regex AbilityWord = new Regex(@"^(?!Solved|To solve|Max speed|Boast|Exhaust|Power-up|Visit|Companion|Forecast|Prototype|Suspend|Choose|When|At |If |Each |Target|" +
            @"[IVX]+(?:, [IVX]+)* |[^—]*(?:faces a villainous choice|choose ))[A-Z][^—""•|{}:\n]{1,60}? — ", RegexOptions.CultureInvariant);

        // Below such a line, abilities only count once the permanent has reached that level.
        private static readonly Regex LevelLine = new Regex(@"^(?:LEVEL \d|\{.+\}: Level \d|\d+\+ \||STATION)", RegexOptions.CultureInvariant);
        private static readonly Regex ChapterLine = new Regex(@"^(?<numbers>[IV]+(?:, [IV]+)*) — (?<text>.+)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);
        private static readonly Regex LoyaltyLine = new Regex(@"^(?<cost>\+\d+|-\d+|-X|0): (?<text>.+)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);
        private static readonly Regex ActivatedLine = new Regex(@"^(?<cost>[^:""\n]+): (?<text>.+)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);

        private readonly string _name;
        private readonly string _typeLine;
        private readonly bool _isSpell;
        private bool _hasX;
        private bool _choosesColor;

        /// <summary>Whether the card chooses a creature type or card type as it enters, and not a color.</summary>
        private bool ChoosesType => _behavior.ChoosesTypeFrom != null && !_choosesColor && !_choosesTwoColors && !_choosesName;
        private readonly CardBehavior _behavior = new CardBehavior();
        private readonly List<Mode> _spellModes = new List<Mode>();
        private Scope _scope = new Scope();
        private bool _isBelowLevelLine;

        // What ParseModes found out about how many modes can be chosen, besides the numbers.
        private Condition _moreModesIf;
        private bool _needsMoreModes;
        private bool _onlyNewModes;
        private bool _onlyNewModesForGood;
        private bool _hasOwnPlayers;
        private bool _mayChooseNoMode;
        private bool _choosesAtRandom;
        private Condition _choosesItselfIf;
        private bool _opponentChooses;

        /// <summary>Gives an ability what <see cref="ParseModes"/> has found out about the choice of its modes.</summary>
        private T WithModes<T>(T ability, int minimum, int maximum) where T : Ability
        {
            (ability.MinimumModes, ability.MaximumModes, ability.MoreModesIf, ability.NeedsMoreModes) = (minimum, maximum, _moreModesIf, _needsMoreModes);
            (ability.OnlyNewModes, ability.OnlyNewModesForGood, ability.HasOwnPlayerForEachMode, ability.MayChooseNoMode) = (_onlyNewModes, _onlyNewModesForGood, _hasOwnPlayers, _mayChooseNoMode);
            (ability.ChoosesAtRandom, ability.ChoosesItselfIf, ability.OpponentChoosesModes) = (_choosesAtRandom, _choosesItselfIf, _opponentChooses);
            return ability;
        }

        private OracleParser(string name, string manaCost, string typeLine)
        {
            _name = name;
            _typeLine = typeLine;
            _isSpell = typeLine.Contains("Instant") || typeLine.Contains("Sorcery");
            _hasX = manaCost.Contains("{X}");
        }

        /// <summary>What sentences refer to with "it", "that player" and so on. Each ability starts with a new one.</summary>
        private sealed class Scope
        {
            public List<TargetSpec> Targets = new List<TargetSpec>();

            /// <summary>Things to do before the current effect, such as choosing a card.</summary>
            /// <summary>What players have just voted for, such as "time" and "money".</summary>
            public string[] Votes = new string[0];

            /// <summary>Whether players have voted for players.</summary>
            public bool IsVoteForPlayer;
            public List<Effect> Before = new List<Effect>();
            public CardSet This = CardSet.Source;

            /// <summary>The extra turn that has just been created, for what the next sentences say about "that turn".</summary>
            public AddExtraTurn ExtraTurn;

            /// <summary>What "it" means: the card that was mentioned last.</summary>
            public CardSet It;

            /// <summary>After "when you do": "that many" is what was just done, and is known when targets are chosen.</summary>
            public bool IsAfterDoing;

            /// <summary>What "that creature" means: the same, but never the card itself after "put a counter on ~".</summary>
            public CardSet That;

            /// <summary>What "the sacrificed creature" means, if something is sacrificed before.</summary>
            public CardSet Sacrificed;
            public PlayerSet ThatPlayer;

            /// <summary>Who the last sentence was about, for "... and loses 2 life".</summary>
            public PlayerSet Subject = PlayerSet.You;
            public Amount ThatMuch;

            /// <summary>Who has just discarded cards, for "then draws that many".</summary>
            public PlayerSet DiscardedBy;

            /// <summary>How many cards were discarded at once, when the ability triggered on that.</summary>
            public Amount DiscardedTogether;

            /// <summary>For "where X is ...".</summary>
            public Amount X;
            public bool UsesX;

            /// <summary>The cost of the ability has the X.</summary>
            public bool IsXInCost;

            /// <summary>Targets depend on this X, so it has to be something that is known when they are chosen.</summary>
            public bool TargetsNeedX;

            /// <summary>A die was rolled, so that "the result" means something.</summary>
            public bool HasRolled;

            /// <summary>Cards were milled, so that "those cards" can be them.</summary>
            public bool HasMilled;

            /// <summary>The last "mill", which remembers its cards when a later sentence is about them, and what "it" was before that.</summary>
            public (Mill Mill, CardSet Before) Milled;

            /// <summary>The player tapped any number of permanents, so that "tapped this way" means something.</summary>
            public bool HasTappedSome;

            /// <summary>Players did something, or could not, one by one, so that "each opponent who didn't" means something.</summary>
            public bool EachActed;

            /// <summary>"It's still a land" follows.</summary>
            public bool StaysWhatItWas;

            /// <summary>Makes more of the last token, for "create five of those tokens instead".</summary>
            public Func<Amount, Effect> ThoseTokens;

            /// <summary>For "for each ...".</summary>
            public Amount Factor;
            public bool UsesFactor;

            /// <summary>An effect asks for a creature type, which "that type" and "the chosen type" then mean.</summary>
            public bool ChoosesType;

            /// <summary>An effect asks for the name of a card, which "that name" then means.</summary>
            public bool ChoosesName;

            /// <summary>True inside ParseSimple, the only place that takes notice of <see cref="Before"/>.</summary>
            public bool CanAsk;

            /// <summary>"Those creatures" after "for each creature you control".</summary>
            public CardSet Those;

            /// <summary>What "if you sacrificed a permanent this way" was about, for "another" after it.</summary>
            public Func<EffectContext, IEnumerable<CardSnapshot>> MovedByYou;

            /// <summary>For "among those cards": the cards that an ability triggered for together, also after other cards were named.</summary>
            public CardSet TriggeredTogether;

            /// <summary>What "destroyed this way" and "it can't be regenerated" are about.</summary>
            public DestroyPermanent Destroyed;

            /// <summary>What the last token is a copy of. "That creature" is still this one, and only "that token" or "it" is the copy.</summary>
            public CardSet Original;

            /// <summary>"It" was just put onto the battlefield, so that "its mana value" is that of the card before.</summary>
            public bool HasPut;

            public CardSet Mention(CardSet cards)
            {
                Those = null;
                Original = null;
                ControllerOnStack = null;
                HasPut = false;
                return It = That = cards;
            }

            // What later sentences say more about, as in "You may choose new targets for the copy."
            public AllowPlaying Permission;
            public CastNow FreeCast;
            public CopyOnStack Copied;
            public TakeSpell Taken;

            /// <summary>What prevents damage, until a sentence has said what else happens because of that.</summary>
            public ChangeDamage Shield;

            /// <summary>The two permanents of "exchange control of two target creatures", for "if you control neither creature".</summary>
            public CardSet Exchanged;

            /// <summary>Cards from a library were looked at, revealed or exiled, so that "the rest" and "from among them" mean something.</summary>
            public bool HasPile;

            /// <summary>Inside something that can say "repeat this process".</summary>
            public bool CanRepeat;

            /// <summary>What "the chosen kind" can be, after "choose land or nonland".</summary>
            public CardFilter[] Kinds;

            /// <summary>The ability triggers when a spell is cast, so "that spell" is on the stack.</summary>
            public bool IsAboutCastSpell;

            /// <summary>The event is damage, so "that permanent or player" is whoever got it.</summary>
            public bool HurtInEvent;

            /// <summary>The event is damage by a source that somebody else controls.</summary>
            public bool ControllerOfSource;

            /// <summary>For "becomes a copy of ..., except it has this ability": gets the ability once it is complete.</summary>
            public CopyChanges KeepsThisAbility;

            /// <summary>What "the chosen cards" are, after "choose two target creature cards".</summary>
            public CardSet Chosen;

            /// <summary>"Its controller" after a target that may be an ability on the stack, which is not a card.</summary>
            public PlayerSet ControllerOnStack;

            /// <summary>A target that an opponent controls, for "that player".</summary>
            public CardSet ControlledTarget;

            /// <summary>What the event of a trigger was about, while "it" and "that creature" may mean other cards by now.</summary>
            public CardSet EventCard;

            /// <summary>What it always is, such as a land.</summary>
            public IReadOnlyList<string> EventTypes = Array.Empty<string>();

            /// <summary>For "that's tapped and attacking that player".</summary>
            public PlayerSet AttacksWhom;

            /// <summary>What "Do this only once each turn" is noted down as, once it was done.</summary>
            public object DoneOnce;

            public Scope Copy()
            {
                var copy = (Scope)MemberwiseClone();
                copy.Targets = new List<TargetSpec>(Targets);
                copy.Before = new List<Effect>(Before);
                return copy;
            }
        }

        /// <summary>Marks lines on which the parser itself failed. The tests make sure that no known card has one.</summary>
        internal const string ParserError = "[Parser error";

        public static CardBehavior Parse(string name, string manaCost, string typeLine, string oracleText)
        {
            // Hundreds of patterns are written right where they are used, as in Regex.IsMatch(text, "..."). .NET keeps 15 of those and builds all others anew each time.
            if (Regex.CacheSize < KeptPatterns) Regex.CacheSize = KeptPatterns;
            if (oracleText?.Contains("Gift a") == true && ParseWithGift(name, manaCost, typeLine, oracleText) is CardBehavior gift) return gift;
            var behavior = Read(name, manaCost ?? "", typeLine, oracleText, null, out var first);
            var missed = first;
            if (missed.Count == 0) return behavior;
            // Only the lines that nothing else explains are read once more with the wordings of seldom played cards, so those can never
            // change what the lines of other cards mean. The words of the newest sets are for what is still left then.
            var seldom = Read(name, manaCost ?? "", typeLine, oracleText, missed, out var stillMissed);
            if (IsBetter(seldom, stillMissed, behavior, missed)) (behavior, missed) = (seldom, stillMissed);
            if (missed.Count == 0) return behavior;
            var last = Read(name, manaCost ?? "", typeLine, oracleText, first, out var leftOver, missed);
            return IsBetter(last, leftOver, behavior, missed) ? last : behavior;
        }

        /// <summary>One long line can hold more than two short ones that were missed before.</summary>
        private static bool IsBetter(CardBehavior again, HashSet<string> stillMissed, CardBehavior before, HashSet<string> missed)
        {
            int CountMissing(CardBehavior read) => read.UnimplementedLines.Sum(line => line.Length);
            return stillMissed.Count < missed.Count && CountMissing(again) < CountMissing(before);
        }

        private static CardBehavior Read(string name, string manaCost, string typeLine, string oracleText, HashSet<string> seldomLines, out HashSet<string> missed, HashSet<string> lastLines = null)
        {
            var parser = new OracleParser(name, manaCost, typeLine) { _seldomLines = seldomLines, _lastLines = lastLines };
            missed = parser._missedLines;
            // "If this spell was foretold, create X of those tokens instead" is about the X in that other cost.
            if (seldomLines != null && oracleText != null && XInOtherCost.IsMatch(oracleText)) parser._hasX = true;
            parser.AddBasicLandTypes();
            if (typeLine.Contains("Siege"))
            {
                // Every Siege has this, but it is only written in its reminder text.
                parser._behavior.Triggers.Add(new TriggeredAbility("When this Siege is defeated, exile it, then you may cast it transformed without paying its mana cost.",
                    new TriggerCondition(TriggerType.Defeated, TriggerSubject.Source), new Mode("", new CastDefeatedSiege())));
            }
            // The brackets only matter for cleave.
            var isCleave = oracleText?.StartsWith("Cleave ", StringComparison.Ordinal) == true;
            var text = isCleave ? oracleText.Replace("[", "").Replace("]", "") : oracleText;
            if (seldomLines != null) text = RewordWhole(text, seldomLines);
            foreach (var line in SplitLines(text)) parser.ParseLine(line);
            if (isCleave) parser.AddCleave(oracleText);
            parser.AddBackup(oracleText);
            parser.AddAwaken(oracleText);
            parser._behavior.ManaWishes = FindManaWishes(oracleText);
            // Only the text of a token has these words, see Normalize.
            parser._behavior.NamesGiver = oracleText?.Contains("the permanent named ") == true;
            return parser.Finish();
        }

        private static readonly Regex XInOtherCost = new Regex(@"^(?:Foretell|Madness) (?:\{[^}]+\})*\{X\}", Options | RegexOptions.Multiline);

        /// <summary>Abilities in quotation marks, as in "Creatures you control have '{T}: Add {G}.'"</summary>
        private static readonly Regex GivenLoyalty = new Regex(@"^\[(?<cost>[+\-\u2212]?(?:\d+|X))\]: (?<text>.+)$", Options);

        private static CardBehavior ParseQuoted(string text)
        {
            return ParseQuoted(text, null, null) ?? ParseQuoted(text, new HashSet<string> { text }, null) ?? ParseQuoted(text, new HashSet<string> { text }, new HashSet<string> { text });
        }

        private static CardBehavior ParseQuoted(string text, HashSet<string> seldomLines, HashSet<string> lastLines)
        {
            // "[+1]: Draw a card" is for planeswalkers.
            var loyalty = GivenLoyalty.Match(text);
            var parser = new OracleParser("", "", loyalty.Success ? "Planeswalker" : "Creature") { _seldomLines = seldomLines, _lastLines = lastLines };
            var line = loyalty.Success ? $"{loyalty.Groups["cost"].Value}: {loyalty.Groups["text"].Value}" : text;
            seldomLines?.Add(line);
            lastLines?.Add(line);
            parser.ParseLine(line);
            parser._behavior.NamesGiver = line.Contains("the permanent named ");
            parser.WriteNames("this permanent");
            return parser._behavior.UnimplementedLines.Count == 0 && parser._behavior.Enters == null && parser._behavior.ChoosesTypeFrom == null
                ? parser._behavior : null;
        }

        /// <summary>One entry per ability: the bullet points of "choose one" belong to the line before them.</summary>
        internal static IEnumerable<string> SplitLines(string oracleText)
        {
            var lines = new List<string>();
            foreach (var line in (oracleText ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()))
            {
                var last = lines.Count > 0 ? lines[lines.Count - 1] : null;
                if (last != null && (line.StartsWith("•", StringComparison.Ordinal) || IsDieRow(line, last) || line.StartsWith("+ {", StringComparison.Ordinal) || line.StartsWith("{P}", StringComparison.Ordinal))) lines[lines.Count - 1] += "\n" + line;
                else if (line.Length > 0) lines.Add(line);
            }
            return lines;
        }

        /// <summary>"15+ | ..." is only a row of a table after another row. By itself it is what a Spacecraft gets with that many counters.</summary>
        private static bool IsDieRow(string line, string before)
        {
            var row = DieRow.Match(line);
            return row.Success && (!row.Groups["more"].Success || DieRow.IsMatch(before.Substring(before.LastIndexOf('\n') + 1)) && before.Contains("\n"));
        }

        private CardBehavior Finish()
        {
            // Several lines of a spell happen one after the other. Each has its own targets, which is just how modes work.
            if (_spellModes.Count > 0 && _behavior.Spell == null)
            {
                _behavior.Spell = new SpellAbility(string.Join(" ", _spellModes.Select(m => m.Text)), _spellModes.ToArray())
                {
                    MinimumModes = _spellModes.Count,
                    MaximumModes = _spellModes.Count
                };
            }
            KeepRest();
            AddGraveyardOption();
            WriteNames(_name, _nameInTokens);
            return _behavior;
        }

        /// <summary>Players read these texts, so they get back the words of the card, and the name that was replaced by "~".</summary>
        private void WriteNames(string name, string shortName = null)
        {
            // "Volo's Journal" of Volo, Itinerant Scholar is not called after the whole name.
            string Fill(string text) => WithNames(Regex.Replace(_printed.TryGetValue(text, out var printed) ? printed : text, "~(?=(?:'s)? [A-Z])", shortName ?? name, RegexOptions.CultureInvariant), name);
            var abilities = new Ability[] { _behavior.Spell }.Concat(_behavior.CastingOptions.Select(o => o.Ability)).Concat(_behavior.Activated).Concat(_behavior.Triggers);
            foreach (var ability in abilities.Where(a => a != null))
            {
                ability.Text = Fill(ability.Text);
                foreach (var mode in ability.Modes)
                {
                    mode.Text = Fill(mode.Text);
                    foreach (var target in mode.Targets.Where(t => t.Text.Contains("~"))) target.Text = Fill(target.Text);
                }
            }
        }

        /// <summary>In quotes is what a token or another card can do, so there "~" is not this card.</summary>
        private static string WithNames(string text, string name) =>
            Regex.Replace(text, "\"[^\"]*\"", quote => quote.Value.Replace("~", Regex.IsMatch(text, @"\btokens?\b", Options) ? "this token" : "this permanent")).Replace("~", name).Replace("the permanent named ", "");

        /// <summary>In the order of <see cref="ManaType"/>, because each makes one color.</summary>
        private static string[] BasicLandTypes => Subtypes.BasicLandTypes;

        private void AddBasicLandTypes()
        {
            var types = _typeLine.Split(' ');
            if (!types.Contains("Land")) return;
            for (var i = 0; i < BasicLandTypes.Length; i++)
            {
                if (types.Contains(BasicLandTypes[i])) _behavior.ManaOptions.Add(new ManaOption((ManaType)i) { IsOfLandType = true });
            }
        }

        /// <summary>Lines that the first reading did not understand, and those that are now read with the wordings of seldom played cards.</summary>
        private readonly HashSet<string> _missedLines = new HashSet<string>();
        private HashSet<string> _seldomLines;

        /// <summary>The line that is read now says somewhere that something is "still a land".</summary>
        private bool _saysStill;
        private static readonly Regex StillWhatItWas = new Regex(@"\b(?:it's|they're|that's|that are) still (?:an? )?[a-z]+", Options);

        /// <summary>The line that is read now is one of them. See the files OracleParser.Seldom*.cs.</summary>
        private bool _isSeldom;

        /// <summary>The seldom words did not explain these lines either, so they are read for the last time, with those in the files OracleParser.NewSets*.cs.</summary>
        private HashSet<string> _lastLines;
        private bool _isLast;

        /// <summary>For a part of the line that is read as a card of its own.</summary>
        private HashSet<string> SeldomLikeThis(string line) => _isSeldom ? new HashSet<string> { line } : null;

        private HashSet<string> LastLikeThis(string line) => _isLast ? new HashSet<string> { line } : null;

        private void ParseLine(string original)
        {
            _saysStill = StillWhatItWas.IsMatch(original);
            _isSeldom = _seldomLines?.Contains(original) == true;
            _isLast = _lastLines?.Contains(original) == true;
            var missing = _behavior.UnimplementedLines.Count;
            ReadLine(original);
            if (_behavior.UnimplementedLines.Count > missing) _missedLines.Add(original);
        }

        private void ReadLine(string original)
        {
            var line = Normalize(original);
            if (line.Length == 0) return; // Nothing but reminder text.
            _clauses = 0;
            if (_typeLine.Contains("Class") && TryLevelLine(line, original)) return;
            if (TryConditionalLine(original) is bool isConditional)
            {
                (isConditional ? _behavior.ImplementedLines : _behavior.UnimplementedLines).Add(original);
                return;
            }
            _isBelowLevelLine |= LevelLine.IsMatch(line);
            if (_isBelowLevelLine)
            {
                _behavior.UnimplementedLines.Add(original);
                return;
            }
            if (UpkeepOtherwise.Match(line) is { Success: true } upkeep && !_isSpell && AddUnusualUpkeep(line, upkeep.Groups["what"].Value))
            {
                _behavior.ImplementedLines.Add(original);
                return;
            }
            _scope = new Scope();
            if ((Reinforces.IsMatch(line) && TrySharedLine(line)) || (LandMayhem.IsMatch(line) && TryLastTextLine(line)) || (_isSeldom && SeldomKeyword.IsMatch(line) && TrySeldomLine(line)) || (_isSeldom && LateKeyword.IsMatch(line) && TryMoreMiddleLine(line)) || (_isLast && NewSetKeyword.IsMatch(line) && ReadFrom(NewSetLines, line) is true))
            {
                _behavior.ImplementedLines.Add(original);
                return;
            }
            if (TryKeywordLine(line, original)) return;

            _scope = new Scope();
            var before = (_behavior.Triggers.Count, _behavior.Statics.Count, _behavior.Activated.Count);
            try
            {
                (TryLine(line) && TryLimitToLevel(before) ? _behavior.ImplementedLines : _behavior.UnimplementedLines).Add(original);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                // New cards bring new wordings. One that trips up the parser must not keep a whole deck from loading.
                _behavior.UnimplementedLines.Add($"{original} {ParserError}: {exception.Message}]");
            }
        }

        /// <summary>What "~" stood for in a line, for tokens such as "Koma's Coil", which is not called "Koma, Cosmos Serpent's Coil".</summary>
        private string _nameInTokens = "";

        private static readonly Regex GivenAbilityOwner = new Regex(@"\bthis (?:creature|permanent|artifact|enchantment|land|token)\b", Options);

        /// <summary>What comes before an ability in quotation marks that something else gets.</summary>
        private static readonly Regex GivesToAnother = new Regex(@"\b(?:equipped|enchanted) [^.""]+(?:\. It [^.""]+)?$", Options);

        /// <summary>Removes reminder text and ability words, and writes "~" for the card itself.</summary>
        private string Normalize(string line)
        {
            line = Reminder.Replace(line, "").Replace('\u2212', '-').Replace('’', '\'').Replace('“', '"').Replace('”', '"').Trim();
            if (_name.Length > 0)
            {
                // What the equipped creature can do is not done by this card, so "Sacrifice Rock" there is not its own sacrifice. "This creature" there is the one that
                // got the ability, so the name is this card and not the same. "Target card named Rekindling Phoenix" is any card with that name.
                line = Regex.Replace(line, "\"[^\"]*\"", quote => GivenAbilityOwner.IsMatch(quote.Value) || GivesToAnother.IsMatch(Regex.Replace(line.Substring(0, quote.Index), "\"[^\"]*\"", ""))
                    ? quote.Value.Replace("named " + _name, "named \u0001").Replace(_name, "the permanent named \u0001") : quote.Value);
                // A Rat token is called Rat, but "each other Rat" is not about its name.
                line = !_typeLine.Contains("Creature") || !_typeLine.Split(' ').Contains(_name) ? line.Replace(_name, "~")
                    : Regex.Replace(line, $@"(?<!\b(?:other|another|each|an?|target|the permanent named) ){Regex.Escape(_name)}\b(?! (?:you|creature|card|spell))", "~", RegexOptions.CultureInvariant);
                // Legends are often called by the first part of their name.
                var comma = _name.IndexOf(',');
                var shortName = _typeLine.Contains("Legendary") && FindTitledName(line) is string titled ? titled : comma > 0 ? _name.Substring(0, comma) : _typeLine.Contains("Legendary") ? FindShortName(line) : null;
                _nameInTokens = shortName ?? _name;
                // The untap symbol is no name.
                if (shortName?.Length == 1 && comma > 0) line = Regex.Replace(line, $@"\b{Regex.Escape(shortName)}\b(?!\}})", "~", RegexOptions.CultureInvariant);
                if (shortName != null && shortName.Length > 1 && shortName != "The")
                {
                    // "A green Lizard creature" is not about the legend that is called Lizard.
                    var isType = _typeLine.Contains("Creature") && _typeLine.Split(' ').Contains(shortName);
                    // To empower Jace is what every card calls it (701.71), also one that is a Jace itself. The space sculptor of Space Beleren is a keyword (702.158).
                    line = Regex.Replace(line, $@"(?<!mpower )\b{Regex.Escape(shortName)}\b(?! sculptor){(isType ? "(?! (?:creature|card|spell))" : "")}", "~", RegexOptions.CultureInvariant);
                }
                line = line.Replace("\u0001", _name);
            }
            // Writers put the comma of a list inside the quotation marks.
            line = Regex.Replace(line, ",\"(?= )", ".\",");
            line = ThisCard.Replace(line, "~").Replace("enters the battlefield", "enters").Replace("enter the battlefield", "enter");
            var printed = AbilityWord.Replace(line, "");
            line = Reword(_isSpell ? KickedSpellDeals.Replace(printed, "${if}~ deals") : printed);
            line = RewordCraftAndMeld(_isSeldom ? RewordSeldom(_isLast ? RewordNewSets(RewordMoreMiddle(line)) : RewordMoreMiddle(line)) : line);
            NotePrinted(line, printed);
            return line;
        }

        /// <summary>For players who wonder why nothing from their sideboard is offered (903.11).</summary>
        private const string NoCardsOutside = " (A Commander game has no cards outside the game.)";

        /// <summary>What stands on the card, for each line and each mode that is read in other words.</summary>
        private readonly Dictionary<string, string> _printed = new Dictionary<string, string>();

        /// <param name="read">The line as it is read.</param>
        /// <param name="printed">The line as it stands on the card, with "~" for the card itself.</param>
        private void NotePrinted(string read, string printed)
        {
            if (read == printed) return;
            const string outside = "outside the game";
            if (printed.Contains(outside) && !read.Contains(outside)) printed += NoCardsOutside;
            _printed[read] = printed;
            var (parts, words) = (read.Split('\n'), printed.Split('\n'));
            for (var i = 1; i < parts.Length && parts.Length == words.Length; i++)
            {
                if (parts[i] != words[i]) _printed[parts[i].TrimStart('•', ' ')] = words[i].TrimStart('•', ' ');
            }
        }

        /// <summary>"Rosie Cotton" of Rosie Cotton of South Lane: as many words of the name as the text uses.</summary>
        private string FindShortName(string line)
        {
            var words = _name.Split(' ');
            // "Sliver" is what Sliver Queen is, and not only the beginning of its name.
            var isType = _typeLine.Contains("Creature") && _typeLine.Split(' ').Contains(words[0]);
            for (var count = words.Length - 1; count > 1; count--)
            {
                var part = string.Join(" ", words.Take(count));
                if (words[count - 1].Length > 2 && char.IsUpper(words[count - 1][0]) && line.Contains(part)) return part;
            }
            return isType ? null : words[0];
        }

        /// <summary>"Captain Archer" of Captain Jonathan Archer: the title and a later part of the name. Null if the text has nothing like that.</summary>
        private string FindTitledName(string line)
        {
            var words = _name.Split(',')[0].Split(' ');
            return words[0] == "The" || words[0] == "A" ? null
                : words.Skip(2).Where(w => w.Length > 2 && char.IsUpper(w[0])).Select(w => $"{words[0]} {w}").FirstOrDefault(n => Regex.IsMatch(line, $@"\b{Regex.Escape(n)}\b", RegexOptions.CultureInvariant));
        }

        private bool TryLine(string line)
        {
            // Spells first, because "Whenever ... this turn" on a spell is not a triggered ability of the card.
            var chapter = ChapterLine.Match(line);
            if (chapter.Success && _typeLine.Contains("Saga")) return TryChapter(chapter);
            if ((ReadLast(NewSetLines, line) ?? ReadLast(MoreNewSetLines, line)) is true) return true;
            if (TryCompanion(line) || TryBroadLine(line) || TryRemainingLine(line) || TrySharedLine(line) || TryMiddleLine(line) || TryMoreMiddleLine(line) || TryGapLine(line) || TryLastLine(line) || TryLastWordLine(line) || TryLastTextLine(line) || (_isSeldom && TrySeldomLine(line)) || TryCastingLine(line) || TryMoreLines(line)) return true;
            if (_isSpell) return TrySpellLine(line);

            var loyalty = LoyaltyLine.Match(line);
            if (loyalty.Success && _typeLine.Contains("Planeswalker")) return TryLoyalty(loyalty, line);
            if (TryEntersLine(line)) return true;
            if (TryTrigger(line)) return true;
            if (TryStatic(line)) return true;

            var activated = ActivatedLine.Match(line);
            return (activated.Success && TryActivated(activated.Groups["cost"].Value, activated.Groups["text"].Value, line)) ||
                (activated.Success && TryActivatedEitherWay(activated.Groups["cost"].Value, activated.Groups["text"].Value, line)) || TryLineInParts(line);
        }

        // ---------------------------------------------------------------- Whole lines

        private bool TrySpellLine(string line)
        {
            // A modal spell with more text around its modes would need both at once.
            if (_behavior.Spell != null) return false;
            if (line.StartsWith("When you cast ~, ", StringComparison.OrdinalIgnoreCase)) return TryTrigger(line);
            if (TryKickedInstead(line)) return true;
            if (_isSeldom && _hasX && NoZero.IsMatch(line))
            {
                _behavior.MinimumX = 1;
                line = NoZero.Replace(line, "");
            }
            var (minimum, maximum) = (1, 1);
            // "Permanents destroyed this way" can be about the line before it, so they are read together first.
            if (_spellModes.Count > 0 && line.IndexOf("this way", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _scope = new Scope();
                var both = ParseModes(_spellModes[_spellModes.Count - 1].Text + " " + line, out minimum, out maximum);
                if (both?.Count == 1 && (!_scope.UsesX || _hasX || _scope.X != null))
                {
                    _spellModes[_spellModes.Count - 1] = both[0];
                    return true;
                }
                _scope = new Scope();
            }
            var modes = ParseModes(line, out minimum, out maximum);
            if (modes == null && _spellModes.Count > 0)
            {
                // "If you control three or more artifacts, exile that creature" is about the line before it.
                _scope = new Scope();
                modes = ParseModes(_spellModes[_spellModes.Count - 1].Text + " " + line, out minimum, out maximum);
                if (modes == null || modes.Count > 1) return false;
                _spellModes.RemoveAt(_spellModes.Count - 1);
            }
            if (modes == null || (_scope.UsesX && !_hasX && _scope.X == null)) return false;
            if (modes.Count > 1)
            {
                if (_spellModes.Count > 0) return false;
                _behavior.Spell = WithModes(new SpellAbility(line, modes.ToArray()) { Escalate = _escalate, EscalateCost = _escalateCost }, minimum, maximum);
                return true;
            }
            _spellModes.Add(modes[0]);
            return true;
        }

        private bool TryChapter(Match match)
        {
            // Some chapters have a name.
            var modes = ParseModes(Regex.Replace(match.Groups["text"].Value, @"^(?!Choose|[^—\n]*faces a villainous choice)[A-Z][^.\n]{1,40}? — ", ""), out var minimum, out var maximum);
            if (modes == null || (_scope.UsesX && _scope.X == null)) return false;
            foreach (var numeral in match.Groups["numbers"].Value.Split(new[] { ", " }, StringSplitOptions.None))
            {
                var number = Array.IndexOf(new[] { "", "I", "II", "III", "IV", "V", "VI", "VII" }, numeral);
                if (number < 1) return false;
                _behavior.Triggers.Add(WithModes(new TriggeredAbility(match.Value, new TriggerCondition(TriggerType.ChapterReached, TriggerSubject.Source) { Chapter = number }, modes.ToArray()), minimum, maximum));
                _behavior.LastChapter = Math.Max(_behavior.LastChapter, number);
            }
            return true;
        }

        private bool TryLoyalty(Match match, string line)
        {
            var text = match.Groups["cost"].Value;
            var cost = text == "-X" ? new Cost { IsLoyaltyX = true } : new Cost { Loyalty = int.Parse(text) };
            var does = match.Groups["text"].Value;
            var only = _isSeldom ? OnlyIf.Match(does) : Match.Empty;
            var condition = only.Success ? ParseCondition(only.Groups["condition"].Value) : null;
            if (only.Success && condition == null) return false;
            var modes = ParseModes(only.Success ? OnlyIf.Replace(does, "") : does, out var minimum, out var maximum);
            if (modes == null || (_scope.UsesX && !cost.IsLoyaltyX && _scope.X == null)) return false;
            _behavior.Activated.Add(WithModes(new ActivatedAbility(line, cost, modes.ToArray()) { Condition = condition }, minimum, maximum));
            return true;
        }

        private static readonly Regex OnlySorcery = new Regex(@" (?:Activate|Equip) only as a sorcery\.", Options);
        private static readonly Regex OnlyOnce = new Regex(@" Activate only once each turn\.", Options);
        private static readonly Regex OnlyChosenMana = new Regex(@" Spend only mana of the chosen color to activate this ability\.", Options);
        private static readonly Regex OnlyOneColorOnX = new Regex(@" Spend only (?<color>white|blue|black|red|green) mana on X\.", Options);
        private static readonly Regex AtLeastOne = new Regex("(?<=^|, )Sacrifice one or more(?= [a-z]+s(?:,|$))", Options);
        private static readonly Regex OnlyYourTurn = new Regex(@" Activate only during your turn\.", Options);
        private static readonly Regex OnlyIf = new Regex(@" Activate only if (?<condition>[^.]+)\.", Options);

        private static readonly Regex CostsLessToActivate = new Regex(@" This ability costs \{(?<n>\d+)\} less to activate (?:for each (?<each>[^.]+)|(?<turn>during your turn))\.", Options);

        private static readonly Regex SeveralLimits = new Regex(@" Activate only (?<first>[^.]+?),? and only (?<second>[^.]+)\.", Options);

        private bool TryActivated(string costText, string text, string line)
        {
            bool Take(Regex pattern, out Match match)
            {
                match = pattern.Match(text);
                if (match.Success) text = pattern.Replace(text, "");
                return match.Success;
            }

            // "Activate only as a sorcery and only once each turn" has two limits, which are read one by one.
            for (Match both; (both = SeveralLimits.Match(text)).Success;) text = SeveralLimits.Replace(text, " Activate only ${first}. Activate only ${second}.", 1);
            var isForOthers = Take(AnyoneActivates, out var others);
            var isOnlyOnce = Take(OnlyOnceEver, out _);
            var isSorcerySpeed = Take(OnlySorcery, out _) || others?.Groups["when"].Success == true;
            var isOnce = Take(OnlyOnce, out _);
            var isOneColor = Take(OnlyChosenMana, out _);
            var isOneColorOnX = Take(OnlyOneColorOnX, out var onX);
            if (isOneColor && !_choosesColor) return false;
            var condition = Take(OnlyYourTurn, out _) ? Condition.YourTurn : null;
            if (Take(OnlyThen, out var then) && (condition = ParseTiming(then.Groups["when"].Value)) == null) return false;
            if (Take(OnlyIf, out var only))
            {
                // "Activate only during your turn and only if ..." has both limits.
                var also = ParseCondition(only.Groups["condition"].Value);
                if (also == null) return false;
                condition = And(condition, also);
            }

            // "This ability can't be copied and X can't be 0."
            var cannotBeCopied = Take(NoCopies, out _);
            var cannotBeZero = Take(NoZero, out _);
            if (_isSeldom && AtLeastOne.IsMatch(costText)) (costText, cannotBeZero) = (AtLeastOne.Replace(costText, "Sacrifice X"), true);
            var cost = ParseCost(costText);
            if (cost == null || (cannotBeZero && !cost.HasX)) return false;
            // The rest of such a cost could be paid with anything, so it has to be only X.
            if (isOneColorOnX && !(_isSeldom && cost.Mana.XCount == 1 && cost.Mana.ManaValue == 0)) return false;
            // "Sacrifice this creature: It deals 1 damage to any target."
            if (costText.Contains("~")) _scope.It = _scope.This;
            if (cost.Sacrifice != null) _scope.Sacrificed = CardSet.Sacrificed;
            var isAfterCounter = CounterBeforeMana.IsMatch(text);
            if ((StartsWithMana.IsMatch(text) || AddOneColorEqual.IsMatch(text) || isAfterCounter) && !MovesCardOfLibrary(cost, text))
            {
                if (isForOthers || isOnlyOnce) return false;
                var start = _behavior.ManaOptions.Count;
                var when = isSorcerySpeed ? And(condition, SorceryTime) : condition;
                if (!(isAfterCounter ? TryManaAfterCounter(cost, costText, text, when) : TryManaAbility(cost, costText, text, when))) return false;
                foreach (var option in _behavior.ManaOptions.Skip(start)) option.OnceFor = isOnce ? line : null;
                return true;
            }

            Amount less = null;
            if (Take(CostsLessToActivate, out var cheaper))
            {
                less = (cheaper.Groups["turn"].Success ? new Amount("your turn", c => c.State.ActivePlayerId == c.ControllerId ? 1 : 0) : ParseCount(cheaper.Groups["each"].Value))?.Times(int.Parse(cheaper.Groups["n"].Value));
                if (less == null) return false;
            }
            Action<ActivatedAbility> makeCheaper = null;
            if (_isSeldom && Take(CostsAmountLess, out var cheaperBy) && (makeCheaper = ParseAbilityReduction(cheaperBy)) == null) return false;

            _scope.IsXInCost = cost.HasX;
            var modes = ParseModes(text, out var minimum, out var maximum);
            if (modes == null || (_scope.UsesX && !cost.HasX && _scope.X == null)) return false;
            var ability = WithModes(new ActivatedAbility(line, cost, modes.ToArray())
            {
                IsSorcerySpeed = isSorcerySpeed,
                IsOncePerTurn = isOnce,
                IsOnlyOnceEver = isOnlyOnce,
                IsForOthers = isForOthers,
                IsOnlyForOthers = isForOthers && others.Groups["only"].Success,
                OnlyChosenColor = isOneColor,
                OnlyColor = isOneColorOnX && ManaCost.TryParseColor(onX.Groups["color"].Value, out var paid) ? paid : (ManaType?)null,
                Condition = condition,
                CostsLess = less,
                MinimumX = cannotBeZero ? 1 : 0,
                CannotBeCopied = cannotBeCopied,
                Zone = only != null && OnlyInExile.IsMatch(only.Groups["condition"].Value) ? ZoneType.Exile : FindZoneOfEffect(text) ?? FindZone(cost, costText)
            }, minimum, maximum);
            // It does more than the automatic payment knows, but it is a mana ability all the same: it does not use the stack.
            makeCheaper?.Invoke(ability);
            ability.IsSpecialAction = ability.Zone != ZoneType.Hand && modes.All(m => m.Targets.Count == 0) && IsUnusualManaAbility(cost, text);
            _behavior.Activated.Add(ability);
            _scope.KeepsThisAbility?.Abilities.Activated.Add(ability);
            return true;
        }

        // ---------------------------------------------------------------- Modes

        private static readonly Regex Choose = new Regex(@"^(?<may>You may )?Choose (?<count>one|two|three|up to one|up to two|one or both|one or more|any number)(?:(?<new> that hasn't been chosen(?<turn> this turn)?)?(?: —|\.)(?<own> Each mode must target a different player\.)?|\. If (?<if>[^,.]+), (?<free>you may )?choose (?<more>both|two|any number|one or more)(?: instead)?\.)\n(?<modes>.+)$", Options | RegexOptions.Singleline);

        private static readonly Regex AtRandom = new Regex(@"^(Choose one) at random(?:(?= —)|\. If (?<if>[^.""]+), you choose one instead\.(?=\n))", Options);

        private static readonly Regex ByOpponent = new Regex("^An opponent chooses one(?= —)", Options);
        private static readonly Regex AlsoWhateverIsChosen = new Regex(@"^(?<choose>Choose [a-z' ]+?) and (?<also>you lose \d+ life)(?= —)", Options);
        private static readonly Regex YouDo = new Regex("^You (?!may |can)(?<rest>[a-z]+ .+)$", Options);

        /// <summary>One mode for normal text, or several for "choose one".</summary>
        private List<Mode> ParseModes(string text, out int minimum, out int maximum)
        {
            minimum = maximum = 1;
            (_moreModesIf, _needsMoreModes, _onlyNewModes, _onlyNewModesForGood, _hasOwnPlayers, _mayChooseNoMode) = (null, false, false, false, false, false);
            var random = _isSeldom ? AtRandom.Match(text) : Match.Empty;
            (_choosesAtRandom, _choosesItselfIf) = (random.Success, null);
            if (random.Groups["if"].Success && (_choosesItselfIf = ParseCondition(random.Groups["if"].Value)) == null) return null;
            if (_choosesAtRandom) text = AtRandom.Replace(text, random.Groups["if"].Success ? "$1 —" : "$1");
            _opponentChooses = _isSeldom && ByOpponent.IsMatch(text);
            if (_opponentChooses) (text, _scope.ThatPlayer) = (ByOpponent.Replace(text, "Choose one"), PlayerSet.ModeChooser);
            // "Choose one that hasn't been chosen and you lose 2 life": that comes with each of the modes.
            var also = _isSeldom ? AlsoWhateverIsChosen.Match(text) : Match.Empty;
            if (also.Success) text = also.Groups["choose"].Value + text.Substring(also.Length);
            var choose = Choose.Match(text);
            if (!choose.Success)
            {
                if (Try(() => ParseModesLater(text)) is Effect later) return new List<Mode> { new Mode(text, later, _scope.Targets.ToArray()) };
                if (text.Contains("\n") && !text.Split('\n').Skip(1).All(DieRow.IsMatch)) return null;
                var effect = ParseEffect(text);
                return effect == null ? null : new List<Mode> { new Mode(text, effect, _scope.Targets.ToArray()) };
            }

            Condition moreIf = null;
            // It is asked while the spell is cast, so "as you cast this spell" is now.
            if (choose.Groups["if"].Success && (moreIf = ParseCondition(choose.Groups["if"].Value.Replace(" as you cast ~", ""))) == null) return null;
            var modes = new List<Mode>();
            var start = _scope;
            var usesX = false;
            foreach (var option in choose.Groups["modes"].Value.Split('\n').Select(m => m.TrimStart('•', ' ')))
            {
                _scope = start.Copy();
                // Newer cards give each mode a name, which can be that of the card.
                var optionText = Regex.Replace(option, @"^(?:~|[A-Z][^.]{1,40}?) — ", "");
                // Somebody else reads them, so they say who does it.
                if (_opponentChooses) optionText = YouDo.Replace(optionText, m => Wording.Capitalize(m.Groups["rest"].Value));
                var effect = ParseEffect(also.Success ? Wording.Capitalize(also.Groups["also"].Value) + ". " + optionText : optionText);
                if (effect == null) return null;
                usesX |= _scope.UsesX && _scope.X == null;
                if (choose.Groups["own"].Success && _scope.Targets.Count(t => t.Players != null) != 1) return null;
                foreach (var target in choose.Groups["own"].Success ? _scope.Targets.Where(t => t.Players != null) : Array.Empty<TargetSpec>()) target.IsDistinct = true;
                modes.Add(new Mode(effect is OutsideTheGame ? option + NoCardsOutside : option, effect, _scope.Targets.ToArray()));
            }
            (_scope.UsesX, _scope.X) = (usesX, usesX ? null : _scope.X);
            switch (choose.Groups["count"].Value.ToLowerInvariant())
            {
                case "two": minimum = maximum = 2; break;
                case "three": minimum = maximum = 3; break;
                case "up to one": minimum = 0; break;
                case "up to two": minimum = 0; maximum = 2; break;
                case "one or both": maximum = 2; break;
                case "one or more": maximum = modes.Count; break;
                case "any number": minimum = 0; maximum = modes.Count; break;
            }
            if (moreIf != null)
            {
                if (maximum != 1) return null;
                maximum = choose.Groups["more"].Value.StartsWith("a", StringComparison.OrdinalIgnoreCase) || choose.Groups["more"].Value.StartsWith("one", StringComparison.OrdinalIgnoreCase) ? modes.Count : 2;
            }
            _needsMoreModes = moreIf != null && !choose.Groups["free"].Success && choose.Groups["more"].Value.Equals("both", StringComparison.OrdinalIgnoreCase);
            (_hasOwnPlayers, _mayChooseNoMode) = (choose.Groups["own"].Success, choose.Groups["may"].Success);
            (_moreModesIf, _onlyNewModes, _onlyNewModesForGood) = (moreIf, choose.Groups["new"].Success, choose.Groups["new"].Success && !choose.Groups["turn"].Success);
            return modes;
        }
    }
}

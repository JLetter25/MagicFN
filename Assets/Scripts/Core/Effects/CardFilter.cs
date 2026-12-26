using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>A side of the table, seen from the controller of the ability.</summary>
    public enum Side { Any, You, Opponent }

    /// <summary>
    /// Describes cards the way rules text does: "another untapped nonland permanent you control". Everything that
    /// is left at its default does not matter.
    /// </summary>
    public sealed class CardFilter
    {
        public CardFilter(string text, params string[] anyOf)
        {
            Text = text;
            AnyOf = anyOf;
        }

        public string Text { get; }

        /// <summary>Whether it means only the permanent with the ability.</summary>
        internal bool IsItself => Text == "this";

        /// <summary>Whether it asks for "a card" and nothing else.</summary>
        internal bool IsAnyCard => Text == "card" || Text == "cards";

        /// <summary>One of them, for a question to the player who controls them: "a creature", "another artifact".</summary>
        internal string One
        {
            get
            {
                var text = System.Text.RegularExpressions.Regex.Replace(Text, " (?:you|they|that player) controls?$| of their choice$", "");
                text = System.Text.RegularExpressions.Regex.Replace(text, @"\b(creature|land|permanent|artifact|enchantment|planeswalker|token)s\b", "$1");
                if (text.Length == 0) return "a permanent";
                if (text.StartsWith("other ", StringComparison.Ordinal)) return "an" + text;
                return System.Text.RegularExpressions.Regex.IsMatch(text, "^(?:an?|another) ") ? text : ("aeiouAEIOU".IndexOf(text[0]) >= 0 ? "an " : "a ") + text;
            }
        }

        /// <summary>At least one of these card types, supertypes or subtypes. Empty allows all.</summary>
        public IReadOnlyList<string> AnyOf { get; internal set; }
        public IReadOnlyList<string> AllOf { get; internal set; } = Array.Empty<string>();
        public IReadOnlyList<string> NoneOf { get; internal set; } = Array.Empty<string>();

        /// <summary>At least one of these, when each has words of its own: "creature or basic land card". Empty allows all.</summary>
        internal IReadOnlyList<CardFilter> Kinds { get; set; } = Array.Empty<CardFilter>();

        /// <summary>Every type that the words name.</summary>
        internal IEnumerable<string> Types => AllOf.Concat(AnyOf).Concat(Kinds.SelectMany(k => k.Types));

        /// <summary>Who controls the card or, outside the battlefield and stack, who owns it.</summary>
        public Side Side { get; internal set; }

        /// <summary>For "another" and "other".</summary>
        public bool ExcludesSource { get; internal set; }

        /// <summary>At least one of these colors.</summary>
        public IReadOnlyList<ManaType> Colors { get; internal set; } = Array.Empty<ManaType>();
        public IReadOnlyList<ManaType> NotColors { get; internal set; } = Array.Empty<ManaType>();
        public bool? IsTapped { get; internal set; }
        public bool? IsToken { get; internal set; }

        /// <summary>For "face-down" and "face-up".</summary>
        public bool? IsFaceDown { get; internal set; }
        public bool? IsAttacking { get; internal set; }
        public bool? IsBlocking { get; internal set; }

        /// <summary>For "permanent card" outside the battlefield.</summary>
        public bool IsPermanentCard { get; internal set; }
        public int? MinManaValue { get; internal set; }
        public int? MaxManaValue { get; internal set; }
        internal bool LimitsManaValue => MinManaValue != null || MaxManaValue != null;

        public int? MinPower { get; internal set; }
        public int? MaxPower { get; internal set; }
        public int? MaxToughness { get; internal set; }
        public string WithKeyword { get; internal set; }
        public string WithoutKeyword { get; internal set; }

        /// <summary>For "of the chosen type", or false for "that aren't of the chosen type". Null does not matter.</summary>
        public bool? IsOfChosenType { get; internal set; }

        /// <summary>For "each land card put into a graveyard this way": the card that lies there counts, and not the permanent that it was (400.7).</summary>
        internal bool IsAboutCard { get; set; }

        /// <summary>For anything the other properties cannot say.</summary>
        internal Func<CardInstance, EffectContext, bool> Where { get; set; }

        public static CardFilter Creature => new CardFilter("creatures", "Creature");
        public static CardFilter YourCreatures => new CardFilter("creatures you control", "Creature") { Side = Side.You };
        public static CardFilter BasicLand => new CardFilter("basic land card") { AllOf = new[] { "Basic", "Land" } };

        public bool Matches(CardInstance card, EffectContext context)
        {
            if (ExcludesSource && (context.OtherThan ?? context.Source) == card) return false;
            if (Side != Side.Any && (card.ControllerId == context.ControllerId) != (Side == Side.You)) return false;

            var looks = card.Effective;
            if (AnyOf.Count > 0 && !AnyOf.Any(looks.HasType)) return false;
            if (!AllOf.All(looks.HasType) || NoneOf.Any(looks.HasType)) return false;
            if (Kinds.Count > 0 && !Kinds.Any(k => k.Matches(card, context))) return false;
            if (!FitsChosenType(looks.HasType, context.ChosenType)) return false;
            if (Colors.Count > 0 && !Colors.Any(looks.Colors.Contains)) return false;
            if (NotColors.Any(looks.Colors.Contains)) return false;
            if (IsPermanentCard && !looks.IsPermanent) return false;
            if (IsTapped != null && card.IsTapped != IsTapped) return false;
            if (IsToken != null && card.IsToken != IsToken) return false;
            if (IsFaceDown != null && (card.IsFaceDown || card.IsHidden) != IsFaceDown) return false;
            if (IsAttacking != null || IsBlocking != null)
            {
                var combat = context.State.Combat;
                var fits = (IsAttacking == true && combat?.Attackers.Any(a => a.CardId == card.InstanceId) == true) || (IsBlocking == true && combat?.IsBlocking(card.InstanceId) == true);
                if (!fits) return false;
            }
            if (card.ManaValue < MinManaValue || card.ManaValue > MaxManaValue) return false;
            if (looks.Power < MinPower || looks.Power > MaxPower || looks.Toughness > MaxToughness) return false;
            if (WithKeyword != null && !card.HasKeyword(WithKeyword)) return false;
            if (WithoutKeyword != null && card.HasKeyword(WithoutKeyword)) return false;
            return Where == null || Where(card, context);
        }

        /// <summary>Whether a card fitted at a certain moment, for questions about the past.</summary>
        internal bool MatchesSnapshot(CardSnapshot card, EffectContext context)
        {
            if (card == null || (ExcludesSource && context.Source.InstanceId == card.CardId)) return false;
            if (Side != Side.Any && (card.ControllerId == context.ControllerId) != (Side == Side.You)) return false;
            if (IsAboutCard && context.State.TryGetCard(card.CardId, out var moved) && moved.ZoneChangeCount == card.ZoneChangeCount + 1 && moved.Zone != ZoneType.Battlefield && !moved.IsHidden && !moved.IsFaceDown) return Matches(moved, context);
            var looks = card.Looks;
            if (AnyOf.Count > 0 && !AnyOf.Any(looks.HasType)) return false;
            if (!AllOf.All(looks.HasType) || NoneOf.Any(looks.HasType) || !FitsChosenType(looks.HasType, context.ChosenType)) return false;
            if (Kinds.Count > 0 && !Kinds.Any(k => k.MatchesSnapshot(card, context))) return false;
            if ((Colors.Count > 0 && !Colors.Any(looks.Colors.Contains)) || NotColors.Any(looks.Colors.Contains)) return false;
            if ((IsPermanentCard && !looks.IsPermanent) || (IsToken != null && context.State.GetCard(card.CardId).IsToken != IsToken)) return false;
            if (IsFaceDown != null && Cards.FaceDown.Is(card.Face) != IsFaceDown) return false;
            if (IsTapped != null && card.IsTapped != IsTapped) return false;
            if ((IsAttacking != null || IsBlocking != null) && !(IsAttacking == true && !card.Attacks.IsNone) && !(IsBlocking == true && card.IsBlocking)) return false;
            if (card.ManaValue < MinManaValue || card.ManaValue > MaxManaValue) return false;
            if (card.Power < MinPower || card.Power > MaxPower || card.Toughness > MaxToughness) return false;
            if ((WithKeyword != null && !looks.HasKeyword(WithKeyword)) || (WithoutKeyword != null && looks.HasKeyword(WithoutKeyword))) return false;
            if (Where == null) return true;
            var now = context.State.GetCard(card.CardId);
            return card.CastingOption == null ? Where(now, context) : now.WhenCastWith(card.CastingOption, () => Where(now, context));
        }

        /// <summary>For a spell that is about to be cast: looks at the face that is being cast, and not at the one that is up (601.3e).</summary>
        /// <param name="card">The card.</param>
        /// <param name="faceIndex">Its face.</param>
        /// <param name="context">Who asks.</param>
        /// <param name="manaValueWithX">The mana value once X has been chosen. Null counts X as 0.</param>
        internal bool MatchesSpell(CardInstance card, int faceIndex, EffectContext context, int? manaValueWithX = null)
        {
            if (manaValueWithX != null)
            {
                card.ValueAsSpell = manaValueWithX;
                try
                {
                    return MatchesSpell(card, faceIndex, context);
                }
                finally
                {
                    card.ValueAsSpell = null;
                }
            }
            return card.AsSpell(faceIndex, () => Matches(card, context));
        }

        /// <summary>When no type was chosen, nothing is of the chosen type, and nothing is of another one either.</summary>
        internal bool FitsChosenType(Func<string, bool> hasType, string chosenType) =>
            IsOfChosenType == null || (chosenType != null && hasType(chosenType) == IsOfChosenType);

        /// <summary>All matching cards in a zone, in turn order of the players they belong to.</summary>
        public IEnumerable<CardInstance> FindIn(ZoneType zone, EffectContext context)
        {
            var cards = zone == ZoneType.Stack
                ? context.State.Stack.Where(i => i.Kind == StackItemKind.Spell).Select(i => context.State.GetCard(i.SourceCardId))
                : context.State.LivingPlayers.SelectMany(p => p.GetZone(zone));
            return FindAmong(cards, context);
        }

        /// <summary>A card that was exiled face down has no characteristics (406.3).</summary>
        internal IEnumerable<CardInstance> FindAmong(IEnumerable<CardInstance> cards, EffectContext context) =>
            cards.Where(card => Matches(card, context) && !(card.Zone == ZoneType.Exile && card.IsHidden && AsksForLooks));

        private bool AsksForLooks => AnyOf.Count + AllOf.Count + Kinds.Count + Colors.Count > 0 || IsPermanentCard || MinManaValue > 0 || MinPower != null || MaxPower != null || MaxToughness != null || WithKeyword != null;

        public override string ToString() => Text;
    }

    /// <summary>The cards an effect works on.</summary>
    public sealed class CardSet
    {
        private readonly Func<EffectContext, IEnumerable<CardInstance>> _find;
        private readonly Func<EffectContext, IEnumerable<CardInstance>> _recall;

        /// <param name="text">For descriptions.</param>
        /// <param name="find">The cards that an effect can still do something to.</param>
        /// <param name="recall">The same cards including those that have moved on, if that makes a difference.</param>
        public CardSet(string text, Func<EffectContext, IEnumerable<CardInstance>> find, Func<EffectContext, IEnumerable<CardInstance>> recall = null)
        {
            Text = text;
            _find = find;
            _recall = recall ?? find;
        }

        public string Text { get; }

        /// <summary>For "creatures without flying" and other groups on the battlefield: who belongs to it.</summary>
        internal CardFilter Group { get; private set; }

        /// <summary>For "all cards from your graveyard" and "your hand": even with no cards there, all of them can be exiled.</summary>
        internal bool IsWhole { get; set; }

        /// <summary>Whether there is anything to do something to.</summary>
        internal bool IsThere(EffectContext context) => IsWhole || Find(context).Count > 0;

        /// <summary>A copy, so that the effect can move cards while going through them.</summary>
        public List<CardInstance> Find(EffectContext context) => _find(context).Where(c => !c.HasLeftGame).ToList();

        /// <summary>
        /// For questions about the cards, such as "its power" or "its controller". The answer is remembered even if
        /// the card is somewhere else by now, or was a token that no longer exists.
        /// </summary>
        public List<CardInstance> Recall(EffectContext context) => _recall(context).ToList();

        /// <summary>The card itself, unless it has changed zones since.</summary>
        public static CardSet Source => new CardSet("this", c => c.IsSourceStillThere ? new[] { c.Source } : Array.Empty<CardInstance>(), c => new[] { c.Source });

        public static CardSet Target(int index = 0) => new CardSet("target " + (index + 1), c =>
            index < c.Targets.Count && c.Targets[index].CardId is int id ? new[] { c.State.GetCard(id) } : Array.Empty<CardInstance>(),
            c => (c.TargetsThen ?? c.Targets) is var targets && index < targets.Count && targets[index].CardId is int id ? new[] { c.State.GetCard(id) } : Array.Empty<CardInstance>());

        /// <summary>The card that set off the trigger.</summary>
        public static CardSet TriggerCard => new CardSet("that card",
            c => c.IsTriggerCardStillThere ? new[] { c.Trigger.Card } : Array.Empty<CardInstance>(),
            c => c.Trigger?.Card != null ? new[] { c.Trigger.Card } : Array.Empty<CardInstance>());

        /// <summary>What did something to the card that set off the trigger: the blocker, or what dealt the damage.</summary>
        public static CardSet TriggerSource => new CardSet("that creature",
            c => c.Trigger?.IsSourceStillThere == true && c.Trigger.Source.Zone == ZoneType.Battlefield ? new[] { c.Trigger.Source } : Array.Empty<CardInstance>(),
            c => c.Trigger?.Source != null ? new[] { c.Trigger.Source } : Array.Empty<CardInstance>());

        /// <summary>The permanent that this Aura or Equipment is attached to, or was attached to when it left the battlefield.</summary>
        public static CardSet Attached => new CardSet("the attached permanent", c => FindHost(c, false), c => FindHost(c, true));

        /// <param name="c">What is attached is the source.</param>
        /// <param name="alsoIfGone">Also a permanent that left at the same moment as the source, or after it.</param>
        private static CardInstance[] FindHost(EffectContext c, bool alsoIfGone)
        {
            if (c.Source.AttachedToId is int id && c.State.TryGetCard(id, out var card)) return new[] { card };
            return c.Source.Zone != ZoneType.Battlefield && c.Source.LastKnown?.Host is (CardInstance host, int moves) && (alsoIfGone || host.ZoneChangeCount == moves) ? new[] { host } : Array.Empty<CardInstance>();
        }

        /// <summary>What was sacrificed as a cost or because an effect said so.</summary>
        internal static CardSet Sacrificed => new CardSet("the sacrificed permanent", _ => Array.Empty<CardInstance>(),
            c => c.Paid.Where(p => p.Kind == Cards.CostKind.Sacrifice).Select(p => c.State.GetCard(p.Card.CardId)).Distinct());

        /// <summary>The cards that were exiled as a cost, as long as they have not moved again.</summary>
        private static bool IsExile((Cards.CostKind Kind, CardSnapshot Card) paid) =>
            paid.Kind == Cards.CostKind.Exile || paid.Kind == Cards.CostKind.ExileFromGraveyard || paid.Kind == Cards.CostKind.ExilePermanent;

        private static IEnumerable<CardInstance> FindPaidExiles(EffectContext c) => c.Paid.Where(IsExile)
            .Where(p => c.State.TryGetCard(p.Card.CardId, out var card) && card.Zone == ZoneType.Exile && card.ZoneChangeCount == p.Card.ZoneChangeCount + 1).Select(p => c.State.GetCard(p.Card.CardId));

        /// <summary>What an earlier effect found, chose or created.</summary>
        public static CardSet Selected => new CardSet("those cards", c => c.Selected.Select(c.State.GetCard));

        /// <summary>For "the exiled card": what was exiled to pay for this ability, or else what other abilities of the same permanent have exiled.</summary>
        internal static CardSet ExiledWithSource => new CardSet("the exiled card", c => c.Item?.SourceSnapshot == null ? Cards.OracleParser.FindExiledWith(c)
            : c.Paid.Any(IsExile) ? FindPaidExiles(c) : Cards.OracleParser.FindExiledWith(c));

        public static CardSet All(CardFilter filter, ZoneType zone = ZoneType.Battlefield) =>
            new CardSet("all " + filter.Text, c => filter.FindIn(zone, c)) { Group = zone == ZoneType.Battlefield ? filter : null, IsWhole = true };

        public override string ToString() => Text;
    }

    /// <summary>The players an effect works on.</summary>
    public sealed class PlayerSet
    {
        private readonly Func<EffectContext, IEnumerable<PlayerState>> _find;

        public PlayerSet(string text, Func<EffectContext, IEnumerable<PlayerState>> find)
        {
            Text = text;
            _find = find;
        }

        public string Text { get; }

        /// <summary>In turn order, beginning with the active player, because that is how several players choose and act (101.4).</summary>
        public List<PlayerState> Find(EffectContext context)
        {
            var (first, all) = (context.State.ActivePlayerId, context.State.Players.Count);
            return _find(context).Where(p => !p.HasLost).OrderBy(p => (p.PlayerId - first + all) % all).ToList();
        }

        public static PlayerSet You => new PlayerSet("you", c => new[] { c.Controller });

        internal PlayerSet And(PlayerSet other) => new PlayerSet($"{Text} and {other.Text}", c => Find(c).Concat(other.Find(c)).Distinct());

        /// <summary>Inside "each player may ...": the one who does it right now, or all of them if they do it at the same time.</summary>
        internal static PlayerSet Deciding => new PlayerSet("the player who decides", c =>
            c.DecidingPlayers?.Select(c.State.GetPlayer) ?? (c.DecidingPlayerId is int id ? new[] { c.State.GetPlayer(id) } : Array.Empty<PlayerState>()));
        internal bool IsDeciding => Text == Deciding.Text;
        public static PlayerSet Everyone => new PlayerSet("each player", c => c.State.TurnOrderFrom(c.State.ActivePlayerId));
        public static PlayerSet Opponents => new PlayerSet("each opponent",
            c => c.State.TurnOrderFrom(c.State.ActivePlayerId).Where(p => p.PlayerId != c.ControllerId));

        public static PlayerSet Target(int index = 0) => new PlayerSet("target player", c =>
            index < c.Targets.Count && c.Targets[index].PlayerId is int id ? new[] { c.State.GetPlayer(id) } : Array.Empty<PlayerState>()) { TargetIndex = index };

        /// <summary>For "target player": which one of the targets that is. Null for everybody else.</summary>
        internal int? TargetIndex { get; private set; }

        /// <summary>The player in the event that set off the trigger, such as whoever cast the spell.</summary>
        public static PlayerSet TriggerPlayer => new PlayerSet("that player", c =>
            c.Trigger?.PlayerId is int id ? new[] { c.State.GetPlayer(id) } : Array.Empty<PlayerState>());

        /// <summary>The other player who has helped to pay for the spell in the event (702.132a).</summary>
        internal static PlayerSet Assistant => new PlayerSet("the player who helped to pay for it", c =>
            c.Trigger?.Item?.AssistantId is int id ? new[] { c.State.GetPlayer(id) } : Array.Empty<PlayerState>());

        /// <summary>For "an opponent chooses one": "that player" in the modes.</summary>
        internal static PlayerSet ModeChooser => new PlayerSet("the opponent who has chosen", c =>
            c.ModeChooserId is int id ? new[] { c.State.GetPlayer(id) } : Array.Empty<PlayerState>());

        /// <summary>For Curses. When the Aura has left, it is the player it was on.</summary>
        internal static PlayerSet Enchanted => new PlayerSet("enchanted player", c =>
            (c.Source.AttachedToPlayerId ?? c.Remember(c.Source).EnchantedPlayerId) is int id ? new[] { c.State.GetPlayer(id) } : Array.Empty<PlayerState>());

        public static PlayerSet ControllerOf(CardSet cards) =>
            new PlayerSet("controller of " + cards.Text, c => cards.Recall(c).Select(card => c.State.GetPlayer(c.Remember(card).ControllerId)).Distinct());

        /// <summary>For "that source's controller" after damage was prevented. For a source that is gone it is whoever controlled it last.</summary>
        internal static PlayerSet ControllerOfPreventedSource =>
            new PlayerSet("that source's controller", c => c.Prevented == null ? Array.Empty<PlayerState>() : new[] { c.State.GetPlayer(c.Prevented.ControllerId) });

        public static PlayerSet OwnerOf(CardSet cards) =>
            new PlayerSet("owner of " + cards.Text, c => cards.Recall(c).Select(card => c.State.GetPlayer(card.OwnerId)).Distinct());

        public override string ToString() => Text;
    }
}

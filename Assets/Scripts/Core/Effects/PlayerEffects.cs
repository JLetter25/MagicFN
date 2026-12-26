using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    // Effects on players and their hands and libraries.

    public sealed class DrawCards : Effect
    {
        private readonly PlayerSet _who;
        private readonly Amount _count;

        public DrawCards(PlayerSet who, Amount count)
        {
            _who = who;
            _count = count;
        }

        /// <summary>An empty library does not matter (121.3), but who can only draw one more card cannot choose to draw two (121.2b).</summary>
        internal override bool IsPossible(EffectContext context)
        {
            var players = _who.Find(context);
            return players.Count > 0 && players.All(p => context.State.CanDraw(p, Math.Max(0, _count.Evaluate(context))));
        }

        internal override bool IsForGroup => _who.IsDeciding;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            // Everybody's number is worked out before anybody draws.
            var draws = _who.Find(context).Select(p => (Player: p, Count: Math.Max(0, context.EvaluateFor(p, _count)))).ToList();
            foreach (var (player, count) in draws)
            {
                context.CurrentPlayerId = player.PlayerId;
                foreach (var request in Draws.Take(context, player.PlayerId, count)) yield return request;
            }
            // "That many" is the number that was asked for, also when something else happened instead of a draw.
            context.LastAmount = draws.Sum(d => d.Count);
        }
    }

    public sealed class DiscardCards : Effect
    {
        private readonly PlayerSet _who;
        private readonly Amount _count;

        /// <param name="who">Each of them chooses what to discard.</param>
        /// <param name="count">Null for the whole hand.</param>
        public DiscardCards(PlayerSet who, Amount count)
        {
            _who = who;
            _count = count;
        }

        internal override bool IsPossible(EffectContext context) => _count == null || _who.Find(context).Any(p => p.Hand.Count >= _count.Evaluate(context));
        internal override bool IsForGroup => _who.IsDeciding;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            // Everybody chooses before anybody discards.
            var discards = new List<(int PlayerId, List<int> CardIds)>();
            context.AmountByPlayer.Clear();
            foreach (var player in _who.Find(context))
            {
                var hand = player.Hand.ToList();
                var count = _count == null ? hand.Count : context.EvaluateFor(player, _count);
                var chosen = new List<CardInstance>();
                while (chosen.Count < Math.Min(count, player.Hand.Count))
                {
                    var left = hand.Except(chosen).ToList();
                    if (count >= hand.Count)
                    {
                        chosen.AddRange(left);
                        break;
                    }
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: discard a card ({count - chosen.Count} to go).", left, "Discard {0}");
                    yield return ask;
                    chosen.Add(context.State.GetCard(ask.CardId.Value));
                }
                discards.Add((player.PlayerId, chosen.Select(c => c.InstanceId).ToList()));
                context.AmountByPlayer[player.PlayerId] = chosen.Count;
            }
            context.LastAmount = discards.Sum(d => d.CardIds.Count);
            foreach (var (playerId, cardIds) in discards) foreach (var request in context.Game.DiscardByEffect(playerId, cardIds)) yield return request;
        }
    }

    public sealed class GainLife : SimpleEffect
    {
        private readonly PlayerSet _who;
        private readonly Amount _amount;

        public GainLife(PlayerSet who, Amount amount)
        {
            _who = who;
            _amount = amount;
        }

        /// <summary>Rule 119.7.</summary>
        internal override bool IsPossible(EffectContext context)
        {
            var players = _who.Find(context);
            return players.Count > 0 && players.All(context.State.CanGainLife);
        }

        internal override bool IsForGroup => _who.IsDeciding;

        protected override void Apply(EffectContext context)
        {
            foreach (var (player, amount) in _who.Find(context).Select(p => (p, Math.Max(0, context.EvaluateFor(p, _amount)))).ToList()) context.Game.ChangeLife(player.PlayerId, amount);
        }
    }

    public sealed class LoseLife : SimpleEffect
    {
        private readonly PlayerSet _who;
        private readonly Amount _amount;

        public LoseLife(PlayerSet who, Amount amount)
        {
            _who = who;
            _amount = amount;
        }

        internal override bool IsPossible(EffectContext context)
        {
            var players = _who.Find(context);
            return players.Count > 0 && players.All(p => !context.State.FindRules(RuleType.CannotLoseLife, p).Any());
        }

        internal override bool IsForGroup => _who.IsDeciding;
        internal override string DescribeForDeciding(EffectContext context) => _who.IsDeciding ? $"Lose {Math.Max(0, _amount.Evaluate(context))} life" : null;

        protected override void Apply(EffectContext context)
        {
            var losses = _who.Find(context).Select(p => (Player: p, p.Life, Amount: Math.Max(0, context.EvaluateFor(p, _amount)))).ToList();
            foreach (var (player, _, amount) in losses) context.Game.ChangeLife(player.PlayerId, -amount);
            // "The life lost this way" is what they really lost, which can be more or less than it was meant to be.
            context.LastAmount = losses.Sum(l => Math.Max(0, l.Life - l.Player.Life));
        }

        /// <summary>How much life one player would lose now.</summary>
        internal int CountForPlayer(EffectContext context, int playerId) => _who.Find(context).Where(p => p.PlayerId == playerId).Sum(p => Math.Max(0, context.EvaluateFor(p, _amount)));
    }

    public sealed class DealDamage : Effect
    {
        private readonly Amount _amount;
        private readonly int _targetIndex = -1;
        private readonly CardSet _cards;
        private readonly PlayerSet _players;

        /// <summary>To a target that may be a player or a permanent.</summary>
        public DealDamage(Amount amount, int targetIndex = 0)
        {
            _amount = amount;
            _targetIndex = targetIndex;
        }

        public DealDamage(Amount amount, CardSet cards, PlayerSet players = null)
        {
            _amount = amount;
            _cards = cards;
            _players = players;
        }

        /// <summary>How many targets are dealt the damage at the same time, from the first one on.</summary>
        internal int TargetCount { get; set; } = 1;

        /// <summary>What deals the damage. Normally the card itself.</summary>
        public CardSet From { get; internal set; }

        /// <summary>For "deals 4 damage to target creature and 2 damage to that creature's controller": the rest of it, which the same source deals at the same moment.</summary>
        internal DealDamage Together { get; set; }

        internal override string DescribeForDeciding(EffectContext context) => _players?.Text == PlayerSet.Deciding.Text && _cards == null ? $"Take {Math.Max(0, _amount.Evaluate(context))} damage" : null;

        /// <summary>For "Excess damage is dealt to that creature's controller instead."</summary>
        internal bool SpillsOver { get; set; }

        /// <summary>What a creature is dealt and what its controller is, when the excess goes to the controller. Both are dealt at the same time.</summary>
        internal static IEnumerable<(GameTarget Target, int Amount)> Spill(CardInstance source, CardInstance creature, int amount)
        {
            var enough = Math.Min(amount, Engine.ActionRules.GetLethalDamage(source, creature));
            return new[] { (GameTarget.Card(creature.InstanceId), enough), (GameTarget.Player(creature.ControllerId), amount - enough) }.Where(h => h.Item2 > 0);
        }

        internal override bool IsForGroup => _players?.IsDeciding == true && _cards == null && !SpillsOver;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var source = From == null ? context.Source : From.Recall(context).FirstOrDefault();
            if (source == null) yield break;
            var dealt = context.Game.DealDamage(source.InstanceId, Together == null ? FindHits(context, source) : FindHits(context, source).Concat(Together.FindHits(context, source)).ToList());
            if (context.State.IsMoveOpen) yield return null;
            // For "the damage dealt this way", which can be more or less than it was meant to be.
            context.LastAmount = dealt.Total;
        }

        /// <summary>How much a player would be dealt by it, if it does not have a target.</summary>
        internal int CountForPlayer(EffectContext context, int playerId) => (Together?.CountForPlayer(context, playerId) ?? 0) +
            (_targetIndex >= 0 || context.Source == null ? 0 : FindHits(context, context.Source).Where(h => h.Target.PlayerId == playerId).Sum(h => h.Amount));

        private IReadOnlyList<(GameTarget Target, int Amount)> FindHits(EffectContext context, CardInstance source)
        {
            if (context.DecidingPlayers != null && IsForGroup) return _players.Find(context).Select(p => (Target: GameTarget.Player(p.PlayerId), Amount: Math.Max(0, context.EvaluateFor(p, _amount)))).ToList();
            var amount = _amount.Evaluate(context);
            var targets = new List<GameTarget>();
            if (_targetIndex >= 0) targets.AddRange(context.Targets.Skip(_targetIndex).Take(TargetCount));
            if (_cards != null) targets.AddRange(_cards.Find(context).Select(c => GameTarget.Card(c.InstanceId)));
            if (_players != null) targets.AddRange(_players.Find(context).Select(p => GameTarget.Player(p.PlayerId)));
            return targets.Where(t => !t.IsNone).SelectMany(t => SpillsOver && t.CardId is int id ? Spill(source, context.State.GetCard(id), amount) : new[] { (t, amount) }).ToList();
        }
    }

    public sealed class AddMana : Effect
    {
        private readonly ManaType[] _mana;
        private readonly Amount _anyColor;

        public AddMana(params ManaType[] mana) => _mana = mana;

        /// <summary>For "add {R} for each ...".</summary>
        public Amount Times { get; internal set; }

        /// <summary>What can be chosen.</summary>
        public ManaType[] Colors { get; internal set; } = { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G };

        /// <summary>For "in any combination of its colors": only these can be chosen. Without a color there is no mana.</summary>
        internal CardSet ColorsOf { get; set; }

        /// <summary>For "that much mana of any one color".</summary>
        public bool IsOneColor { get; internal set; }

        /// <summary>For "until end of turn, you don't lose this mana as steps and phases end".</summary>
        public bool IsKept { get; internal set; }

        /// <summary>For "Spend this mana only to ...".</summary>
        public ManaRestriction Restriction { get; internal set; }

        /// <summary>That much mana, each of a color the player chooses.</summary>
        public AddMana(Amount anyColor)
        {
            _mana = Array.Empty<ManaType>();
            _anyColor = anyColor;
        }

        private ManaType[] FindColors(EffectContext context) => ColorsOf == null ? Colors : ColorsOf.Recall(context).SelectMany(o => o.Effective.Colors).Distinct().ToArray();

        internal override IEnumerable<IReadOnlyList<ComingMana>> FindMana(EffectContext context, ManaUnit like)
        {
            var colors = FindColors(context);
            var (times, count) = (Math.Max(0, Times?.Evaluate(context) ?? 1), colors.Length == 0 ? 0 : Math.Max(0, _anyColor?.Evaluate(context) ?? 0));
            var always = Enumerable.Repeat(_mana, times).SelectMany(m => m).Select(type => new[] { type }).ToList();
            var choices = count == 0 || !IsOneColor ? new[] { colors } : colors.Select(color => new[] { color });
            return choices.Select(choice => always.Concat(Enumerable.Repeat(choice, count)).Select(types => new ComingMana(like.As(types[0], Restriction, IsKept), types)).ToList());
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            // Mana that is kept is not lost at the end of each step, only at the end of the turn.
            for (var i = Times?.Evaluate(context) ?? 1; i > 0; i--) context.Game.AddMana(context.ControllerId, _mana, IsKept, Restriction);
            var colors = FindColors(context);
            var count = colors.Length == 0 ? 0 : _anyColor?.Evaluate(context) ?? 0;
            ManaType? same = null;
            for (var i = 0; i < count; i++)
            {
                if (same != null)
                {
                    context.Game.AddMana(context.ControllerId, new[] { same.Value }, IsKept, Restriction);
                    continue;
                }
                var ask = new ChoiceRequest(ChoiceType.Color, context.ControllerId, $"{context.Source.Name}: choose a color of mana.",
                    colors.Select(c => new ChoiceOption("{" + c + "}", value: (int)c)), context.Source.InstanceId);
                yield return ask;
                context.Game.AddMana(context.ControllerId, new[] { (ManaType)ask.Value }, IsKept, Restriction);
                if (IsOneColor) same = (ManaType)ask.Value;
            }
        }
    }

    public sealed class Mill : SimpleEffect
    {
        private readonly PlayerSet _who;
        private readonly Amount _count;

        /// <summary>For "from among them": the milled cards are found as <see cref="CardSet.Selected"/>.</summary>
        internal bool SelectsCards { get; set; }

        public Mill(PlayerSet who, Amount count)
        {
            _who = who;
            _count = count;
        }

        /// <summary>Nobody can choose to mill more cards than there are in the library (701.17b).</summary>
        internal override bool IsPossible(EffectContext context)
        {
            var players = _who.Find(context);
            return players.Count > 0 && players.All(p => p.Library.Count >= _count.Evaluate(context));
        }

        internal override bool IsForGroup => _who.IsDeciding;

        protected override void Apply(EffectContext context)
        {
            if (SelectsCards) context.Selected.Clear();
            var cards = _who.Find(context).SelectMany(player => player.Library.Take(context.Game.FindMillCount(player.PlayerId, context.EvaluateFor(player, _count)))).Select(c => c.InstanceId).ToList();
            context.Game.Mill(cards);
            if (SelectsCards) context.Selected.AddRange(cards);
        }
    }

    /// <summary>
    /// Finds cards in a library, puts them somewhere, and shuffles. The player may find less than they
    /// are allowed to, unless any card would do.
    /// </summary>
    public sealed class SearchLibrary : Effect
    {
        private readonly CardFilter _filter;
        private readonly ZoneType[] _destinations;

        /// <param name="filter">What can be found.</param>
        /// <param name="destinations">One per card that can be found, for example the battlefield and then the hand.</param>
        public SearchLibrary(CardFilter filter, params ZoneType[] destinations)
        {
            _filter = filter;
            _destinations = destinations;
        }

        /// <summary>Whose library. That player also makes the choice.</summary>
        public PlayerSet Who { get; internal set; } = PlayerSet.You;

        /// <summary>For "search target opponent's library": you search and choose, and what you find enters under your control.</summary>
        internal bool IsByYou { get; set; }

        /// <summary>For cards that enter the battlefield.</summary>
        public bool IsTapped { get; internal set; }

        /// <summary>For "if ..., put that card onto the battlefield instead": where else a card goes, or null to leave it.</summary>
        internal Func<CardInstance, EffectContext, ZoneType?> Instead { get; set; }

        /// <summary>For "two basic land cards that share a land type".</summary>
        internal bool MustShareLandType { get; set; }

        /// <summary>For "up to three cards".</summary>
        internal bool IsUpTo { get; set; }

        /// <summary>For a number that is different for each player: how many of the places count for one of them. Null for all.</summary>
        internal Func<PlayerState, int> Most { get; set; }

        /// <summary>
        /// For "each player may search their library": what each of them is asked right before the search, or null. Whoever wants to also chooses
        /// what they find before the next player decides (101.4, and the ruling for Noble Benefactor, 2008-04-01).
        /// </summary>
        private Question _question;
        private ICollection<PlayerState> _willing;

        /// <param name="question">For all players who may search.</param>
        /// <param name="willing">Gets those who do.</param>
        internal SearchLibrary Asking(Question question, ICollection<PlayerState> willing)
        {
            var copy = (SearchLibrary)MemberwiseClone();
            (copy._question, copy._willing) = (question, willing);
            return copy;
        }

        private static readonly string[] BasicLandTypes = { "Plains", "Island", "Swamp", "Mountain", "Forest" };

        /// <summary>The same search, but for as many cards as the number says for whoever searches. Null when that is not possible.</summary>
        internal Effect Times(Amount number) =>
            _destinations.Length != 1 || IsByYou || MustShareLandType || IsUpTo || Instead != null || Most != null ? null : new SearchForAmount(_filter, number, _destinations[0], IsTapped) { Who = Who };

        /// <summary>Who searches simply for "a card", without saying which kind, has to find one (rule 701.23d).</summary>
        private bool HasToFind => !IsUpTo && (_filter.Text == "card" || _filter.Text == "cards");
        internal override bool IsForGroup => Who.IsDeciding;

        private string Describe(ZoneType to) =>
            Instead != null ? "into your hand or onto the battlefield" : to == ZoneType.Battlefield ? "onto the battlefield" : to == ZoneType.Hand ? "into your hand" : to == ZoneType.Graveyard ? "into your graveyard" : to == ZoneType.Exile ? "into exile" : "on top of your library";

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            // Found first, because it may be the controller of the card that was selected before.
            var players = Who.Find(context).Select(p => (Player: p, Searcher: IsByYou ? context.Controller : p)).ToList();
            var searches = players.Where(p => Searching.IsPossible(context, p.Searcher, p.Player)).Select(p => (p.Player, p.Searcher, Found: new List<CardInstance>())).ToList();
            context.Selected.Clear();
            // Several players choose one after the other, and then all of it happens at the same time (701.23i and 101.4).
            foreach (var (player, searcher, found) in searches.ToList())
            {
                if (_question != null)
                {
                    var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{context.Source.Name}: {_question.For(context, player)}", context.Source.InstanceId);
                    yield return ask;
                    context.Game.Write($"{player.Name} says {(ask.IsYes ? "yes" : "no")} to {context.Source.Name}.");
                    if (ask.IsYes) _willing.Add(player);
                    else
                    {
                        searches.RemoveAll(s => s.Player == player);
                        players.RemoveAll(p => p.Player == player);
                        continue;
                    }
                }
                var most = Math.Min(_destinations.Length, Most?.Invoke(player) ?? _destinations.Length);
                bool Fits(CardInstance card) => _filter.Matches(card, context) && (!MustShareLandType || found.All(f => BasicLandTypes.Any(t => f.Face.HasType(t) && card.Face.HasType(t))));
                foreach (var request in Searching.Choose(context, player, searcher, i => $"{Wording.One(_filter.Text)} to put {Describe(_destinations[i])}", Fits, most, found, mustFind: HasToFind)) yield return request;
            }

            foreach (var (player, searcher, found) in searches) Searching.GiveAway(context, searcher, player, found);
            var places = searches.SelectMany(s => s.Found.Select((card, i) => (Card: card, To: Instead?.Invoke(card, context) ?? _destinations[i]))).ToList();
            List<int> GoingTo(ZoneType zone) => places.Where(p => p.To == zone).Select(p => p.Card.InstanceId).ToList();
            foreach (var request in context.Game.PutOntoBattlefieldTogether(GoingTo(ZoneType.Battlefield), card => searches.First(s => s.Found.Contains(card)).Searcher.PlayerId, IsTapped)) yield return request;
            foreach (var zone in places.Select(p => p.To).Distinct().Where(z => z != ZoneType.Battlefield && z != ZoneType.Library)) context.Game.MoveCards(GoingTo(zone), zone);
            context.Selected.AddRange(places.Select(p => p.Card.InstanceId));
            foreach (var (player, searcher, _) in searches) context.Game.ReportSearch(searcher.PlayerId, player.PlayerId);
            // Whoever may not search shuffles all the same.
            foreach (var (player, _) in players) context.Game.Shuffle(player.PlayerId);
            context.Game.MoveCards(GoingTo(ZoneType.Library), ZoneType.Library);
        }
    }

    /// <summary>Looks at the top cards and puts any of them on the bottom, or into the graveyard for surveil.</summary>
    public sealed class Scry : Effect
    {
        private readonly Amount _count;
        private readonly bool _isSurveil;

        public Scry(Amount count, bool isSurveil = false)
        {
            _count = count;
            _isSurveil = isSurveil;
        }

        public PlayerSet Who { get; internal set; } = PlayerSet.You;
        internal override bool IsForGroup => Who.IsDeciding;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var looks = new List<(PlayerState Player, int Seen, List<int> Away, List<int> Kept)>();
            foreach (var player in Who.Find(context).ToList())
            {
                var count = Math.Max(0, context.EvaluateFor(player, _count));
                if (count == 0) continue; // Then nobody scries or surveils at all (701.22b and 701.25c).
                if (!_isSurveil) count = context.Game.FindScryCount(player.PlayerId, count);
                else count += context.State.FindRules(Cards.RuleType.SurveilsMore, player).Sum(r => r.Ability.Rule.Number);
                var cards = player.Library.Take(count).ToList();
                var away = new List<int>();
                // All of them are looked at before anything is decided.
                var word = $"{context.Source.Name}, {(_isSurveil ? "surveil" : "scry")}";
                var all = $"From the top they are {string.Join(", ", cards.Select(c => c.Name))}.";
                foreach (var card in cards)
                {
                    var question = cards.Count == 1 ? $"{word}: {card.Name} is on top of your library. Where does it go?"
                        : $"{word} {cards.Count}: where does {card.Name} go? It is card {cards.IndexOf(card) + 1} of {cards.Count}. {all}";
                    var ask = ChoiceRequest.YesOrNo(player.PlayerId, question, card.InstanceId,
                        _isSurveil ? "Put it into your graveyard" : "Put it on the bottom", "Leave it on top")
                        .Showing(cards, c => cards.IndexOf(c) >= cards.IndexOf(card) ? null : !away.Contains(c.InstanceId) ? "stays on top" : _isSurveil ? "into the graveyard" : "to the bottom");
                    yield return ask;
                    if (ask.IsYes) away.Add(card.InstanceId);
                }
                var order = new List<int>();
                foreach (var request in CardOrders.Arrange(context, player, cards.Where(c => !away.Contains(c.InstanceId)), order)) yield return request;
                looks.Add((player, cards.Count, away, order));
            }

            // Several players decide one after the other, and then all cards move at the same time (701.22c).
            context.Game.MoveCards(looks.SelectMany(l => l.Away).ToList(), _isSurveil ? ZoneType.Graveyard : ZoneType.Library, toLibraryBottom: !_isSurveil);
            foreach (var look in looks) context.Game.ArrangeLibraryTop(look.Player.PlayerId, look.Kept);
            foreach (var (player, seen, away, _) in looks)
            {
                // It counts even with an empty library (701.22d and 701.25d).
                context.Game.Report(new TriggerEvent(_isSurveil ? TriggerType.Surveils : TriggerType.Scries) { PlayerId = player.PlayerId, Amount = seen });
                if (away.Count > 0 && !_isSurveil) context.Game.Report(new TriggerEvent(TriggerType.ScriesToBottom) { PlayerId = player.PlayerId, Amount = away.Count });
            }
        }
    }

    /// <summary>"Look at the top three cards of your library, then put them back in any order."</summary>
    public sealed class ArrangeTop : Effect
    {
        private readonly Amount _count;
        public ArrangeTop(Amount count) => _count = count;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var player = context.Controller;
            var order = new List<int>();
            foreach (var request in CardOrders.Arrange(context, player, player.Library.Take(Math.Max(0, _count.Evaluate(context))), order)) yield return request;
            context.Game.ArrangeLibraryTop(player.PlayerId, order);
        }
    }

    /// <summary>"As this enters, choose a card name."</summary>
    internal static class ChooseCardName
    {
        /// <summary>In front of the kind of card, such as "nonland", in <see cref="CardBehavior.ChoosesTypeFrom"/>.</summary>
        public const string Prefix = "card name: ";

        /// <summary>The kind for "a card name other than a basic land card name".</summary>
        public const string NoBasicLand = "other than a basic land card name";

        /// <summary>
        /// Offers the names of all cards that the player may know: what lies open anywhere, and the cards of their own deck. Names
        /// from other decks would tell what is in them, and names of tokens are not allowed. What opponents have on the battlefield comes first, and there what has activated abilities.
        /// </summary>
        public static ChoiceRequest CreateRequest(GameState state, int playerId, CardInstance card, string name, string kind)
        {
            bool IsKnown(CardInstance c) => !c.IsToken && !c.HasLeftGame && !c.IsEmblem && !c.IsHidden && !FaceDown.Is(c.Face) && (c.OwnerId == playerId || (c.Zone != ZoneType.Library && c.Zone != ZoneType.Hand));
            var words = kind == NoBasicLand ? Array.Empty<string>() : kind.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            bool Fits(CardCharacteristics side) => (kind != NoBasicLand || !(side.HasType("Basic") && side.HasType("Land"))) &&
                words.All(w => w.StartsWith("non", StringComparison.Ordinal) ? !side.HasType(Wording.Capitalize(w.Substring(3))) : side.HasType(Wording.Capitalize(w)));
            var names = state.Cards.Where(IsKnown).OrderBy(c => (c.ControllerId == playerId ? 4 : 0) + (c.Zone == ZoneType.Battlefield ? 0 : 2) + (c.Effective.Activated.Any() ? 0 : 1)).ThenBy(c => c.Name, StringComparer.Ordinal)
                .SelectMany(c => FindSides(c).Where(Fits).SelectMany(s => s.Names)).Distinct().DefaultIfEmpty(name).ToList();
            return new ChoiceRequest(ChoiceType.CardName, playerId, $"{name}: choose {(words.Length == 0 ? "a" : Wording.AddArticle(kind))} card name{(kind == NoBasicLand ? " " + kind : "")}.", names.Select(n => new ChoiceOption(n)), card.InstanceId);
        }

        /// <summary>
        /// What a card is now and each of its sides. The names of both halves, of the back and of an Adventure can be chosen as well, and only
        /// what that side is counts for it (201.4b to 201.4f).
        /// </summary>
        private static IEnumerable<CardCharacteristics> FindSides(CardInstance card) =>
            (card.CopiedFace == null ? Enumerable.Empty<CardCharacteristics>() : new[] { card.Face }).Concat(Enumerable.Range(0, Math.Max(1, card.Definition.CardFaces.Length)).Select(i => CardCharacteristics.Of(card.Definition, i)));

        public static IEnumerable<string> FindNames(CardInstance card) => FindSides(card).SelectMany(s => s.Names);
    }

    public sealed class ChooseCreatureType : Effect
    {
        /// <summary>For "other than Wall", or null.</summary>
        public string Except { get; internal set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var ask = CreateRequest(context.State, context.ControllerId, context.Source, context.Source.Name, Subtypes.CreatureTypes.Where(t => t != Except));
            yield return ask;
            context.ChosenType = ask.Answer.Label;
            context.Game.Write($"{context.Controller.Name} chooses {ask.Answer.Label} for {context.Source.Name}.");
        }

        /// <summary>
        /// There are hundreds of types, so the likely ones come first: those of the player's own cards, most frequent
        /// first, then those of other permanents, and then the rest in alphabetical order.
        /// </summary>
        /// <param name="state">The game.</param>
        /// <param name="playerId">Who chooses.</param>
        /// <param name="card">What the choice is for.</param>
        /// <param name="name">Its name, which is another one if it enters as a copy.</param>
        /// <param name="types">What can be chosen.</param>
        internal static ChoiceRequest CreateRequest(GameState state, int playerId, CardInstance card, string name, IEnumerable<string> types)
        {
            if (types.First().StartsWith(ChooseCardName.Prefix, StringComparison.Ordinal)) return ChooseCardName.CreateRequest(state, playerId, card, name, types.First().Substring(ChooseCardName.Prefix.Length));
            var isWalker = types.All(Subtypes.AllPlaneswalkerTypes.Contains);
            if (!isWalker && !types.All(Subtypes.IsCreatureType))
            {
                // Colors and card types. The colors of the deck come first.
                var isPair = types.All(t => ColorPair.Split(t).Count > 0);
                var isColor = isPair || types.All(t => ManaCost.TryParseColor(t, out _));
                var what = isPair ? "two colors" : isColor ? "a color" : types.Contains("Artifact") || types.Contains("Creature") ? "a card type" : "one";
                var deck = state.GetPlayer(playerId).CommanderColorIdentity;
                int CountInDeck(string type) => isPair ? ColorPair.Split(type).Count(c => deck.Contains(c.ToString())) : isColor && ManaCost.TryParseColor(type, out var color) && deck.Contains(color.ToString()) ? 1 : 0;
                return new ChoiceRequest(isColor ? ChoiceType.Color : ChoiceType.CreatureType, playerId, $"{name}: choose {what}.",
                    types.OrderByDescending(CountInDeck).Select(t => new ChoiceOption(t, value: ManaCost.TryParseColor(t, out var color) ? (int)color : 0)), card.InstanceId);
            }

            // All own cards count, wherever they are, so that the order says nothing about a hand or library.
            var own = CountTypes(state.Cards.Where(c => c.OwnerId == playerId && !c.HasLeftGame));
            var others = CountTypes(state.Battlefield);
            int In(Dictionary<string, int> counts, string type) => counts.TryGetValue(type, out var count) ? count : 0;
            var sorted = types.OrderByDescending(t => In(own, t)).ThenByDescending(t => In(others, t)).ThenBy(t => t, StringComparer.Ordinal);
            return new ChoiceRequest(ChoiceType.CreatureType, playerId, $"{name}: choose a {(isWalker ? "planeswalker" : "creature")} type.", sorted.Select(t => new ChoiceOption(t)), card.InstanceId);
        }

        private static Dictionary<string, int> CountTypes(IEnumerable<CardInstance> cards) =>
            cards.SelectMany(c => c.Face.Types).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
    }

    /// <summary>"Look at the top card of your library. If it's a creature card, you may reveal it and put it into your hand."</summary>
    public sealed class TakeTopCard : Effect
    {
        private readonly CardFilter _filter;
        public TakeTopCard(CardFilter filter) => _filter = filter;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var player = context.Controller;
            var card = player.Library.FirstOrDefault();
            context.Selected.Clear();
            if (card == null) yield break;
            context.Selected.Add(card.InstanceId);
            var options = new List<ChoiceOption> { new ChoiceOption("Leave it on top") };
            if (_filter.Matches(card, context)) options.Insert(0, new ChoiceOption("Reveal it and put it into your hand", value: 1));
            // The player gets to see the card even if there is nothing to decide.
            var ask = new ChoiceRequest(ChoiceType.YesOrNo, player.PlayerId, $"{context.Source.Name}: {card.Name} is on top of your library.", options, card.InstanceId) { IsAlwaysAsked = true };
            yield return ask;
            if (!ask.IsYes) yield break;
            context.Game.Write($"{player.Name} reveals {card.Name}.");
            context.Game.MoveCard(card.InstanceId, ZoneType.Hand);
        }
    }

    /// <summary>"Reveal cards from the top of your library until you reveal a creature card."</summary>
    public sealed class RevealUntil : Effect
    {
        private readonly CardFilter _filter;
        private readonly Amount _count;

        /// <param name="filter">What to look for.</param>
        /// <param name="count">How many of them.</param>
        public RevealUntil(CardFilter filter, Amount count)
        {
            _filter = filter;
            _count = count;
        }

        /// <summary>Where the cards go that were looked for: the hand or the battlefield.</summary>
        public ZoneType Destination { get; internal set; } = ZoneType.Hand;

        /// <summary>The other cards go to the bottom in a random order. Otherwise the library is shuffled.</summary>
        public bool PutsRestOnBottom { get; internal set; }

        /// <summary>For the battlefield.</summary>
        internal bool IsTapped { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var player = context.Controller;
            var count = _count.Evaluate(context);
            var found = new List<CardInstance>();
            var others = new List<CardInstance>();
            foreach (var card in player.Library.TakeWhile(_ => found.Count < count)) (_filter.Matches(card, context) ? found : others).Add(card);

            if (found.Count + others.Count > 0) context.Game.Write($"{player.Name} reveals {string.Join(", ", player.Library.Take(found.Count + others.Count).Select(c => c.Name))}.");
            if (Destination == ZoneType.Battlefield)
            {
                foreach (var request in context.Game.PutOntoBattlefieldTogether(found.Select(c => c.InstanceId).ToList(), _ => player.PlayerId, IsTapped)) yield return request;
            }
            else
            {
                foreach (var card in found) context.Game.MoveCard(card.InstanceId, Destination);
            }
            if (PutsRestOnBottom)
            {
                CardOrders.PutOnBottomAtRandom(context, others);
            }
            else
            {
                context.Game.Shuffle(player.PlayerId);
            }
        }
    }

    /// <summary>Looks at the top cards or reveals them, takes some of them, and puts the rest away.</summary>
    public sealed class TakeFromTop : Effect
    {
        private readonly Amount _count;
        private readonly CardFilter _filter;
        private readonly int _taken;

        /// <param name="count">How many cards to look at.</param>
        /// <param name="filter">What can be taken.</param>
        /// <param name="taken">How many of them. <see cref="int.MaxValue"/> for any number.</param>
        public TakeFromTop(Amount count, CardFilter filter, int taken)
        {
            _count = count;
            _filter = filter;
            _taken = taken;
        }

        /// <summary>The hand or the battlefield.</summary>
        public ZoneType Destination { get; internal set; } = ZoneType.Hand;

        /// <summary>Where the others go: the graveyard or the bottom of the library.</summary>
        public ZoneType Rest { get; internal set; } = ZoneType.Library;

        /// <summary>For "on the bottom of your library in a random order".</summary>
        internal bool IsRandom { get; set; }

        /// <summary>For "you may".</summary>
        public bool IsOptional { get; internal set; }

        /// <summary>For "put all creature cards revealed this way into your hand". There is nothing to choose.</summary>
        public bool TakesAll { get; internal set; }

        /// <summary>For "reveal the top four cards of your library". Without it only the player looks at them.</summary>
        public bool IsRevealed { get; internal set; }
        public bool IsTapped { get; internal set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var player = context.Controller;
            var cards = player.Library.Take(Math.Max(0, _count.Evaluate(context))).ToList();
            var taken = new List<CardInstance>();
            if (!IsRevealed) context.Game.LookAt(player.PlayerId, cards);
            else if (cards.Count > 0) context.Game.Write($"{player.Name} reveals {string.Join(", ", cards.Select(c => c.Name))}.");
            if (TakesAll) taken.AddRange(cards.Where(c => _filter.Matches(c, context)));
            for (var i = 0; i < _taken && !TakesAll; i++)
            {
                var options = cards.Except(taken).Where(c => _filter.Matches(c, context)).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: take {Wording.One(_filter.Text)} from {string.Join(", ", cards.Select(c => c.Name))}.",
                    options, "Take {0}", IsOptional ? "Take nothing" : null).Showing(cards, c => taken.Contains(c) ? "taken" : null);
                yield return ask;
                if (ask.CardId == null) break;
                taken.Add(context.State.GetCard(ask.CardId.Value));
            }
            if (Destination == ZoneType.Battlefield)
            {
                foreach (var request in context.Game.PutOntoBattlefieldTogether(taken.Select(c => c.InstanceId).ToList(), _ => player.PlayerId, IsTapped)) yield return request;
            }
            else
            {
                foreach (var card in taken) context.Game.MoveCard(card.InstanceId, Destination);
            }
            var rest = cards.Except(taken).ToList();
            if (IsRandom) CardOrders.PutOnBottomAtRandom(context, rest);
            else context.Game.MoveCards(rest.Select(c => c.InstanceId).ToList(), Rest, toLibraryBottom: Rest == ZoneType.Library);
        }
    }

    /// <summary>As on Chaos Warp: a permanent card on top of the library enters the battlefield, anything else stays.</summary>
    public sealed class RevealTopCard : Effect
    {
        private readonly PlayerSet _who;
        public RevealTopCard(PlayerSet who) => _who = who;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var player in _who.Find(context))
            {
                var card = player.Library.FirstOrDefault();
                if (card == null) continue;
                context.Game.Write($"{player.Name} reveals {card.Name}.");
                if (!card.Effective.IsPermanent) continue;
                foreach (var request in context.Game.PutOntoBattlefield(card.InstanceId, player.PlayerId, false)) yield return request;
            }
        }
    }

    public sealed class ShuffleLibrary : SimpleEffect
    {
        private readonly PlayerSet _who;
        public ShuffleLibrary(PlayerSet who) => _who = who;

        protected override void Apply(EffectContext context)
        {
            foreach (var player in _who.Find(context)) context.Game.Shuffle(player.PlayerId);
        }
    }

    /// <summary>"Skip your next turn", or your next untap step and the like.</summary>
    public sealed class SkipNext : SimpleEffect
    {
        private readonly PlayerSet _who;
        private readonly TurnStep? _step;

        /// <param name="who">Who skips it.</param>
        /// <param name="step">The step, or the beginning of combat for the whole combat phase. Null for a turn.</param>
        public SkipNext(PlayerSet who, TurnStep? step)
        {
            _who = who;
            _step = step;
        }

        public int Count { get; internal set; } = 1;

        protected override void Apply(EffectContext context)
        {
            foreach (var player in _who.Find(context)) context.Game.SkipNext(player.PlayerId, _step, Count);
        }
    }

    /// <summary>"For as long as you control this creature": what the other effect starts ends together with that, and does not even start after it (611.2b).</summary>
    public sealed class ForAsLongAs : Effect
    {
        private readonly Effect _effect;
        private readonly Func<CardInstance, int, bool> _isTrue;

        /// <param name="effect">What happens.</param>
        /// <param name="isTrue">Gets the permanent with the ability, as long as it is still the same, and whose ability it is.</param>
        public ForAsLongAs(Effect effect, Func<CardInstance, int, bool> isTrue)
        {
            _effect = effect;
            _isTrue = isTrue;
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var (source, changes, controllerId) = (context.Source, context.Source.ZoneChangeCount, context.ControllerId);
            bool IsOver() => source.Zone != ZoneType.Battlefield || source.ZoneChangeCount != changes || !_isTrue(source, controllerId);
            if (!context.IsSourceStillThere || IsOver()) yield break;

            var (before, rules) = (context.State.ContinuousEffects.ToList(), context.State.RuleEffects.ToList());
            foreach (var request in _effect.Run(context)) yield return request;
            foreach (var effect in context.State.ContinuousEffects.Except(before)) (effect.IsOver, effect.Duration) = (IsOver, Duration.Permanent);
            foreach (var rule in context.State.RuleEffects.Except(rules)) (rule.IsOver, rule.Duration) = (IsOver, Duration.Permanent);
        }
    }

    /// <summary>"End the turn."</summary>
    public sealed class EndTheTurn : Effect
    {
        private readonly string _question;

        /// <param name="question">What the player whose turn it is gets asked, or null when it just happens.</param>
        public EndTheTurn(string question) => _question = question;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            if (_question != null)
            {
                var ask = ChoiceRequest.YesOrNo(context.State.ActivePlayerId, $"{context.Source.Name}: {_question}", context.Source.InstanceId);
                yield return ask;
                if (!ask.IsYes) yield break;
            }
            context.Game.EndTurn();
        }
    }

    public sealed class AddExtraTurn : SimpleEffect
    {
        private readonly PlayerSet _who;
        public AddExtraTurn(PlayerSet who) => _who = who;

        /// <summary>What is said about "that turn", such as "During that turn, damage can't be prevented", by the sentence that says it.</summary>
        internal Dictionary<string, Action<EffectContext, ExtraTurn>> AsItBegins { get; } = new Dictionary<string, Action<EffectContext, ExtraTurn>>();

        protected override void Apply(EffectContext context)
        {
            foreach (var player in _who.Find(context))
            {
                context.Game.AddExtraTurn(player.PlayerId, turn =>
                {
                    foreach (var part in AsItBegins.Values) part(context, turn);
                });
            }
        }
    }
}

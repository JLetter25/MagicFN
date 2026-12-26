using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>One card, or one pile of cards, as it lies on the table.</summary>
    /// <remarks>
    /// A face-down card says nothing about which card it is, so whatever draws the table cannot give it away.
    /// </remarks>
    public sealed class TableCard
    {
        internal TableCard(int seatId, ZoneType zone, int count, IReadOnlyList<int> cardIds)
        {
            SeatId = seatId;
            OwnerId = seatId;
            Zone = zone;
            Count = count;
            CardIds = cardIds;
        }

        public int SeatId { get; }
        public ZoneType Zone { get; }

        /// <summary>Whose deck it is from, which decides what its back looks like.</summary>
        public int OwnerId { get; internal set; }

        /// <summary>
        /// Lies face down on the battlefield or the stack. Everybody sees its back there, and whoever may know what it is can look at it.
        /// </summary>
        public bool IsTurned { get; internal set; }

        /// <summary>The table shows its back, and not its picture.</summary>
        public bool ShowsBack => !IsFaceUp || IsTurned;

        /// <summary>What a card that shows its back really is, or nothing for whoever may not know it.</summary>
        public string NameUnderBack => IsTurned && Name.EndsWith(FaceDownNote, StringComparison.Ordinal) ? Name.Substring(0, Name.Length - FaceDownNote.Length) : "";
        private const string FaceDownNote = " (face down)";

        /// <summary>More than one for piles and for lands and the like that look the same.</summary>
        public int Count { get; private set; }

        /// <summary>The cards it stands for, with the visible one first. Empty when face down.</summary>
        public IReadOnlyList<int> CardIds { get; private set; }
        public bool IsFaceUp => CardIds.Count > 0;

        /// <summary>Selecting it shows its cards one by one: a graveyard, what is in exile, or the open hand of an opponent.</summary>
        public bool IsPile => Zone == ZoneType.Graveyard || Zone == ZoneType.Exile || _isHand;
        private bool _isHand;

        public string Name { get; internal set; } = "";
        public string TypeLine { get; internal set; } = "";
        public string Text { get; internal set; } = "";
        public string ManaCost { get; internal set; } = "";

        /// <summary>Power and toughness, loyalty or defense, or nothing.</summary>
        public string Stats { get; internal set; } = "";

        /// <summary>What is special about it now, such as "summoning sick" or "2 Charge".</summary>
        public IReadOnlyList<string> Notes { get; internal set; } = Array.Empty<string>();

        /// <summary>
        /// Why it is not what is printed on it, such as "+7/+7 from Gladiolus Amicitia, until end of turn", and which of its lines
        /// do nothing. Empty for a card that is just what it says.
        /// </summary>
        public IReadOnlyList<string> Reasons { get; internal set; } = Array.Empty<string>();

        /// <summary>The symbols of its abilities, only for permanents.</summary>
        public IReadOnlyList<AbilityMark> Marks { get; internal set; } = Array.Empty<AbilityMark>();

        /// <summary>True for an Aura, Equipment or the like that lies partly under the next card, to which it is attached.</summary>
        public bool IsTucked { get; internal set; }

        /// <summary>1 when a creature is stronger than what is printed on it, -1 when it is weaker or damaged, and otherwise 0.</summary>
        public int StatsTrend { get; internal set; }

        /// <summary>For lands, the colors of mana they make.</summary>
        public IReadOnlyCollection<ManaType> Colors { get; internal set; } = Array.Empty<ManaType>();
        public bool IsTapped { get; internal set; }
        public bool IsCommander { get; internal set; }

        /// <summary>For finding the card's image. Null when face down.</summary>
        public CardDefinition Definition { get; internal set; }
        public int ImageIndex { get; internal set; }

        internal static TableCard FaceDown(int seatId, ZoneType zone, int count = 1) =>
            new TableCard(seatId, zone, count, Array.Empty<int>());

        /// <summary>A part of several cards that share a place.</summary>
        internal TableCard Take(IReadOnlyList<int> cardIds)
        {
            var part = (TableCard)MemberwiseClone();
            (part.CardIds, part.Count) = (cardIds, cardIds.Count);
            return part;
        }

        /// <summary>A hand that lies open, as one pile with its first card on top.</summary>
        internal static TableCard PileUp(IReadOnlyList<TableCard> hand)
        {
            var top = hand[0];
            return new TableCard(top.SeatId, top.Zone, hand.Count, hand.SelectMany(c => c.CardIds).ToList())
            {
                Name = top.Name, TypeLine = top.TypeLine, Text = top.Text, ManaCost = top.ManaCost, Stats = top.Stats, Notes = top.Notes, Reasons = top.Reasons, StatsTrend = top.StatsTrend,
                Colors = top.Colors, IsCommander = top.IsCommander, Definition = top.Definition, ImageIndex = top.ImageIndex, OwnerId = top.OwnerId, _isHand = true
            };
        }

        /// <param name="state">The game.</param>
        /// <param name="seatId">Whose card it is.</param>
        /// <param name="cards">The card to show, and those that share its place.</param>
        /// <param name="viewerId">Who looks at it.</param>
        /// <param name="count">How many cards there are, if not all of them are known.</param>
        internal static TableCard FaceUp(GameState state, int seatId, IReadOnlyList<CardInstance> cards, int viewerId, int count = 0)
        {
            var card = cards[0];
            // The copy of a face-down creature is a 2/2 without a name as well, and must not show what it was made from either.
            if (Commander.Core.Cards.FaceDown.Is(card.Face) && !(card.IsFaceDown && card.IsKnownTo(viewerId))) return FaceDownCreature(state, seatId, card, viewerId);
            // Whoever controls it may look at it, and everybody at the end of the game, but it is still a 2/2 without abilities.
            var isTurned = card.IsFaceDown;
            var (picture, side) = card.Picture;
            return new TableCard(seatId, card.Zone, Math.Max(count, cards.Count), cards.Select(c => c.InstanceId).ToList())
            {
                OwnerId = card.OwnerId,
                IsTurned = isTurned && !state.IsGameOver,
                Name = isTurned ? card.GetFace(0).Name + FaceDownNote : card.Name,
                TypeLine = card.Face.TypeLine,
                Text = isTurned ? $"{(card.Face.HasType("Land") ? "A Forest" : "A 2/2 creature")}{(state.IsGameOver ? "" : " for the others")}. Under it: {card.GetFace(0).OracleText}" : card.Face.OracleText,
                ManaCost = card.Face.CostText,
                Stats = CardNotes.GetStats(card),
                Notes = CardNotes.Get(state, card, viewerId),
                Reasons = CardReasons.Get(state, card, viewerId),
                StatsTrend = CardNotes.GetStatsTrend(card),
                Marks = AbilitySymbols.Find(card),
                IsTucked = card.Zone == ZoneType.Battlefield && card.AttachedToId is int host && state.GetCard(host).Zone == ZoneType.Battlefield,
                Colors = GetColors(card),
                IsTapped = card.IsTapped,
                IsCommander = card.IsCommander,
                Definition = picture,
                ImageIndex = side < picture.ImageCount ? side : 0
            };
        }

        /// <summary>A face-down permanent or spell of somebody else. Only what everybody sees may be in here.</summary>
        private static TableCard FaceDownCreature(GameState state, int seatId, CardInstance card, int viewerId) => new TableCard(seatId, card.Zone, 1, new[] { card.InstanceId })
        {
            OwnerId = card.OwnerId,
            IsTurned = card.IsFaceDown,
            Name = card.Face.Name,
            TypeLine = card.Face.TypeLine,
            Text = card.Face.OracleText,
            Stats = CardNotes.GetStats(card),
            Notes = CardNotes.Get(state, card, viewerId),
            Reasons = CardReasons.Get(state, card, viewerId),
            StatsTrend = CardNotes.GetStatsTrend(card),
            Marks = AbilitySymbols.Find(card),
            Colors = GetColors(card),
            IsTapped = card.IsTapped,
            Definition = Commander.Core.Cards.FaceDown.GetPublicDefinition(card.Face)
        };

        private static IReadOnlyCollection<ManaType> GetColors(CardInstance card) => !card.Effective.HasType("Land") ? card.Effective.Colors
            : card.Effective.ManaOptions.SelectMany(o => o.Produces).Where(m => m != ManaType.C).Distinct().ToList();
    }

    /// <summary>What everyone can see of one player, and their hand if it is open.</summary>
    public sealed class SeatView
    {
        /// <summary>For a view that comes from another computer.</summary>
        internal SeatView(int playerId)
        {
            PlayerId = playerId;
        }

        internal SeatView(GameState state, PlayerState player, int viewerId)
        {
            var isHandOpen = player.PlayerId == viewerId || state.GetDecider(player.PlayerId) == viewerId; // Whoever controls a player sees what they see.
            var isRevealed = state.IsHandRevealed(player.PlayerId);
            var id = player.PlayerId;
            PlayerId = id;
            Name = player.Name;
            Life = player.Life;
            HasLost = player.HasLost;
            IsActive = state.TurnNumber > 0 && !state.IsGameOver && state.ActivePlayerId == id;
            IsDeciding = !state.IsGameOver && state.DeciderId == id;
            Details = GetDetails(state, player, isRevealed && !isHandOpen);

            TableCard Single(CardInstance card) => TableCard.FaceUp(state, id, new[] { card }, viewerId);
            CommandZone = player.CommandZone.Select(Single).ToList();
            Hand = player.Hand.Select(c => isHandOpen || isRevealed ? Single(c) : TableCard.FaceDown(id, ZoneType.Hand)).ToList();
            var seesTop = state.TopCardViews.Any(v => v.PlayerId == id && (v.ViewerId == null || v.ViewerId == viewerId || state.GetDecider(v.ViewerId.Value) == viewerId));
            Library = player.Library.Count == 0 ? null
                : seesTop ? TableCard.FaceUp(state, id, new[] { player.Library[0] }, viewerId, player.Library.Count) : TableCard.FaceDown(id, ZoneType.Library, player.Library.Count);
            Graveyard = Pile(state, id, player.Graveyard, viewerId);
            Exile = Pile(state, id, player.Exile, viewerId);

            Mana = FloatingMana.Find(state, player);

            // What is attached to something lies with it, also on the side of another player.
            var rows = player.Battlefield.Where(c => FindHost(state, c) == null).ToLookup(GetRow);
            IReadOnlyList<TableCard> Lay(MatArea row) => rows[row].SelectMany(c => WithAttachments(state, c)).GroupBy(c => FindLook(state, c, viewerId))
                .Select(g => TableCard.FaceUp(state, id, g.ToList(), viewerId)).ToList();
            FrontRow = Lay(MatArea.Creatures);
            SideRow = Lay(MatArea.Support);
            BackRow = Lay(MatArea.Lands);
        }

        private static MatArea GetRow(CardInstance card) => card.IsCreature || card.IsPlaneswalker || card.IsBattle ? MatArea.Creatures
            : card.Effective.HasType("Land") ? MatArea.Lands : MatArea.Support;

        /// <summary>
        /// Those with the same look share a place, because late in a game there are too many to show. Creatures only do that when they
        /// are tokens. What is attached, or has something attached, is always on its own.
        /// </summary>
        private static string FindLook(GameState state, CardInstance card, int viewerId)
        {
            if ((card.IsCreature && !card.IsToken) || card.IsPlaneswalker || card.IsBattle || FindHost(state, card) != null || state.Battlefield.Any(a => a.AttachedToId == card.InstanceId)) return "#" + card.InstanceId;
            var fights = (state.Combat?.Attackers ?? Enumerable.Empty<AttackingCreature>()).Where(a => a.CardId == card.InstanceId || a.BlockerIds.Contains(card.InstanceId))
                .Select(a => a.CardId == card.InstanceId ? "by " + string.Join(" ", a.BlockerIds) : "on " + a.CardId);
            return string.Join("|", new[] { card.IsFaceDown ? "back " + card.OwnerId : "", card.Name, card.IsTapped.ToString(), card.Face.TypeLine, card.Face.OracleText, CardNotes.GetStats(card) }.Concat(card.Effective.Colors.Select(c => c.ToString()))
                .Concat(card.Effective.Keywords).Concat(CardNotes.Get(state, card, viewerId)).Concat(CardReasons.Get(state, card, viewerId)).Concat(fights));
        }

        public int PlayerId { get; }
        public string Name { get; internal set; }
        public int Life { get; internal set; }
        public bool HasLost { get; internal set; }
        public bool IsActive { get; internal set; }
        public bool IsDeciding { get; internal set; }

        /// <summary>How many cards the player has in the hand and library.</summary>
        public string Sizes => $"Hand {Hand.Count}, Library {Library?.Count ?? 0}";

        /// <summary>Poison, commander damage, commander tax, other counters, what the player is or has, and a hand that is revealed.</summary>
        public string Details { get; internal set; }

        public IReadOnlyList<TableCard> CommandZone { get; internal set; }
        public IReadOnlyList<TableCard> Hand { get; internal set; }

        /// <summary>
        /// The hand as a pile, for the table of somebody else who may look at it. Null when it is hidden or empty. The hand of whoever
        /// has the table lies in front of them card by card, so theirs is not needed.
        /// </summary>
        public TableCard OpenHand => _openHand ?? (_openHand = Hand.Count > 0 && Hand.All(c => c.IsFaceUp) ? TableCard.PileUp(Hand) : null);
        private TableCard _openHand;

        /// <summary>Creatures, planeswalkers and battles. In every row, Auras and Equipment come right before what they are attached to.</summary>
        public IReadOnlyList<TableCard> FrontRow { get; internal set; }

        /// <summary>Artifacts and enchantments that are nothing of the others.</summary>
        public IReadOnlyList<TableCard> SideRow { get; internal set; }

        /// <summary>Lands.</summary>
        public IReadOnlyList<TableCard> BackRow { get; internal set; }

        /// <summary>All three rows.</summary>
        public IEnumerable<TableCard> Battlefield => FrontRow.Concat(SideRow).Concat(BackRow);

        /// <summary>The mana that was made and not spent yet, most of which is lost at the end of this part of the turn.</summary>
        public IReadOnlyList<FloatingMana> Mana { get; internal set; } = Array.Empty<FloatingMana>();

        /// <summary>What some of the mana may only be spent on, such as "red mana only to cast a creature spell".</summary>
        public IReadOnlyList<string> ManaLimits => Mana.Where(m => m.Limit.Length > 0).Select(m => $"{m.TypeName} mana {m.Limit}").Distinct().ToList();

        /// <summary>The same with other cards in the front row.</summary>
        internal SeatView With(IReadOnlyList<TableCard> frontRow)
        {
            var seat = (SeatView)MemberwiseClone();
            seat.FrontRow = frontRow;
            return seat;
        }

        /// <summary>
        /// The cards that are this player's own, for remembering what they had as they left the game. What they had only borrowed goes back to its owner,
        /// and is shown there.
        /// </summary>
        internal SeatView OnlyOwn(GameState state)
        {
            IReadOnlyList<TableCard> Keep(IReadOnlyList<TableCard> row)
            {
                var own = row.Select(c => c.Take(c.CardIds.Where(id => state.GetCard(id).OwnerId == PlayerId).ToList())).Where(c => c.Count > 0).ToList();
                // What was attached to a card that is not here any more lies by itself.
                foreach (var card in own) card.Notes = card.Notes.Where(n => !CardNotes.IsAboutCombat(n)).ToList();
                foreach (var card in own.Where(c => c.IsTucked && !own.Any(o => o.CardIds.Contains(state.GetCard(c.CardIds[0]).AttachedToId ?? -1)))) card.IsTucked = false;
                return own;
            }
            var seat = (SeatView)MemberwiseClone();
            (seat.FrontRow, seat.SideRow, seat.BackRow) = (Keep(FrontRow), Keep(SideRow), Keep(BackRow));
            return seat;
        }

        /// <summary>The same player with the cards of an earlier moment.</summary>
        internal SeatView WithCardsOf(SeatView earlier)
        {
            var seat = (SeatView)MemberwiseClone();
            (seat.CommandZone, seat.Hand, seat.Library, seat.Graveyard, seat.Exile) = (earlier.CommandZone, earlier.Hand, earlier.Library, earlier.Graveyard, earlier.Exile);
            (seat.FrontRow, seat.SideRow, seat.BackRow, seat._openHand) = (earlier.FrontRow, earlier.SideRow, earlier.BackRow, null);
            return seat;
        }

        /// <summary>These are piles, and null when empty.</summary>
        public TableCard Library { get; internal set; }
        public TableCard Graveyard { get; internal set; }
        public TableCard Exile { get; internal set; }

        /// <summary>The pile that can be looked through in this zone, as it is now. Null when there is none.</summary>
        public TableCard FindPile(ZoneType zone) => zone == ZoneType.Graveyard ? Graveyard : zone == ZoneType.Exile ? Exile : zone == ZoneType.Hand ? OpenHand : null;

        /// <summary>What to say above the cards of such a pile.</summary>
        /// <param name="isYours">Whether it is the pile of whoever looks at it.</param>
        public (string Title, string Text, string Help) DescribePile(ZoneType zone, bool isYours)
        {
            var owner = isYours ? "Your" : Name + "'s";
            switch (zone)
            {
                case ZoneType.Graveyard: return ("Graveyard", $"{owner} graveyard, the newest first", "Cards that were used, destroyed or discarded.");
                case ZoneType.Exile: return ("Exile", $"{owner} exiled cards, the newest first", "Cards that are out of the game, unless a card says something else.");
                default: return ("Hand", $"{owner} hand", isYours ? "Your own cards, while those of the player whom you control lie in front of you." : "You see these cards because a card in the game says so.");
            }
        }

        private static TableCard Pile(GameState state, int seatId, IReadOnlyList<CardInstance> cards, int viewerId)
        {
            if (cards.Count == 0) return null;
            // Cards that were exiled face down only count, except for whoever may look at them.
            var known = cards.Where(c => c.IsKnownTo(viewerId)).Reverse().ToList();
            return known.Count == 0 ? TableCard.FaceDown(seatId, cards[0].Zone, cards.Count) : TableCard.FaceUp(state, seatId, known, viewerId, cards.Count);
        }

        private static CardInstance FindHost(GameState state, CardInstance card) =>
            card.AttachedToId is int id && state.TryGetCard(id, out var host) && host.Zone == ZoneType.Battlefield ? host : null;

        private static IEnumerable<CardInstance> WithAttachments(GameState state, CardInstance host) =>
            state.Battlefield.Where(c => c.AttachedToId == host.InstanceId).SelectMany(c => WithAttachments(state, c)).Append(host);

        /// <summary>The most letters of a commander's name while there are several.</summary>
        private const int MostName = 13;

        /// <param name="showsHand">For a hand that everybody may see, because the table has no place for the cards in it.</param>
        private static string GetDetails(GameState state, PlayerState player, bool showsHand)
        {
            var details = new List<string>();
            if (player.ControlledById is int other) details.Add($"Controlled by {state.GetPlayer(other).Name}");
            if (player.NextControl is TurnControl next) details.Add($"{state.GetPlayer(next.ControllerId).Name} controls the next {(next.IsOnlyForCombat ? "combat" : "turn")}");
            // What can end the game comes first, and numbers before names, because a small label cannot show everything.
            if (player.PoisonCounters > 0) details.Add($"Poison {player.PoisonCounters}");
            var damage = player.CommanderDamageReceivedByCardId.Where(d => d.Value > 0).OrderByDescending(d => d.Value).ToList();
            if (damage.Count == 1) details.Add($"{damage[0].Value} damage from {GetShortName(state, damage[0].Key)}");
            else if (damage.Count > 1) details.Add($"{string.Join(" / ", damage.Select(d => d.Value))} damage from {string.Join(" / ", damage.Select(d => Wording.Shorten(GetShortName(state, d.Key), MostName)))}");
            details.AddRange(player.CommanderTaxByCardId.Where(t => t.Value > 0)
                .Select(t => player.CommanderTaxByCardId.Count == 1 ? $"Tax {t.Value}" : $"Tax {t.Value} on {GetShortName(state, t.Key)}"));
            var away = state.Cards.Where(c => c.Zone == ZoneType.PhasedOut && c.ControllerId == player.PlayerId && !c.HasLeftGame).ToList();
            if (away.Count > 0) details.Add(away.Count < 3 ? $"Phased out: {string.Join(" / ", away.Select(c => c.Name))}" : $"Phased out {away.Count}");
            var hidden = player.Exile.Count(c => c.IsHidden);
            if (hidden > 0) details.Add($"Exiled face down {hidden}");
            // How much mana there is has a place of its own. This is only for what it may be spent on.
            details.AddRange(player.Counters.Where(c => c.Value > 0).OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{char.ToUpperInvariant(c.Key[0])}{c.Key.Substring(1)} {c.Value}"));
            if (state.MonarchId == player.PlayerId) details.Add("Monarch");
            if (state.InitiativeId == player.PlayerId) details.Add("Initiative");
            if (Dungeons.FindRoom(player) is DungeonRoom room) details.Add($"In {room.Name}, {Dungeons.Find(player).Name}");
            if (player.HasCitysBlessing) details.Add("City's blessing");
            if (player.HasEnduringStory) details.Add("Enduring story");
            details.AddRange(state.Battlefield.Where(c => c.AttachedToPlayerId == player.PlayerId).Select(c => $"Enchanted by {c.Name}"));
            if (state.IsNight is bool isNight) details.Add(isNight ? "Night" : "Day");
            if (player.Speed > 0) details.Add($"Speed {player.Speed}");
            if (player.TimesTempted > 0) details.Add($"Tempted by the Ring {player.TimesTempted}");
            if (showsHand && player.Hand.Count > 0) details.Add("Hand: " + string.Join(" / ", player.Hand.Select(c => c.Name)));
            return string.Join(", ", details);
        }

        /// <summary>"Krenko" for "Krenko, Mob Boss", and "Kodama" for "Kodama of the North Tree".</summary>
        private static string GetShortName(GameState state, int cardId) =>
            state.GetCard(cardId).Name.Split(new[] { ",", " of the ", " the " }, StringSplitOptions.None)[0];
    }

    /// <summary>A spell or ability that waits to happen, in words.</summary>
    public sealed class TableStackItem
    {
        public TableStackItem(int playerId, bool isSpell, string text)
        {
            PlayerId = playerId;
            IsSpell = isSpell;
            Text = text;
        }

        internal TableStackItem(GameState state, StackItem item, int viewerId)
            : this(item.ControllerId, item.Kind == StackItemKind.Spell, item.Describe() + DescribeTargets(state, item, viewerId) + (item.DescribeModes() is var modes && modes.Length > 0 ? ": " + modes : "")) { }

        public int PlayerId { get; }

        /// <summary>False for an ability.</summary>
        public bool IsSpell { get; }
        public string Text { get; }

        /// <summary>For example " on your Bear" for a spell. Goes after what the spell or ability is.</summary>
        internal static string DescribeTargets(GameState state, StackItem item, int viewerId)
        {
            var targets = item.Targets.Where(t => !t.IsNone).Select(t => (IsYours(t) ? "your " : "") + CardNotes.NameOf(state, t, viewerId)).ToList();
            if (targets.Count == 0) return "";
            var names = string.Join(" and ", targets);
            return item.Kind == StackItemKind.Spell ? " on " + names : $" (target: {names})";

            bool IsYours(GameTarget target) => target.CardId is int id && state.TryGetCard(id, out var card) &&
                (card.Zone == ZoneType.Battlefield || card.Zone == ZoneType.Stack ? card.ControllerId : card.OwnerId) == viewerId;
        }
    }

    /// <summary>The whole table as one player may see it.</summary>
    public sealed class TableView
    {
        /// <summary>For a view that comes from another computer.</summary>
        internal TableView(IReadOnlyList<SeatView> seats, IReadOnlyList<TableCard> stack, IReadOnlyList<TableStackItem> stackItems)
        {
            Seats = seats;
            Stack = stack;
            StackItems = stackItems;
        }

        /// <param name="state">The game.</param>
        /// <param name="viewerId">Who looks at it. Only their hand is open.</param>
        public TableView(GameState state, int viewerId)
        {
            Seats = state.Players.Select(p => new SeatView(state, p, viewerId)).ToList();
            Stack = state.Stack.Where(i => i.Kind == StackItemKind.Spell && state.TryGetCard(i.SourceCardId, out _))
                .Select(i => TableCard.FaceUp(state, i.ControllerId, new[] { state.GetCard(i.SourceCardId) }, viewerId)).ToList();
            StackItems = state.Stack.Select(i => new TableStackItem(state, i, viewerId)).ToList();
            NearSeat = viewerId;
        }

        /// <summary>By player ID.</summary>
        public IReadOnlyList<SeatView> Seats { get; private set; }

        internal TableView With(IReadOnlyList<SeatView> seats)
        {
            var view = (TableView)MemberwiseClone();
            view.Seats = seats;
            return view;
        }

        /// <summary>The player whose cards lie in front of whoever looks: their own, or those of a player that they control (724).</summary>
        public int NearSeat { get; internal set; }

        /// <summary>The spells on the stack. The last one resolves first. Abilities have no card to show.</summary>
        public IReadOnlyList<TableCard> Stack { get; }

        /// <summary>All of the stack in words, also the abilities. The last one happens first.</summary>
        public IReadOnlyList<TableStackItem> StackItems { get; }
    }
}

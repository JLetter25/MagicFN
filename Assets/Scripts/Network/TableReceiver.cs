using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;

namespace Commander.Network
{
    /// <summary>What a guest knows about the game at one moment.</summary>
    internal sealed class TableNews
    {
        public int Revision;
        public TableView View;
        public Dictionary<int, TableCard> InPiles;
        public TurnPart? Part;
        public bool IsOver;
        public string Prompt;
        public string Explanation;
        public string Outcome;

        /// <summary>Empty when the game waits for nobody else.</summary>
        public string WaitingFor;
        public TableCard TopOfStack;
        public List<TableArrow> Arrows;
        public List<SoundType> Sounds;
        public List<TableEvent> Events;
        public List<string> Log;
        public bool IsWaitingForYou;
        public bool IsResponding;

        /// <summary>In seconds, and below 0 when no time is running.</summary>
        public float ResponseLeft;
        public float ResponseTime;
        public float TurnTimeLeft;
        public int TimeOutsLeft;
        public DecisionType Decision;
        public int? QuestionId;
        public string MainButton;
        public string SecondButton;
        public List<TableAction> Answers;
        public List<TableAction> Plays;
        public List<TableAction> Mana;
        public Dictionary<TableAction, TableCard> AnswerCards;

        /// <summary>The number of each offer, for telling the host which one was chosen.</summary>
        public Dictionary<TableAction, int> Offers;
        public CombatChoice Combat;
        public List<ShownCard> ShownCards;
        public TableStats Stats;

        /// <summary>Why cards cannot be played, by card.</summary>
        public Dictionary<int, string> PlayProblems;

        /// <summary>What cannot be answered now, and by card which abilities cannot be used.</summary>
        public List<ActionDetails> ClosedAnswers;
        public Dictionary<int, IReadOnlyList<ActionDetails>> ClosedActions;
    }

    /// <summary>Understands what a <see cref="TableSender"/> has written. Each connection needs a new one.</summary>
    internal sealed class TableReceiver
    {
        private sealed class Face
        {
            public string Name;
            public string TypeLine;
            public string Text;
            public string ManaCost;
            public CardDefinition Definition;
            public int ImageIndex;
        }

        private readonly List<Face> _faces = new List<Face>();
        private readonly List<string> _log = new List<string>();
        private MessageReader _reader;

        public TableNews Read(MessageReader reader)
        {
            _reader = reader;
            var news = new TableNews { Revision = reader.ReadInt32() };
            ReadView(news);
            ReadSituation(news);
            ReadOffers(news);
            ReadCombat(news);
            var players = news.View.Seats.Count;
            news.Stats = new TableStats(ReadStats(players), ReadStats(players), ReadStats(players));
            return news;
        }

        private IReadOnlyList<PlayerStats> ReadStats(int players) => Enumerable.Range(0, players).Select(_ =>
        {
            var numbers = _reader.ReadList(_reader.ReadInt32);
            if (numbers.Count != PlayerStats.Kinds.Count) throw new InvalidDataException("The numbers of a player are wrong.");
            return new PlayerStats(numbers);
        }).ToList();

        private void ReadView(TableNews news)
        {
            var count = _reader.ReadInt32();
            if (count < 1 || count > Core.Engine.GameEngine.MaximumPlayers) throw new InvalidDataException("The number of players is wrong.");
            var seats = Enumerable.Range(0, count).Select(ReadSeat).ToList();
            var stack = _reader.ReadList(ReadCard);
            var items = _reader.ReadList(() => new TableStackItem(_reader.ReadInt32(), _reader.ReadBoolean(), _reader.ReadString()));
            news.View = new TableView(seats, stack, items);
            news.InPiles = new Dictionary<int, TableCard>();
            foreach (var card in _reader.ReadList(ReadCard).Concat(seats.SelectMany(s => s.Hand)).Where(c => c.IsFaceUp)) news.InPiles[card.CardIds[0]] = card;
            var near = _reader.ReadInt32();
            if (near < 0 || near >= count) throw new InvalidDataException("There is no such player.");
            news.View.NearSeat = near;
        }

        private SeatView ReadSeat(int playerId) => new SeatView(playerId)
        {
            Name = _reader.ReadString(),
            Life = _reader.ReadInt32(),
            HasLost = _reader.ReadBoolean(),
            IsActive = _reader.ReadBoolean(),
            IsDeciding = _reader.ReadBoolean(),
            Details = _reader.ReadString(),
            CommandZone = _reader.ReadList(ReadCard),
            Hand = _reader.ReadList(ReadCard),
            FrontRow = _reader.ReadList(ReadCard),
            SideRow = _reader.ReadList(ReadCard),
            BackRow = _reader.ReadList(ReadCard),
            Mana = _reader.ReadList(() => new FloatingMana((ManaType)_reader.ReadByte(), _reader.ReadInt32(), _reader.ReadString(), _reader.ReadBoolean())),
            Library = ReadOptionalCard(),
            Graveyard = ReadOptionalCard(),
            Exile = ReadOptionalCard()
        };

        private TableCard ReadOptionalCard() => _reader.ReadBoolean() ? ReadCard() : null;

        private TableCard ReadCard()
        {
            var card = new TableCard(_reader.ReadByte(), (ZoneType)_reader.ReadByte(), _reader.ReadInt32(), _reader.ReadList(_reader.ReadInt32));
            if (!card.IsFaceUp) return card;
            card.OwnerId = _reader.ReadByte();
            card.IsTurned = _reader.ReadBoolean();
            var face = ReadFace();
            card.Name = face.Name;
            card.TypeLine = face.TypeLine;
            card.Text = face.Text;
            card.ManaCost = face.ManaCost;
            card.Definition = face.Definition;
            card.ImageIndex = face.ImageIndex;
            card.Stats = _reader.ReadString();
            card.Notes = _reader.ReadList(_reader.ReadString);
            card.Reasons = _reader.ReadList(_reader.ReadString);
            card.StatsTrend = _reader.ReadByte() - 1;
            card.Marks = _reader.ReadList(() => new AbilityMark(ReadSymbol(), _reader.ReadBoolean()));
            card.IsTucked = _reader.ReadBoolean();
            card.Colors = _reader.ReadList(() => (ManaType)_reader.ReadByte());
            card.IsTapped = _reader.ReadBoolean();
            card.IsCommander = _reader.ReadBoolean();
            return card;
        }

        private AbilitySymbol ReadSymbol()
        {
            var number = _reader.ReadByte();
            return number < AbilitySymbols.All.Count ? AbilitySymbols.All[number] : throw new InvalidDataException("There is no such symbol.");
        }

        private Face ReadFace()
        {
            var number = _reader.ReadInt32();
            if (number < 0 || number > _faces.Count) throw new InvalidDataException("A card is missing.");
            if (number < _faces.Count) return _faces[number];
            var face = new Face { Name = _reader.ReadString(), TypeLine = _reader.ReadString(), Text = _reader.ReadString(), ManaCost = _reader.ReadString() };
            var id = _reader.ReadString();
            var image = _reader.ReadString();
            face.ImageIndex = _reader.ReadByte();
            face.Definition = CreateDefinition(id, face, image);
            _faces.Add(face);
            return face;
        }

        /// <summary>Only what the table needs to find the image. Images come from Scryfall and not from the host.</summary>
        private static CardDefinition CreateDefinition(string id, Face face, string image)
        {
            var definition = new CardDefinition { Id = id, Name = face.Name, TypeLine = face.TypeLine, OracleText = face.Text, ManaCost = face.ManaCost };
            var uris = image.Length == 0 ? null : new CardImageUris { Png = image, ArtCrop = image.Replace("/png/", "/art_crop/").Replace(".png", ".jpg") };
            if (face.ImageIndex == 0) definition.ImageUris = uris;
            else definition.CardFaces = Enumerable.Range(0, face.ImageIndex + 1).Select(i => new CardFace { ImageUris = i == face.ImageIndex ? uris : null }).ToArray();
            return definition;
        }

        private void ReadSituation(TableNews news)
        {
            news.Part = (TurnPart?)_reader.ReadOptional();
            news.IsOver = _reader.ReadBoolean();
            news.Prompt = _reader.ReadString();
            news.Explanation = _reader.ReadString();
            news.Outcome = _reader.ReadString();
            news.WaitingFor = _reader.ReadString();
            news.TopOfStack = ReadOptionalCard();
            news.Arrows = _reader.ReadList(() => new TableArrow((TableArrowKind)_reader.ReadByte(), _reader.ReadInt32(), _reader.ReadOptional(), _reader.ReadOptional()));
            news.Sounds = _reader.ReadList(() => (SoundType)_reader.ReadByte());
            news.Events = _reader.ReadList(ReadEvent);
            _log.AddRange(_reader.ReadList(_reader.ReadString));
            news.Log = _log;
            news.IsWaitingForYou = _reader.ReadBoolean();
            news.IsResponding = _reader.ReadBoolean();
            news.ResponseLeft = _reader.ReadSingle();
            news.ResponseTime = _reader.ReadSingle();
            news.TurnTimeLeft = _reader.ReadSingle();
            news.TimeOutsLeft = _reader.ReadInt32();
        }

        private TableEvent ReadEvent() => new TableEvent((TableEventKind)_reader.ReadByte(), _reader.ReadByte())
        {
            Card = ReadOptionalCard(), TargetCard = ReadOptionalCard(), TargetPlayerId = _reader.ReadOptional(),
            FromZone = (ZoneType)_reader.ReadByte(), ToZone = (ZoneType)_reader.ReadByte(), Amount = _reader.ReadInt32(), Text = _reader.ReadString(),
            IsCombat = _reader.ReadBoolean(), IsRoutine = _reader.ReadBoolean(), Chance = _reader.ReadBoolean() ? ReadChance() : null
        };

        private TableChance ReadChance()
        {
            var chance = new TableChance(_reader.ReadInt32(), _reader.ReadList(() => new ChancePiece(_reader.ReadInt32(), _reader.ReadBoolean())), _reader.ReadList(_reader.ReadInt32))
            {
                CalledHeads = ReadAnswer(), HasWon = ReadAnswer(), IsChange = _reader.ReadBoolean()
            };
            var isRight = chance.Pieces.Count > 0 && (chance.IsCoin ? chance.Results.Count == 0 : chance.Results.Count > 0);
            return isRight ? chance : throw new InvalidDataException("A coin or a die is wrong.");
        }

        private bool? ReadAnswer() => _reader.ReadOptional() is int number ? number != 0 : (bool?)null;

        private void ReadOffers(TableNews news)
        {
            news.Decision = (DecisionType)(_reader.ReadOptional() ?? 0);
            news.QuestionId = _reader.ReadOptional();
            news.MainButton = _reader.ReadString();
            news.SecondButton = _reader.ReadString();
            var answers = _reader.ReadInt32();
            var plays = _reader.ReadInt32();
            var offers = _reader.ReadList(() => new TableAction(_reader.ReadString(), null, _reader.ReadOptional(), _reader.ReadOptional(), _reader.ReadBoolean())
            {
                IsAbility = _reader.ReadBoolean(), QuestionId = news.QuestionId, FindDetails = _reader.ReadBoolean() ? Keep(ReadDetails()) : null
            });
            if (answers < 0 || plays < 0 || (long)answers + plays > offers.Count) throw new InvalidDataException("The offers are wrong.");
            news.Offers = offers.Select((offer, i) => (offer, i)).ToDictionary(p => p.offer, p => p.i);
            news.Answers = offers.Take(answers).ToList();
            news.Plays = offers.Skip(answers).Take(plays).ToList();
            news.Mana = offers.Skip(answers + plays).ToList();
            news.AnswerCards = news.Answers.ToDictionary(a => a, _ => ReadOptionalCard());
            news.ShownCards = _reader.ReadList(() => new ShownCard(ReadCard(), _reader.ReadString(), _reader.ReadBoolean()));
            if (news.ShownCards.Any(s => !s.Card.IsFaceUp)) throw new InvalidDataException("A card to look at is face down.");
            news.PlayProblems = ReadReasons();
            news.ClosedAnswers = _reader.ReadList(ReadDetails);
            news.ClosedActions = new Dictionary<int, IReadOnlyList<ActionDetails>>();
            foreach (var (id, closed) in _reader.ReadList(() => (_reader.ReadInt32(), _reader.ReadList(ReadDetails)))) news.ClosedActions[id] = closed;
        }

        private static Func<ActionDetails> Keep(ActionDetails details) => () => details;

        private ActionDetails ReadDetails() => new ActionDetails(_reader.ReadString(), _reader.ReadString(), _reader.ReadString(), _reader.ReadString(), _reader.ReadString(), _reader.ReadString(),
            _reader.ReadList(() => (Card: _reader.ReadOptional(), Player: _reader.ReadOptional())).Where(t => t.Card != null || t.Player != null)
                .Select(t => t.Player is int player ? GameTarget.Player(player) : GameTarget.Card(t.Card.Value)).ToList());

        private void ReadCombat(TableNews news)
        {
            if (!_reader.ReadBoolean()) return;
            var isAttack = _reader.ReadBoolean();
            var possible = _reader.ReadList(ReadPair);
            var start = _reader.ReadList(ReadPair);
            var most = new Dictionary<int, int>();
            foreach (var (creature, number) in _reader.ReadList(() => (_reader.ReadInt32(), _reader.ReadInt32()))) most[creature] = number;
            var facts = _reader.ReadList(() => new CombatFact(TableSender.ReadTarget(_reader), _reader.ReadString())
            {
                Note = _reader.ReadString(), Damage = _reader.ReadInt32(), IsYoursToBlock = _reader.ReadBoolean(), IsAttackingYou = _reader.ReadBoolean()
            });
            var reasons = ReadReasons();
            news.Combat = new CombatChoice(new CombatPicks(isAttack, possible, start, most), facts, id => reasons.TryGetValue(id, out var reason) ? reason : null);
        }

        private Dictionary<int, string> ReadReasons()
        {
            var reasons = new Dictionary<int, string>();
            foreach (var (id, reason) in _reader.ReadList(() => (_reader.ReadInt32(), _reader.ReadString()))) reasons[id] = reason;
            return reasons;
        }

        private (int, GameTarget) ReadPair() => (_reader.ReadInt32(), TableSender.ReadTarget(_reader));
    }
}

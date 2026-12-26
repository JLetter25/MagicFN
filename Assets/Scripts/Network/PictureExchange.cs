using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Commander.Table3D;

namespace Commander.Network
{
    /// <summary>The own pictures of players that one computer has, by their hash.</summary>
    internal sealed class PictureShelf
    {
        private readonly Dictionary<(StyleKind, string), OwnPicture> _pictures = new Dictionary<(StyleKind, string), OwnPicture>();

        public OwnPicture Find(StyleKind kind, string hash) => hash != null && _pictures.TryGetValue((kind, hash), out var picture) ? picture : null;
        public void Add(OwnPicture picture) => _pictures[(picture.Kind, picture.Hash)] = picture;

        /// <summary>Lets go of all others, so that nobody can fill the memory with ever new ones.</summary>
        public void Keep(IEnumerable<(StyleKind, string)> needed)
        {
            var kept = new HashSet<(StyleKind, string)>(needed);
            foreach (var old in _pictures.Keys.Where(k => !kept.Contains(k)).ToList()) _pictures.Remove(old);
        }

        /// <summary>The style with those of its pictures that are here.</summary>
        public PlayerStyle Complete(StyleChoice mat, StyleChoice back) => new PlayerStyle(mat, back, Find(StyleKind.Mat, mat.OwnHash), Find(StyleKind.Back, back.OwnHash));
    }

    /// <summary>
    /// Brings pictures over a connection on which a game is played at the same time. Whoever wants a picture asks for one small part after
    /// the other, so only a little is ever under way, and what happens in the game does not have to wait behind it, also on a slow line.
    /// </summary>
    /// <remarks>What arrives is not relied on. It is only kept when it is what was asked for, and a small and simple picture.</remarks>
    internal sealed class PictureExchange
    {
        private const int PartLength = 16 * 1024;

        /// <summary>How many parts are asked for at once. With fewer it would take long over a long way.</summary>
        private const int MostOpen = 4;

        private readonly PictureShelf _shelf;
        private readonly Func<MessageWriter> _beginAsking;
        private readonly Func<MessageWriter> _beginPart;
        private readonly Action<byte[]> _send;
        private readonly HashSet<(StyleKind, string)> _useless = new HashSet<(StyleKind, string)>();
        private List<(StyleKind Kind, string Hash)> _wanted = new List<(StyleKind, string)>();

        // The picture that is on its way.
        private (StyleKind Kind, string Hash)? _current;
        private byte[] _bytes;
        private int _received;
        private int _asked;

        /// <param name="shelf">Has the pictures to give, and gets those that arrive.</param>
        /// <param name="beginAsking">Begins a message that asks for a part.</param>
        /// <param name="beginPart">Begins a message that has a part in it.</param>
        /// <param name="send">Sends a message to the other side.</param>
        public PictureExchange(PictureShelf shelf, Func<MessageWriter> beginAsking, Func<MessageWriter> beginPart, Action<byte[]> send)
        {
            _shelf = shelf;
            _beginAsking = beginAsking;
            _beginPart = beginPart;
            _send = send;
        }

        /// <summary>Says which pictures the other side has that are needed here. Those that are here already are not asked for.</summary>
        public void Want(IEnumerable<(StyleKind, string)> pictures)
        {
            _wanted = pictures.Distinct().ToList();
            if (_current is (StyleKind, string) current && !_wanted.Contains(current)) _current = null;
            GoOn();
        }

        private void GoOn()
        {
            if (_current != null) return;
            var next = _wanted.Where(w => _shelf.Find(w.Kind, w.Hash) == null && !_useless.Contains(w)).Select(w => ((StyleKind, string)?)w).FirstOrDefault();
            if (next == null) return;
            _current = next;
            _bytes = null;
            _received = 0;
            _asked = 0;
            AskForPart(); // The first part tells how long the picture is.
        }

        private void AskForPart()
        {
            var writer = _beginAsking();
            WriteName(writer, _current.Value);
            writer.Write(_asked);
            _asked += PartLength;
            _send(writer.ToMessage());
        }

        private static void WriteName(MessageWriter writer, (StyleKind Kind, string Hash) picture)
        {
            writer.Write((byte)picture.Kind);
            writer.Write(picture.Hash);
        }

        private static (StyleKind Kind, string Hash) ReadName(MessageReader reader)
        {
            var kind = (StyleKind)reader.ReadByte();
            var hash = reader.ReadString();
            return kind <= StyleKind.Back && PictureFile.IsHash(hash) ? (kind, hash) : throw new InvalidDataException("That is not the name of a picture.");
        }

        /// <summary>The other side wants a part of a picture.</summary>
        public void Give(MessageReader reader)
        {
            var name = ReadName(reader);
            var start = reader.ReadInt32();
            // Its owner may have chosen another one since then. No length says so.
            var bytes = _shelf.Find(name.Kind, name.Hash)?.Bytes ?? Array.Empty<byte>();
            if (start < 0 || start % PartLength != 0 || (bytes.Length > 0 && start >= bytes.Length)) throw new InvalidDataException("There is no such part.");
            var writer = _beginPart();
            WriteName(writer, name);
            writer.Write(bytes.Length);
            writer.Write(start);
            if (bytes.Length > 0) writer.Write(bytes, start, Math.Min(PartLength, bytes.Length - start));
            _send(writer.ToMessage());
        }

        /// <summary>A part has arrived.</summary>
        /// <returns>True when a picture is complete now.</returns>
        public bool Take(MessageReader reader)
        {
            var name = ReadName(reader);
            var length = reader.ReadInt32();
            var start = reader.ReadInt32();
            if (_current != name) return false; // It is not wanted any more.
            if (length <= 0 || length > PictureFile.GetMostBytes(name.Kind)) return GiveUp(name);
            // A picture can be asked for twice when it was not wanted for a moment. Only the parts that fit count.
            if (start != _received || (_bytes != null && _bytes.Length != length)) return false;
            if (_bytes == null) _bytes = new byte[length];
            var part = reader.ReadBytes(Math.Min(PartLength, length - start));
            if (part.Length != Math.Min(PartLength, length - start)) throw new EndOfStreamException();
            Buffer.BlockCopy(part, 0, _bytes, start, part.Length);
            _received += part.Length;
            if (_received < length)
            {
                while (_asked < length && _asked < _received + MostOpen * PartLength) AskForPart();
                return false;
            }
            var picture = OwnPicture.TryCreate(name.Kind, _bytes);
            if (picture?.Hash != name.Hash) return GiveUp(name);
            _shelf.Add(picture);
            _current = null;
            _bytes = null;
            GoOn();
            return true;
        }

        /// <summary>Asking again would not help.</summary>
        private bool GiveUp((StyleKind, string) name)
        {
            _useless.Add(name);
            _current = null;
            _bytes = null;
            GoOn();
            return false;
        }

        /// <summary>The own pictures in some styles.</summary>
        public static IEnumerable<(StyleKind, string)> FindOwn(IEnumerable<PlayerStyle> styles) => styles
            .SelectMany(s => new[] { (StyleKind.Mat, s.Mat.OwnHash), (StyleKind.Back, s.Back.OwnHash) }).Where(p => p.OwnHash != null);

        public static void WriteStyle(MessageWriter writer, PlayerStyle style)
        {
            writer.Write(style.Mat.ToString());
            writer.Write(style.Back.ToString());
        }

        /// <summary>Only what was chosen. The pictures are asked for later.</summary>
        public static PlayerStyle ReadStyle(MessageReader reader) =>
            new PlayerStyle(StyleChoice.Parse(StyleKind.Mat, reader.ReadString()), StyleChoice.Parse(StyleKind.Back, reader.ReadString()));
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Commander.Network
{
    /// <summary>What both sides have to agree on.</summary>
    public static class Protocol
    {
        /// <summary>
        /// Raise this whenever a message changes. Players with different numbers cannot play together, and are told so. Other
        /// differences between two versions do not matter, because only the host's game knows the rules.
        /// </summary>
        public const int Version = 14;

        /// <summary>In bytes. A large table takes a few thousand.</summary>
        internal const int LongestMessage = 2 * 1024 * 1024;

        /// <summary>The first word of every guest. It never changes, not even with the name of the game, so that older apps are told what is wrong.</summary>
        internal const string Greeting = "MagicFN";

        /// <summary>Both sides send something at least this often, in seconds.</summary>
        internal const float PingInterval = 2;

        /// <summary>After so many silent seconds the other side counts as gone.</summary>
        internal const float Silence = 12;
    }

    /// <summary>From a guest to the host. The first one never changes, so that all versions understand it.</summary>
    internal enum GuestMessage : byte { Hello = 1, Deck, Act, Ping, Leave, Stops, Style, AskPicture, PicturePart }

    /// <summary>From the host to a guest. The first one never changes, so that all versions understand it.</summary>
    internal enum HostMessage : byte { Refused = 1, Welcome, Lobby, DeckProblem, Started, Table, Answer, Notice, Ping, Closed, Styles, AskPicture, PicturePart }

    /// <summary>What a guest does at the table.</summary>
    internal enum GuestAct : byte { MainButton, SecondButton, Offer, Combat, Hold, Concede }

    /// <summary>Puts a message together. Long ones are compressed.</summary>
    internal sealed class MessageWriter : BinaryWriter
    {
        private const int LongestUncompressed = 512;

        public MessageWriter(GuestMessage type) : this((byte)type) { }
        public MessageWriter(HostMessage type) : this((byte)type) { }

        private MessageWriter(byte type) : base(new MemoryStream(), new UTF8Encoding(false))
        {
            Write(type);
        }

        public void WriteOptional(int? value)
        {
            Write(value.HasValue);
            if (value.HasValue) Write(value.Value);
        }

        public void WriteList<T>(IReadOnlyCollection<T> items, Action<T> write)
        {
            Write(items.Count);
            foreach (var item in items) write(item);
        }

        public byte[] ToMessage()
        {
            Flush();
            var content = ((MemoryStream)BaseStream).ToArray();
            using (var result = new MemoryStream())
            {
                var isCompressed = content.Length > LongestUncompressed;
                result.WriteByte(isCompressed ? (byte)1 : (byte)0);
                if (isCompressed)
                {
                    using (var deflate = new DeflateStream(result, CompressionLevel.Fastest, leaveOpen: true)) deflate.Write(content, 0, content.Length);
                }
                else result.Write(content, 0, content.Length);
                return result.ToArray();
            }
        }
    }

    /// <summary>
    /// Takes a message apart. It comes from another computer, so nothing in it can be relied on. Whatever is wrong with it
    /// ends in an <see cref="IOException"/>.
    /// </summary>
    internal sealed class MessageReader : BinaryReader
    {
        public MessageReader(byte[] message) : base(Open(message), new UTF8Encoding(false))
        {
            Type = ReadByte();
        }

        public byte Type { get; }

        public int? ReadOptional() => ReadBoolean() ? ReadInt32() : (int?)null;

        public List<T> ReadList<T>(Func<T> read)
        {
            var count = ReadInt32();
            // Every item takes at least one byte.
            if (count < 0 || count > BaseStream.Length - BaseStream.Position) throw new InvalidDataException("A list is longer than its message.");
            var items = new List<T>(count);
            for (var i = 0; i < count; i++) items.Add(read());
            return items;
        }

        private static MemoryStream Open(byte[] message)
        {
            if (message.Length < 2) throw new EndOfStreamException();
            if (message[0] == 0) return new MemoryStream(message, 1, message.Length - 1);
            var content = new MemoryStream();
            using (var inflate = new DeflateStream(new MemoryStream(message, 1, message.Length - 1), CompressionMode.Decompress))
            {
                var buffer = new byte[16 * 1024];
                int count;
                while ((count = inflate.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (content.Length + count > Protocol.LongestMessage * 4L) throw new InvalidDataException("The message is too long.");
                    content.Write(buffer, 0, count);
                }
            }
            content.Position = 0;
            return content;
        }

        /// <summary>Everything that reading a wrong message can lead to.</summary>
        public static bool IsWrongMessage(Exception e) => e is IOException || e is InvalidDataException || e is FormatException || e is ArgumentException || e is KeyNotFoundException;
    }
}

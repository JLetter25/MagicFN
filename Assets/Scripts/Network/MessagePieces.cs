using System;
using System.Collections.Generic;

namespace Commander.Network
{
    /// <summary>
    /// Cuts messages into pieces for a service that only takes small packets, and puts them together again on the other side.
    /// The pieces have to arrive once and in order.
    /// </summary>
    public sealed class MessagePieces
    {
        private const int HeaderLength = 4;

        private readonly byte[] _header = new byte[HeaderLength];
        private byte[] _message;
        private int _done;

        /// <summary>The first piece begins with the length of the message.</summary>
        public static IEnumerable<byte[]> Cut(byte[] message, int longestPiece)
        {
            if (message.Length == 0 || message.Length > Protocol.LongestMessage) throw new ArgumentException("The message has the wrong length.", nameof(message));
            var framed = new byte[message.Length + HeaderLength];
            for (var i = 0; i < HeaderLength; i++) framed[i] = (byte)(message.Length >> (8 * i));
            Buffer.BlockCopy(message, 0, framed, HeaderLength, message.Length);
            for (var start = 0; start < framed.Length; start += longestPiece)
            {
                var piece = new byte[Math.Min(longestPiece, framed.Length - start)];
                Buffer.BlockCopy(framed, start, piece, 0, piece.Length);
                yield return piece;
            }
        }

        /// <summary>Takes in the next piece.</summary>
        /// <returns>The messages that are complete now.</returns>
        /// <exception cref="FormatException">This is not one of our games.</exception>
        public IReadOnlyList<byte[]> Add(byte[] piece)
        {
            var complete = new List<byte[]>();
            for (var read = 0; read < piece.Length;)
            {
                if (_message == null)
                {
                    _header[_done++] = piece[read++];
                    if (_done < HeaderLength) continue;
                    var length = _header[0] | _header[1] << 8 | _header[2] << 16 | _header[3] << 24;
                    if (length <= 0 || length > Protocol.LongestMessage) throw new FormatException("The message has the wrong length.");
                    _message = new byte[length];
                    _done = 0;
                    continue;
                }
                var count = Math.Min(piece.Length - read, _message.Length - _done);
                Buffer.BlockCopy(piece, read, _message, _done, count);
                read += count;
                _done += count;
                if (_done < _message.Length) continue;
                complete.Add(_message);
                _message = null;
                _done = 0;
            }
            return complete;
        }
    }
}

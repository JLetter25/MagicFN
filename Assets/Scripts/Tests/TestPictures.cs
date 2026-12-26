using System;
using System.IO;
using System.Linq;
using Commander.Table3D;

namespace Commander.Tests
{
    /// <summary>Small pictures of 64 x 64 pixels.</summary>
    internal static class TestPictures
    {
        private const string Start = "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDABsSFBcUERsXFhceHBsgKEIrKCUlKFE6PTBCYFVlZF9VXVtqeJmBanGQc1tdhbWGkJ6jq62rZ4C8ybqmx5moq6T/2wBDARweHigjKE4rK06kbl1upKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKT/wAARCABAAEADASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAA";
        public static readonly byte[] Red = Convert.FromBase64String(Start + "T/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/8QAFgEBAQEAAAAAAAAAAAAAAAAAAAQF/8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAwDAQACEQMRAD8AjATNcAAAAAAAAAAAAAAAAAAAAAAAAAAAAAB//9k=");
        public static readonly byte[] Blue = Convert.FromBase64String(Start + "X/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/8QAFgEBAQEAAAAAAAAAAAAAAAAAAAMF/8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAwDAQACEQMRAD8AmgNVAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAB//9k=");

        /// <summary>Puts parts into the file, right after its beginning.</summary>
        public static byte[] Insert(byte[] picture, byte marker, byte[] content)
        {
            var length = content.Length + 2;
            return picture.Take(2).Concat(new byte[] { 0xFF, marker, (byte)(length >> 8), (byte)length }).Concat(content).Concat(picture.Skip(2)).ToArray();
        }

        /// <summary>The same picture in a longer file.</summary>
        public static byte[] Lengthen(byte[] picture, int bytes)
        {
            const byte comment = 0xFE;
            while (bytes > 0)
            {
                var part = Math.Min(bytes, 60000);
                picture = Insert(picture, comment, new byte[part]);
                bytes -= part;
            }
            return picture;
        }

        /// <summary>The same file, which says that it has another size.</summary>
        public static byte[] Claim(byte[] picture, int width, int height)
        {
            var copy = (byte[])picture.Clone();
            var at = Enumerable.Range(0, copy.Length - 1).First(i => copy[i] == 0xFF && copy[i + 1] == 0xC0) + 5;
            (copy[at], copy[at + 1], copy[at + 2], copy[at + 3]) = ((byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width);
            return copy;
        }

        public static OwnPicture Mat(byte[] bytes) => OwnPicture.TryCreate(StyleKind.Mat, bytes) ?? throw new InvalidDataException();
        public static OwnPicture Back(byte[] bytes) => OwnPicture.TryCreate(StyleKind.Back, bytes) ?? throw new InvalidDataException();
    }
}

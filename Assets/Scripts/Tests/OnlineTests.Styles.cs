using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Commander.Network;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    // Mats and card backs that everybody sees, and pictures from people who may have changed their app.
    public sealed partial class OnlineTests
    {
        private static PlayerStyle OwnMat(byte[] bytes) => new PlayerStyle(StyleChoice.Of(TestPictures.Mat(bytes)), default, TestPictures.Mat(bytes));

        [Test]
        public void EverybodySeesWhatTheOthersHaveChosen()
        {
            using (var meeting = new Meeting("Anna", "Ben"))
            {
                meeting.Setup.SetPlayerCount(4); // With a bot.
                var island = StyleChoice.Of(TableStyles.Mats[1]);
                var night = StyleChoice.Of(TableStyles.Backs[3]);
                meeting.Host.SetStyle(new PlayerStyle(island, default));
                meeting.Guests[0].SetStyle(new PlayerStyle(StyleChoice.Plain, night));
                meeting.Start();
                meeting.Pass(1);
                Assert.That((meeting.Host.GetStyle(1).Mat, meeting.Host.GetStyle(1).Back), Is.EqualTo((StyleChoice.Plain, night)));
                Assert.That(meeting.Host.GetStyle(3), Is.Null, "A bot chooses nothing.");
                // Everybody is player 0 at their own table, and the others follow in the order of turns.
                Assert.That(meeting.Guests[0].GetStyle(3).Mat, Is.EqualTo(island));
                Assert.That(meeting.Guests[1].GetStyle(2).Mat, Is.EqualTo(island));
                Assert.That(meeting.Guests[1].GetStyle(3).Back, Is.EqualTo(night));
                Assert.That(meeting.Guests[1].GetStyle(1), Is.Null);

                meeting.Guests[1].SetStyle(new PlayerStyle(StyleChoice.Of(TableStyles.Mats[0]), default));
                meeting.Pass(2);
                Assert.That(meeting.Host.GetStyle(2).Mat, Is.EqualTo(StyleChoice.Of(TableStyles.Mats[0])), "Also in the middle of a game.");
                Assert.That(meeting.Guests[0].GetStyle(1).Mat, Is.EqualTo(StyleChoice.Of(TableStyles.Mats[0])));
            }
        }

        [Test]
        public void OwnPicturesReachEverybody()
        {
            using (var meeting = new Meeting("Anna", "Ben"))
            {
                meeting.Network.Delay = 0.1;
                var (red, blue) = (TestPictures.Lengthen(TestPictures.Red, 380_000), TestPictures.Lengthen(TestPictures.Blue, 200_000));
                meeting.Host.SetStyle(OwnMat(red));
                meeting.Guests[0].SetStyle(OwnMat(blue));
                meeting.Start();
                meeting.Pass(20);
                Assert.That(meeting.Host.GetStyle(1).MatPicture.Bytes, Is.EqualTo(blue));
                Assert.That(meeting.Guests[0].GetStyle(2).MatPicture.Bytes, Is.EqualTo(red));
                Assert.That(meeting.Guests[1].GetStyle(1).MatPicture.Bytes, Is.EqualTo(red));
                Assert.That(meeting.Guests[1].GetStyle(2).MatPicture.Bytes, Is.EqualTo(blue), "Through the host.");
                Assert.That(meeting.Network.ToGuests.Max(m => m.Length), Is.LessThan(100_000), "No message is so long that the game has to wait for it.");
            }
        }

        [Test]
        public void PicturesArriveAlsoWhenTheConnectionBreaks()
        {
            using (var meeting = new Meeting("Anna"))
            {
                meeting.Network.Delay = 0.3;
                meeting.Start();
                meeting.Host.SetStyle(OwnMat(TestPictures.Lengthen(TestPictures.Red, 380_000)));
                meeting.Guests[0].SetStyle(OwnMat(TestPictures.Lengthen(TestPictures.Blue, 380_000)));
                meeting.Pass(1.5f);
                Assert.That(meeting.Guests[0].GetStyle(1)?.MatPicture, Is.Null, "This test needs it to be under way.");
                meeting.Network.Cut();
                meeting.Pass(30);
                Assert.That((meeting.Guests[0].GetStyle(1).MatPicture != null, meeting.Host.GetStyle(1).MatPicture != null), Is.EqualTo((true, true)));
            }
        }

        [Test]
        public void WhoeverHidesThePicturesOfOthersDoesNotEvenGetThem()
        {
            using (var meeting = new Meeting("Anna"))
            {
                meeting.Guests[0].ShowsPictures = false;
                meeting.Host.SetStyle(OwnMat(TestPictures.Lengthen(TestPictures.Red, 100_000)));
                meeting.Start();
                meeting.Pass(5);
                Assert.That(meeting.Guests[0].GetStyle(1).MatPicture, Is.Null);
                meeting.Guests[0].ShowsPictures = true;
                meeting.Pass(5);
                Assert.That(meeting.Guests[0].GetStyle(1).MatPicture, Is.Not.Null);
            }
        }

        [Test]
        public void WhoeverHasLeftKeepsTheirMat()
        {
            using (var meeting = new Meeting("Anna", "Ben"))
            {
                meeting.Guests[0].SetStyle(OwnMat(TestPictures.Red));
                meeting.Start();
                meeting.Pass(2);
                meeting.Guests[0].Dispose();
                meeting.Guests.RemoveAt(0);
                meeting.Pass(3);
                Assert.That(meeting.Host.GetStyle(1).MatPicture, Is.Not.Null);
                Assert.That(meeting.Guests[0].GetStyle(2).MatPicture, Is.Not.Null);
            }
        }

        /// <summary>Two sides that pass each other every message at once.</summary>
        private static (PictureExchange Taker, PictureShelf Taken, List<byte[]> Asked) Connect(Func<MessageReader, IEnumerable<byte[]>> answer)
        {
            var (shelf, asked) = (new PictureShelf(), new List<byte[]>());
            PictureExchange taker = null;
            taker = new PictureExchange(shelf, () => new MessageWriter(GuestMessage.AskPicture), () => new MessageWriter(GuestMessage.PicturePart), message =>
            {
                asked.Add(message);
                var reader = new MessageReader(message);
                foreach (var part in answer(reader).ToList())
                {
                    var partReader = new MessageReader(part);
                    taker.Take(partReader);
                }
            });
            return (taker, shelf, asked);
        }

        private static byte[] Part(StyleKind kind, string hash, int length, int start, byte[] bytes)
        {
            var writer = new MessageWriter(GuestMessage.PicturePart);
            writer.Write((byte)kind);
            writer.Write(hash);
            writer.Write(length);
            writer.Write(start);
            writer.Write(bytes);
            return writer.ToMessage();
        }

        /// <summary>What a changed app could send. None of it is kept, and it is asked for only once.</summary>
        [Test]
        public void WrongPicturesAreThrownAway()
        {
            var red = TestPictures.Mat(TestPictures.Red);
            var huge = TestPictures.Claim(TestPictures.Red, 30000, 30000);
            foreach (var (wanted, length, bytes) in new[]
            {
                (red.Hash, TestPictures.Blue.Length, TestPictures.Blue), // Another picture.
                (PictureFile.FindHash(huge), huge.Length, huge), // Too many pixels.
                (red.Hash, int.MaxValue, new byte[16]), // Would fill the memory.
                (red.Hash, -5, new byte[16]), (red.Hash, 0, new byte[0]) // Not there any more.
            })
            {
                var (taker, taken, asked) = Connect(_ => new[] { Part(StyleKind.Mat, wanted, length, 0, bytes) });
                for (var i = 0; i < 3; i++) taker.Want(new[] { (StyleKind.Mat, wanted) });
                Assert.That((taken.Find(StyleKind.Mat, wanted), asked.Count), Is.EqualTo(((OwnPicture)null, 1)));
            }
        }

        [Test]
        public void AMatIsNotAcceptedAsABack()
        {
            var large = TestPictures.Claim(TestPictures.Red, 1000, 700);
            var hash = PictureFile.FindHash(large);
            var (taker, taken, _) = Connect(_ => new[] { Part(StyleKind.Back, hash, large.Length, 0, large) });
            taker.Want(new[] { (StyleKind.Back, hash) });
            Assert.That(taken.Find(StyleKind.Back, hash), Is.Null);
        }

        [Test]
        public void NobodyCanAskForAnythingElse()
        {
            var shelf = new PictureShelf();
            shelf.Add(TestPictures.Mat(TestPictures.Red));
            var giver = new PictureExchange(shelf, () => new MessageWriter(HostMessage.AskPicture), () => new MessageWriter(HostMessage.PicturePart), _ => { });
            MessageReader Ask(byte kind, string hash, int start)
            {
                var writer = new MessageWriter(HostMessage.AskPicture);
                writer.Write(kind);
                writer.Write(hash);
                writer.Write(start);
                var reader = new MessageReader(writer.ToMessage());
                return reader;
            }
            var hash = TestPictures.Mat(TestPictures.Red).Hash;
            Assert.DoesNotThrow(() => giver.Give(Ask(0, hash, 0)));
            foreach (var (kind, name, start) in new[] { ((byte)7, hash, 0), ((byte)0, "../secret", 0), ((byte)0, hash, -16384), ((byte)0, hash, 5), ((byte)0, hash, 16384) })
            {
                Assert.Throws<InvalidDataException>(() => giver.Give(Ask(kind, name, start)));
            }
        }
    }
}

using System;
using System.IO;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Play mats and card backs: what can be chosen, which pictures are allowed, and where they lie.</summary>
    public sealed class TableStyleTests
    {
        [Test]
        public void AChoiceIsReadAsItWasWritten()
        {
            var choices = new[] { StyleChoice.Automatic, StyleChoice.Plain, StyleChoice.Of(TestPictures.Mat(TestPictures.Red)) }.Concat(TableStyles.Mats.Select(StyleChoice.Of));
            foreach (var choice in choices) Assert.That(StyleChoice.Parse(StyleKind.Mat, choice.ToString()), Is.EqualTo(choice));
            foreach (var back in TableStyles.Backs) Assert.That(StyleChoice.Parse(StyleKind.Back, back.Id).FindReady(StyleKind.Back), Is.SameAs(back));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("something newer")]
        [TestCase("own:")]
        [TestCase("own:../../etc/passwd")]
        [TestCase("plain")]
        [TestCase("blue-island", TestName = "A mat is no back")]
        public void AnythingElseCountsAsNotChosen(string text) => Assert.That(StyleChoice.Parse(StyleKind.Back, text).IsAutomatic, Is.True);

        private static CardDefinition Leader(string cost, string text = "", string name = "Leader") => new CardDefinition { Name = name, ManaCost = cost, OracleText = text };

        private static string FindMats(params CardDefinition[] commanders) => string.Concat(TableStyles.FindAutomatic(StyleKind.Mat, commanders).Select(m => m.Color));

        [TestCase("{2}{W}", "W")]
        [TestCase("{U}{U}", "U")]
        [TestCase("{X}{B}", "B")]
        [TestCase("{R/P}", "R")]
        [TestCase("{1}{G}", "G")]
        [TestCase("{10}", "C")]
        [TestCase("{G}{W}", "WG")]
        [TestCase("{G}{R}{B}{U}{W}", "WUBRG")]
        public void ADeckHasTheMatsOfAllItsColors(string cost, string colors)
        {
            Assert.That(FindMats(Leader(cost)), Is.EqualTo(colors));
            var back = TableStyles.FindAutomatic(StyleKind.Back, new[] { Leader(cost) }).Single();
            Assert.That(colors, Does.Contain(back.Color.ToString()), "It has only one card back.");
        }

        [Test]
        public void TheTextOfACommanderAndASecondOneCountToo()
        {
            Assert.That(FindMats(Leader("{W}", "{T}: Add {U}.")), Is.EqualTo("WU"));
            Assert.That(FindMats(Leader("{3}{G}"), Leader("{1}{R}", name: "Partner")), Is.EqualTo("RG"));
            Assert.That(FindMats(Leader("{2}{W}", "Extort (Whenever you cast a spell, you may pay {W/B}.)")), Is.EqualTo("W"), "Reminder text has no color (903.4).");
        }

        [Test]
        public void WithoutACommanderThereIsNoMat()
        {
            Assert.That(TableStyles.FindAutomatic(StyleKind.Mat, new TableCard[0]), Is.Empty);
            Assert.That(TableStyles.FindAutomatic(StyleKind.Back, new TableCard[0]).Single().Id, Is.EqualTo("crown"));
        }

        [Test]
        public void TheTableAndTheMenuFindTheSameForACommander()
        {
            var card = MockDecks.Card("Two Colors", "{2}{G}{W}", "Legendary Creature — Elf", "");
            var game = new TestGame().Main();
            game.Put(0, card);
            var shown = new TableView(game.State, 1).Seats[0].FrontRow.Single();
            foreach (var kind in new[] { StyleKind.Mat, StyleKind.Back })
            {
                Assert.That(TableStyles.FindAutomatic(kind, new[] { shown }), Is.EqualTo(TableStyles.FindAutomatic(kind, new[] { card })));
            }
        }

        // ---------------------------------------------------------------- Several mats as one

        [Test]
        public void EveryColorCanBeSeenInABlend([Range(1, 31)] int colors)
        {
            var mats = TableStyles.Mats.Take(5).Where((m, i) => (colors & 1 << i) != 0).ToList();
            var layers = MatBlend.Make(mats);
            Assert.That(layers.Select(l => l.Mat), Is.EqualTo(mats));
            Assert.That(layers[0].Edge.HasValue, Is.False, "The first one lies under all others.");
            // The narrowest mat on the table is that of one of three opponents. It shows about so much of the width.
            const float left = 0.11f, right = 0.89f, lean = MatBlend.Slant / 2;
            for (var i = 0; i < layers.Count; i++)
            {
                var (layer, isLast) = (layers[i], i == layers.Count - 1);
                var from = i == 0 ? 0 : layer.Edge.Value - layer.Fade - lean;
                var to = isLast ? 1 : layers[i + 1].Edge.Value + layers[i + 1].Fade + lean;
                Assert.That(from - layer.Shift, Is.GreaterThanOrEqualTo(-0.001f), "The picture must not end where it can be seen.");
                Assert.That(to - layer.Shift, Is.LessThanOrEqualTo(1.001f));
                var clearFrom = i == 0 ? left : layer.Edge.Value + layer.Fade;
                var clearTo = isLast ? right : layers[i + 1].Edge.Value - layers[i + 1].Fade;
                Assert.That(clearTo - clearFrom, Is.GreaterThan(0.01f), "Somewhere there is only this one.");
                Assert.That(layer.Mat.Light * layer.Shade, Is.LessThan(0.05f), "Cards can be read on all of them.");
            }
        }

        [Test]
        public void EachOneHasItsOwnFile([Values] StyleKind kind)
        {
            Assert.That(TableStyles.Get(kind).Select(s => s.Id).Distinct().Count(), Is.EqualTo(TableStyles.Get(kind).Count));
            Assert.That(TableStyles.Get(kind).All(s => s.Resource.EndsWith("/" + s.Id)), Is.True);
        }

        // ---------------------------------------------------------------- Files

        [Test]
        public void ASmallJpegIsAllowed()
        {
            Assert.That((PictureFile.Check(StyleKind.Mat, TestPictures.Red), PictureFile.Check(StyleKind.Back, TestPictures.Red)), Is.EqualTo(((string)null, (string)null)));
            Assert.That(PictureFile.Read(TestPictures.Red).Value.Width, Is.EqualTo(64));
            Assert.That(PictureFile.IsHash(TestPictures.Mat(TestPictures.Red).Hash), Is.True);
        }

        [Test]
        public void WhatIsTooLargeIsRefused()
        {
            Assert.That(PictureFile.Check(StyleKind.Mat, TestPictures.Lengthen(TestPictures.Red, 300_000)), Is.Null);
            Assert.That(PictureFile.Check(StyleKind.Mat, TestPictures.Lengthen(TestPictures.Red, 410_000)), Is.EqualTo("The file is too large."));
            Assert.That(PictureFile.Check(StyleKind.Back, TestPictures.Lengthen(TestPictures.Red, 170_000)), Is.EqualTo("The file is too large."));
            Assert.That(PictureFile.Check(StyleKind.Mat, TestPictures.Claim(TestPictures.Red, 60000, 60000)), Is.EqualTo("The picture has too many pixels."));
            Assert.That(PictureFile.Check(StyleKind.Back, TestPictures.Claim(TestPictures.Red, 600, 700)), Is.EqualTo("The picture has too many pixels."));
            Assert.That(PictureFile.Check(StyleKind.Mat, TestPictures.Claim(TestPictures.Red, 1600, 3)), Is.EqualTo("The picture is too small."));
            Assert.That(PictureFile.CheckChosen(TestPictures.Claim(TestPictures.Red, 9000, 9000), out _), Is.EqualTo("That picture is too large. Make it smaller first."));
        }

        [Test]
        public void OnlyOnePictureMayBeInAFile()
        {
            // A second size could hide behind the first one.
            var frame = TestPictures.Claim(TestPictures.Red, 60000, 60000).Skip(Array.IndexOf(TestPictures.Red, (byte)0xC0)).Skip(3).Take(15).ToArray();
            Assert.That(PictureFile.Check(StyleKind.Mat, TestPictures.Insert(TestPictures.Red, 0xC0, frame)), Is.EqualTo("This is not a simple JPEG picture."));
            Assert.That(PictureFile.Check(StyleKind.Mat, TestPictures.Insert(TestPictures.Red, 0xC2, frame)), Is.EqualTo("This is not a simple JPEG picture."));
        }

        [Test]
        public void DamagedFilesAreRefusedAndNeverThrow()
        {
            for (var length = 0; length < TestPictures.Red.Length; length++) Assert.That(PictureFile.Read(TestPictures.Red.Take(length).ToArray()), Is.Null, length.ToString());
            var random = new Random(5);
            for (var i = 0; i < 20000; i++)
            {
                var file = TestPictures.Insert(TestPictures.Red, 0xE1, new byte[] { 0x45, 0x78, 0x69, 0x66, 0, 0, 0x49, 0x49, 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 1, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0 });
                for (var j = random.Next(1, 6); j > 0; j--) file[random.Next(file.Length)] = (byte)random.Next(256);
                PictureFile.Check(StyleKind.Mat, file);
            }
        }

        [Test]
        public void OtherKindsOfFilesAreOnlyForYourOwnComputer()
        {
            var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 4, 0, 0, 0, 3, 0, 8, 2, 0, 0, 0 };
            Assert.That(PictureFile.CheckChosen(png, out var info), Is.Null);
            Assert.That((info.Width, info.Height), Is.EqualTo((1024, 768)));
            Assert.That(PictureFile.Check(StyleKind.Mat, png), Is.EqualTo("This is not a simple JPEG picture."));
            Assert.That(PictureFile.CheckChosen(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0, 0, 0, 0 }, out _), Does.StartWith("Only JPEG and PNG"));
        }

        [Test]
        public void TheWayACameraWasHeldIsRead()
        {
            var note = new byte[] { 0x45, 0x78, 0x69, 0x66, 0, 0, 0x49, 0x49, 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 1, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0 };
            Assert.That(PictureFile.Read(TestPictures.Insert(TestPictures.Red, 0xE1, note)).Value.Turn, Is.EqualTo(6));
            Assert.That(PictureFile.Read(TestPictures.Red).Value.Turn, Is.EqualTo(1));
        }

        [Test]
        public void ALargePictureIsMadeSmaller()
        {
            var mat = new PicturePlan(StyleKind.Mat, new PictureInfo(4000, 2000, 1, true));
            Assert.That((mat.Width, mat.Height, mat.ScaledWidth, mat.ScaledHeight), Is.EqualTo((1600, 800, 1600, 800)));
            var small = new PicturePlan(StyleKind.Mat, new PictureInfo(300, 200, 1, true));
            Assert.That((small.Width, small.Height), Is.EqualTo((300, 200)));
            var turned = new PicturePlan(StyleKind.Mat, new PictureInfo(4000, 2000, 6, true));
            Assert.That((turned.Width, turned.Height, turned.ScaledWidth, turned.ScaledHeight), Is.EqualTo((800, 1600, 1600, 800)));
            foreach (var turn in new[] { 1, 6 })
            {
                var back = new PicturePlan(StyleKind.Back, new PictureInfo(4000, 2000, turn, true));
                Assert.That((back.Width, back.Height), Is.EqualTo((PictureFile.BackWidth, PictureFile.BackHeight)));
                Assert.That(back.Arrange(new int[back.ScaledWidth * back.ScaledHeight]).Length, Is.EqualTo(back.Width * back.Height));
            }
        }

        /// <summary>The eight ways of Exif, each written as it is saved. Upright it is an L, dark at the upper left, at the lower left and at the lower right.</summary>
        [TestCase(1, "X. XX")]
        [TestCase(2, ".X XX")]
        [TestCase(3, "XX .X")]
        [TestCase(4, "XX X.")]
        [TestCase(5, "XX .X")]
        [TestCase(6, ".X XX")]
        [TestCase(7, "X. XX")]
        [TestCase(8, "XX X.")]
        public void PicturesStandUpright(int turn, string saved)
        {
            const int half = 40;
            var rows = saved.Split(' ');
            var plan = new PicturePlan(StyleKind.Mat, new PictureInfo(2 * half, 2 * half, turn, true));
            // Unity counts the rows from below.
            var pixels = Enumerable.Range(0, 4 * half * half).Select(i => rows[1 - i / (2 * half) / half][i % (2 * half) / half]).ToArray();
            var result = plan.Arrange(pixels);
            char At(int column, int row) => result[((1 - row) * half + half / 2) * 2 * half + column * half + half / 2];
            Assert.That($"{At(0, 0)}{At(1, 0)} {At(0, 1)}{At(1, 1)}", Is.EqualTo("X. XX"));
        }

        [Test]
        public void YourPicturesAreKept()
        {
            var folder = Path.Combine(Path.GetTempPath(), "manafn-" + Guid.NewGuid().ToString("N"));
            try
            {
                var own = new OwnPictures(folder);
                Assert.That(own.GetAll(StyleKind.Mat), Is.Empty);
                var picture = TestPictures.Mat(TestPictures.Red);
                own.Add(picture);
                var again = new OwnPictures(folder);
                Assert.That(again.GetAll(StyleKind.Mat).Single().Bytes, Is.EqualTo(TestPictures.Red));
                Assert.That(again.GetAll(StyleKind.Back), Is.Empty);
                var style = again.Complete(StyleChoice.Of(picture), default);
                Assert.That((style.Mat, style.MatPicture.Hash), Is.EqualTo((StyleChoice.Of(picture), picture.Hash)));

                // Something else has written into the file, or it is gone.
                var file = Directory.GetFiles(folder, "*.jpg", SearchOption.AllDirectories).Single();
                File.WriteAllBytes(file, TestPictures.Blue);
                Assert.That(again.GetAll(StyleKind.Mat), Is.Empty);
                own.Remove(picture);
                Assert.That(again.Complete(StyleChoice.Of(picture), default).Mat.IsAutomatic, Is.True);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            }
        }

        [Test]
        public void TheChoiceIsSavedWithTheSettings()
        {
            Assert.That(LocalSettings.FromText("").ShowsOtherPictures, Is.True);
            var local = new LocalSettings { Mat = StyleChoice.Of(TableStyles.Mats[1]), Back = StyleChoice.Of(TestPictures.Back(TestPictures.Blue)), ShowsOtherPictures = false };
            var copy = LocalSettings.FromText(local.ToText());
            Assert.That((copy.Mat, copy.Back, copy.ShowsOtherPictures), Is.EqualTo((local.Mat, local.Back, false)));
        }

        // ---------------------------------------------------------------- On the table

        [Test]
        public void APictureKeepsItsShapeOnEveryMat()
        {
            foreach (var picture in new[] { 0.5f, 1f, 1.78f, 4f })
            {
                foreach (var mat in new[] { 0.8f, 1.4f, 2.4f, 5f })
                {
                    var part = MatShape.Fit(picture, mat, MatShape.FrameWidth);
                    Assert.That(part.Width * picture / part.Height, Is.EqualTo(mat).Within(0.001f));
                    Assert.That(part.X >= 0 && part.Y >= 0 && part.X + part.Width <= 1.0001f && part.Y + part.Height <= 1.0001f, Is.True);
                    Assert.That((part.X + part.Width / 2, part.Y + part.Height / 2), Is.EqualTo((0.5f, 0.5f)).Within(0.001f));
                }
            }
        }

        [Test]
        public void BrightPicturesAreDarkenedMore()
        {
            Assert.That(MatShape.FindShade(1), Is.LessThan(MatShape.FindShade(0.3f)));
            Assert.That(MatShape.FindShade(0), Is.LessThan(1));
            foreach (var mat in TableStyles.Mats) Assert.That(mat.Light * MatShape.FindShade(mat.Light), Is.LessThan(0.05f));
        }

        [Test]
        public void EverybodyHasAMatAndTheirCardsLieOnIt([Range(2, 4)] int players)
        {
            var game = new TestGame(players).Main();
            for (var i = 0; i < players; i++)
            {
                for (var j = 0; j < 9; j++) game.Put(i, TestGame.Bear);
                game.Put(i, RealCards.Real("Sol Ring"));
            }
            for (var seat = -1; seat < players; seat++)
            {
                var layout = new TableLayout(new TableView(game.State, 0), 16, seat < 0 ? (int?)null : seat);
                Assert.That(layout.Mats.Select(m => m.PlayerId).OrderBy(p => p), Is.EqualTo(seat < 0 ? Enumerable.Range(0, players) : new[] { seat }));
                foreach (var (a, b) in layout.Mats.SelectMany(a => layout.Mats.Where(b => b.PlayerId > a.PlayerId).Select(b => (a, b))))
                {
                    Assert.That(a.Right <= b.Left + 0.001f || b.Right <= a.Left + 0.001f || a.Top <= b.Bottom + 0.001f || b.Top <= a.Bottom + 0.001f, Is.True);
                }
                foreach (var card in layout.Cards.Where(c => c.Card.Zone == ZoneType.Battlefield && layout.Mats.Any(m => m.PlayerId == c.Card.SeatId)))
                {
                    var mat = layout.Mats.Single(m => m.PlayerId == card.Card.SeatId);
                    Assert.That(card.X > mat.Left && card.X < mat.Right && card.Z > mat.Bottom && card.Z < mat.Top, Is.True, card.Card.Name);
                }
            }
        }

        [Test]
        public void AFaceDownCreatureShowsTheBackOfItsOwner()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, RealCards.Real("Nantuko Vigilante"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: card.PlayableFaces.Last()));
            foreach (var viewer in new[] { 0, 1 }) Assert.That(new TableView(game.State, viewer).Stack.Single().ShowsBack, Is.True);
            game.ResolveStack();
            var (own, other) = (new TableView(game.State, 0).Seats[0].FrontRow.Single(), new TableView(game.State, 1).Seats[0].FrontRow.Single());
            Assert.That((own.IsTurned, own.OwnerId, own.NameUnderBack, own.Stats), Is.EqualTo((true, 0, "Nantuko Vigilante", "2/2")));
            Assert.That((other.IsTurned, other.OwnerId, other.NameUnderBack, other.Stats), Is.EqualTo((true, 0, "", "2/2")));

            game.GiveMana(0, "GC");
            game.Use(0, card, "morph cost");
            Assert.That(new TableView(game.State, 1).Seats[0].FrontRow.Single().ShowsBack, Is.False);
        }

        [Test]
        public void AStolenCardKeepsItsBack()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            game.Cast(0, MockDecks.Card("Theft", "{U}", "Sorcery", "Gain control of target creature."), "U", TestGame.On(bear));
            game.ResolveStack();
            var shown = new TableView(game.State, 0).Seats[0].FrontRow.Single();
            Assert.That((shown.SeatId, shown.OwnerId, shown.ShowsBack), Is.EqualTo((0, 1, false)));
        }
    }
}

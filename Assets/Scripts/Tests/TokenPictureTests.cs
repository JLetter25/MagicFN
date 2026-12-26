using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed class TokenPictureTests
    {
        private static CardDefinition Printed(string name, string size, string color, string text = "", string typeLine = null) => new CardDefinition
        {
            Name = name, TypeLine = typeLine ?? "Token Creature \u2014 " + name, OracleText = text, Colors = color.Select(c => c.ToString()).ToArray(),
            Power = size?.Split('/')[0], Toughness = size?.Split('/')[1], ImageUris = new CardImageUris { Png = $"{name} {size} {color} {text}".Trim() }
        };

        private static CardInstance Make(string text, params CardDefinition[] printed)
        {
            var test = new TestGame(2, options: new GameOptions { TokenPictures = new TokenPictures(printed) }).Main();
            test.Resolve(0, TestCards.Sorcery(text, "{G}"), "G");
            return test.Player(0).Battlefield.Single(c => c.IsToken);
        }

        private static string PictureOf(CardInstance token) => token.Definition.GetImageUris()?.BestFullCard;

        [Test]
        public void ATokenHasThePictureThatLooksTheSame()
        {
            var printed = new[] { Printed("Spirit", "1/1", "W"), Printed("Spirit", "1/1", "W", "Flying"), Printed("Spirit", "2/2", "W", "Flying"), Printed("Spirit", "1/1", "U", "Flying") };
            Assert.That(PictureOf(Make("Create a 1/1 white Spirit creature token with flying.", printed)), Is.EqualTo("Spirit 1/1 W Flying"));
        }

        [Test]
        public void ATokenWithoutAMatchHasNoPicture() =>
            Assert.That(PictureOf(Make("Create a 3/3 green Beast creature token.", Printed("Beast", "4/4", "G"), Printed("Beast", "3/3", "B"))), Is.Null);

        [Test]
        public void ACopyOfACardThatIsNotInTheGameHasItsPicture()
        {
            var printed = new[] { Printed("Shivan Dragon", "5/5", "R", "Flying", "Creature \u2014 Dragon"), Printed("Terror", null, "B", "Destroy target creature.", "Instant") };
            var test = new TestGame(2, options: new GameOptions { TokenPictures = new TokenPictures(printed) }).Main();
            var garth = test.Put(0, RealCards.Real("Garth One-Eye"));
            test.GiveMana(0, "CCCCRR");
            test.Use(0, garth, "Choose a card name");
            test.ResolveStack();
            test.Say("Shivan Dragon");
            test.Say("Cast");
            test.ResolveStack();
            Assert.That(PictureOf(test.Player(0).Battlefield.Single(c => c.IsToken)), Is.EqualTo("Shivan Dragon 5/5 R Flying"));
        }

        [Test]
        public void ArtifactsAndTheBackOfATokenCardAreFound()
        {
            var both = new CardDefinition
            {
                Name = "Zombie // Treasure",
                CardFaces = new[]
                {
                    new CardFace { Name = "Zombie", TypeLine = "Token Creature \u2014 Zombie", Power = "2", Toughness = "2", Colors = new[] { "B" }, ImageUris = new CardImageUris { Png = "front" } },
                    new CardFace { Name = "Treasure", TypeLine = "Token Artifact \u2014 Treasure", ImageUris = new CardImageUris { Png = "back" } }
                }
            };
            Assert.That(PictureOf(Make("Create a Treasure token.", both)), Is.EqualTo("back"));
        }
    }
}

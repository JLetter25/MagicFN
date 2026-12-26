using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>The settings of a match and of this computer, and what they do before a game.</summary>
    public sealed class SettingsTests
    {
        private static readonly CardDefinition Ring = MockDecks.Card("Sol Ring", "{1}", "Artifact");
        private static readonly CardDefinition Lotus = Banned(MockDecks.Card("Black Lotus", "{0}", "Artifact"));

        private static CardDefinition Banned(CardDefinition card)
        {
            card.Legalities = new Dictionary<string, string> { ["commander"] = "banned" };
            return card;
        }

        private static GameSetup CreateSetup(params CardDefinition[] cards)
        {
            var deck = new DeckList { Name = "Mine" };
            foreach (var card in cards) deck.Mainboard.Add(new CardEntry { Name = card.Name });
            var setup = new GameSetup();
            setup.Choose(deck, cards.ToDictionary(c => CardEntry.NameKey(c.Name)));
            return setup;
        }

        [Test]
        public void ANewMatchHasTheOfficialRules()
        {
            var match = new MatchSettings();
            var rules = match.CreateRules();
            Assert.That((rules.Mulligans, rules.LethalPoison, rules.LethalCommanderDamage), Is.EqualTo((MulliganRule.Official, (int?)10, (int?)21)));
            Assert.That((match.TurnSeconds, match.AllowsBannedCards), Is.EqualTo((0, false)));
            Assert.That((rules.StartingLife, match.HighestBracket), Is.EqualTo((40, 5)));
            Assert.That(match.Describe().Where(f => f.IsChanged), Is.Empty);
        }

        [Test]
        public void TurnedOffRulesHaveNoAmount()
        {
            var rules = new MatchSettings { HasPoison = false, HasCommanderDamage = false }.CreateRules();
            Assert.That((rules.LethalPoison, rules.LethalCommanderDamage), Is.EqualTo(((int?)null, (int?)null)));
        }

        [Test]
        public void MatchSettingsAreRemembered()
        {
            var match = new MatchSettings
            {
                StartingLife = 30, ResponseSeconds = 0, HighestBracket = 3, Mulligans = MulliganRule.AllAreFree, HasCommanderDamage = false, CommanderDamage = 30, HasPoison = false, Poison = 15,
                TurnSeconds = 90, TimeOuts = 4, AllowsBannedCards = true, BannedCards = new[] { " Krenko, Mob Boss", "Fire // Ice = 100%|", "", "krenko, mob boss" }
            };
            var copy = MatchSettings.FromText(match.ToText());
            Assert.That(copy.ToText(), Is.EqualTo(match.ToText()));
            Assert.That(copy.BannedCards, Is.EqualTo(new[] { "Krenko, Mob Boss", "Fire // Ice = 100%|" }));
            Assert.That(copy.Describe().Select(f => $"{f.Name}: {f.Value}"), Is.EqualTo(new[]
            {
                "Starting life: 30", "Time to respond: No limit", "Brackets: 1 to 3", "Banned cards: Allowed", "Also banned: Krenko, Mob Boss, Fire // Ice = 100%|",
                "Turn timer: 1:30, 4 time-outs", "Mulligans: All free", "Commander damage: Off", "Poison: Off"
            }));
            Assert.That(copy.Describe().All(f => f.IsChanged), Is.True);
        }

        [Test]
        public void LocalSettingsAreRemembered()
        {
            var local = new LocalSettings { IsFullscreen = false, UpdatesItself = false, ShowsEffects = false, GetsBetas = false, FrameRate = 144, InterfaceSize = 120, Volume = 10, MusicVolume = 0, EffectsVolume = 55 };
            local.SetResolution(1920, 1080);
            local.Turn(SoundType.BoardWipe, false);
            var copy = LocalSettings.FromText(local.ToText());
            Assert.That(copy.ToText(), Is.EqualTo(local.ToText()));
            Assert.That(copy.UpdatesItself, Is.False);
            Assert.That(copy.ShowsEffects, Is.False);
            Assert.That(copy.GetsBetas, Is.False);
            Assert.That(LocalSettings.FromText(new LocalSettings().ToText()).GetsBetas, Is.Null);
            Assert.That((copy.Width, copy.FrameRate, copy.IsOn(SoundType.BoardWipe), copy.IsOn(SoundType.Instant)), Is.EqualTo((1920, 144, false, true)));
        }

        [Test]
        public void TheTimeToRespondOfOlderVersionsIsKept()
        {
            Assert.That(MatchSettings.FromText("poison=5", "response-time=10").ResponseSeconds, Is.EqualTo(10));
            Assert.That(MatchSettings.FromText("response-time=3", "response-time=10").ResponseSeconds, Is.EqualTo(3));
        }

        [TestCase(null)]
        [TestCase("nonsense\n=\nvolume=loud\nmulligans=77\nturn-seconds=")]
        public void DamagedSettingsCountAsNotSet(string saved)
        {
            Assert.That(MatchSettings.FromText(saved).ToText(), Is.EqualTo(new MatchSettings().ToText()));
            Assert.That(LocalSettings.FromText(saved).ToText(), Is.EqualTo(new LocalSettings().ToText()));
        }

        [Test]
        public void ImpossibleAmountsAreCorrected()
        {
            var match = MatchSettings.FromText("poison=0\ncommander-damage=9999\nturn-seconds=1\ntime-outs=-3");
            Assert.That((match.Poison, match.CommanderDamage, match.TurnSeconds, match.TimeOuts),
                Is.EqualTo((1, MatchSettings.MostCommanderDamage, MatchSettings.ShortestTurn, 0)));
            var local = LocalSettings.FromText("volume=500\nframe-rate=1\nwidth=800");
            Assert.That((local.Volume, local.FrameRate, local.Width), Is.EqualTo((100, LocalSettings.SlowestFrameRate, 0)));
        }

        [Test]
        public void TheChosenMonitorIsFoundAgain()
        {
            var local = new LocalSettings();
            Assert.That(local.FindMonitor(new[] { "Dell", "LG" }), Is.Null, "Nobody has chosen one.");
            local.SetMonitor("LG = 27|4K", 2);
            local = LocalSettings.FromText(local.ToText());
            Assert.That(local.FindMonitor(new[] { "LG = 27|4K", "Dell", "LG = 27|4K" }), Is.EqualTo(2), "Two can have the same name.");
            Assert.That(local.FindMonitor(new[] { "LG = 27|4K", "Dell" }), Is.EqualTo(0), "The others can have changed.");
            Assert.That(local.FindMonitor(new[] { "Dell", "Acer", "Asus" }), Is.Null, "It is not connected.");
        }

        [Test]
        public void MonitorsHaveNamesThatHelp()
        {
            Assert.That(LocalSettings.NameMonitors(new[] { ("DELL U2720Q", 3840, 2160), (@"\\.\DISPLAY2", 1920, 1080), (null, 1280, 720) }),
                Is.EqualTo(new[] { "1: DELL U2720Q, 3840 x 2160", "2: 1920 x 1080", "3: 1280 x 720" }));
        }

        [TestCase(1600, 900, 1f)]
        [TestCase(1920, 1080, 1.2f)]
        [TestCase(2560, 1440, 1.489f)]
        [TestCase(3440, 1440, 1.489f)]
        [TestCase(3840, 2160, 2.018f)]
        public void LargerScreensHaveLargerTextAndMoreRoom(int width, int height, float expected)
        {
            var scale = ScreenScale.Find(width, height, 100);
            Assert.That(scale, Is.EqualTo(expected).Within(0.001f));
            Assert.That(width / scale, Is.GreaterThan(1599.9f));
            Assert.That(height / scale, Is.GreaterThan(899.9f));
        }

        [TestCase(0, 0, true, 2560, 1440)]
        [TestCase(1920, 1080, true, 1920, 1080)]
        [TestCase(3840, 2160, true, 2560, 1440)]
        [TestCase(0, 0, false, 2176, 1224)]
        [TestCase(1600, 900, false, 1600, 900)]
        [TestCase(2560, 1440, false, 2176, 1224)]
        public void AWindowFitsOnTheScreen(int chosenWidth, int chosenHeight, bool isFullscreen, int width, int height)
        {
            var local = new LocalSettings { IsFullscreen = isFullscreen };
            local.SetResolution(chosenWidth, chosenHeight);
            Assert.That(local.FindSize(2560, 1440), Is.EqualTo((width, height)));
        }

        [Test]
        public void ResolutionsAreFewAndFitTheScreen()
        {
            var offered = new[] { (640, 480), (1280, 720), (1920, 1080), (1920, 1080), (1600, 1200), (2560, 1440), (3840, 2160) };
            Assert.That(LocalSettings.ChooseSizes(offered, 2560, 1440, (0, 0)), Is.EqualTo(new[] { (0, 0), (2560, 1440), (1920, 1080), (1280, 720) }));
            Assert.That(LocalSettings.ChooseSizes(offered, 2560, 1440, (1280, 720)), Is.EqualTo(LocalSettings.ChooseSizes(offered, 2560, 1440, (0, 0))), "The buttons stay where they are.");
            Assert.That(LocalSettings.ChooseSizes(offered, 1920, 1080, (3840, 2160)), Is.EqualTo(new[] { (0, 0), (3840, 2160), (1920, 1080), (1280, 720) }));
        }

        [Test]
        public void TheInterfaceNeverGetsTooLargeForTheScreen()
        {
            Assert.That(ScreenScale.Find(1920, 1080, 120), Is.EqualTo(1.2f).Within(0.001f));
            Assert.That(ScreenScale.Find(3840, 2160, 140), Is.EqualTo(2.4f).Within(0.001f));
            Assert.That(ScreenScale.Find(1920, 1080, 85), Is.EqualTo(1.02f).Within(0.001f));
        }

        [Test]
        public void TheVolumesMultiply()
        {
            var local = new LocalSettings { Volume = 50, EffectsVolume = 50, MusicVolume = 100 };
            local.Turn(SoundType.Creature, false);
            Assert.That((local.MusicLoudness, local.GetLoudness(SoundType.Instant), local.GetLoudness(SoundType.Creature)), Is.EqualTo((0.5f, 0.25f, 0f)));
        }

        [Test]
        public void ADeckWithABannedCardCannotStartUnlessThatIsAllowed()
        {
            var setup = CreateSetup(Ring, Lotus);
            Assert.That(setup.CanStart, Is.False);
            Assert.That(setup.Hint, Does.Contain("Your deck").And.Contain("Black Lotus").And.Not.Contain("Sol Ring"));
            setup.Match.AllowsBannedCards = true;
            Assert.That(setup.CanStart, Is.True);
        }

        [Test]
        public void YouCanBanMoreCards()
        {
            var setup = CreateSetup(Ring);
            Assert.That(setup.CanStart, Is.True);
            setup.Match.BannedCards = new[] { "sol ring" };
            setup.Match.AllowsBannedCards = true;
            Assert.That(setup.CanStart, Is.False, "Your own list still counts.");

            var bots = setup.PracticeDecks[0].Commanders[0].Name;
            setup.Match.BannedCards = new[] { bots };
            Assert.That(setup.Hint, Does.Contain("Bot 1").And.Contain(bots));
        }

        [Test]
        public void EverySoundCanBeHeardAndNoneIsDistorted()
        {
            var sounds = Enum.GetValues(typeof(SoundType)).Cast<SoundType>().Select(SoundMaker.Create).Append(SoundMaker.CreateMusic());
            foreach (var sound in sounds)
            {
                Assert.That(sound.Any(float.IsNaN), Is.False);
                Assert.That(sound.Max(Math.Abs), Is.EqualTo(0.8f).Within(0.001f));
                Assert.That(Math.Abs(sound[0] - sound[sound.Length - 1]), Is.LessThan(0.05f), "Ends without a click.");
            }
        }
    }
}

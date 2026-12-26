using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;

namespace Commander.Core.State
{
    /// <summary>
    /// The keywords the engine carries out. Those that end in "from" or "Ward" are followed by more text, such
    /// as "Protection from red" or "Ward {2}".
    /// </summary>
    public static class Keyword
    {
        public const string Flying = "Flying";
        public const string Reach = "Reach";
        public const string Menace = "Menace";
        public const string FirstStrike = "First strike";
        public const string DoubleStrike = "Double strike";
        public const string Deathtouch = "Deathtouch";
        public const string Trample = "Trample";
        public const string TrampleOverPlaneswalkers = "Trample over planeswalkers";
        public const string Lifelink = "Lifelink";
        public const string Infect = "Infect";
        public const string Wither = "Wither";
        public const string Toxic = "Toxic";
        public const string Vigilance = "Vigilance";
        public const string Haste = "Haste";
        public const string Defender = "Defender";
        public const string Hexproof = "Hexproof";
        public const string HexproofFrom = "Hexproof from ";

        /// <summary>Follows <see cref="HexproofFrom"/>.</summary>
        internal const string Abilities = "activated and triggered abilities";
        public const string Shroud = "Shroud";
        public const string Indestructible = "Indestructible";
        public const string Flash = "Flash";
        public const string Fear = "Fear";
        public const string Intimidate = "Intimidate";
        public const string Shadow = "Shadow";
        public const string Skulk = "Skulk";
        public const string Horsemanship = "Horsemanship";
        public const string ProtectionFrom = "Protection from ";
        public const string Ward = "Ward";
        public const string Fuse = "Fuse";
        public const string Kicker = "Kicker";
        public const string Flashback = "Flashback";
        public const string Evoke = "Evoke";
        public const string Convoke = "Convoke";
        public const string Delve = "Delve";
        public const string Improvise = "Improvise";

        /// <summary>Another player may pay for some of the generic mana (702.132).</summary>
        public const string Assist = "Assist";

        /// <summary>Attackers with it can form a band, and it changes who divides combat damage (702.22).</summary>
        public const string Banding = "Banding";

        /// <summary>Followed by which others, such as "legendary creatures". A special kind of banding (702.22b).</summary>
        public const string BandsWithOther = "Bands with other ";
        public const string SplitSecond = "Split second";
        public const string Rebound = "Rebound";
        public const string Daybound = "Daybound";
        public const string Nightbound = "Nightbound";
        public const string Riot = "Riot";

        /// <summary>It may enter with a +1/+1 counter, and can't block as long as it has one (702.98).</summary>
        public const string Unleash = "Unleash";
        public const string Phasing = "Phasing";
        public const string Buyback = "Buyback";

        /// <summary>Followed by the number of the player who did it, because goaded creatures avoid that player.</summary>
        public const string GoadedBy = "Goaded by player ";

        /// <summary>"This card is every creature type", in every zone.</summary>
        public const string Changeling = "Changeling";

        // These are sentences on cards and not keywords, but they work the same way.
        public const string CannotBeBlocked = "Can't be blocked";
        public const string CannotBlock = "Can't block";
        internal const string CannotAttackAlone = "Can't attack alone";
        internal const string CannotBlockAlone = "Can't block alone";
        internal const string OnlyAttacksAlone = "Can only attack alone";
        public const string CannotAttack = "Can't attack";
        public const string UmbraArmor = "Umbra armor";
        public const string MustAttack = "Attacks each combat if able";
        public const string MustBlock = "Blocks each combat if able";

        /// <summary>At least one creature has to block it.</summary>
        public const string MustBeBlocked = "Must be blocked if able";
        public const string MustBeBlockedByAll = "All creatures able to block it do so";
        public const string CannotBeCountered = "Can't be countered";
        public const string AttacksDespiteDefender = "Can attack as though it didn't have defender";
        public const string NeedsAllBlockers = "Can't be blocked unless all creatures defending player controls block it";
        public const string NeedsThreeBlockers = "Can't be blocked except by three or more creatures";
        public const string OnlyOneBlocker = "Can't be blocked by more than one creature";
        public const string BlocksOnlyFlying = "Can block only creatures with flying";
        public const string BlocksAnyNumber = "Can block any number of creatures";

        /// <summary>Followed by how many more attackers than one. Several of them count together.</summary>
        internal const string BlocksMore = "Can block more than one creature, additional: ";
        public const string DamageByToughness = "Assigns combat damage equal to its toughness";
        public const string CannotBeSacrificed = "Can't be sacrificed";

        /// <summary>It can't be returned to a hand to pay for beam me up (702.196b).</summary>
        public const string CannotBeBeamedUp = "Can't be beamed up";
        internal const string NoCombatDamage = "Assigns no combat damage";
        public const string Ascend = "Ascend";
        public const string Paradigm = "Paradigm";

        /// <summary>For the rest of the game its controller can't cast spells, and copies it at the beginning of each of their upkeeps (702.50).</summary>
        public const string Epic = "Epic";
        public const string StartYourEngines = "Start your engines!";

        /// <summary>Creatures belong to one of three sectors (702.158).</summary>
        public const string SpaceSculptor = "Space sculptor";

        /// <summary>Can't block, and is sacrificed at end of combat when it attacks.</summary>
        public const string Decayed = "Decayed";

        /// <summary>For encore, with the number of the player that it has to attack, or the numbers of several of whom it attacks one.</summary>
        internal const string MustAttackPlayer = "Attacks player ";
        /// <summary>For "target creature blocks it this turn if able", with the number of the attacking card.</summary>
        internal const string MustBlockCard = "Blocks card ";

        /// <summary>"Attacks a player other than you if able", which is not the same as goaded. Followed by the id of that player.</summary>
        internal const string AttacksOthersThan = "Attacks others than player ";
        public const string MayStayTapped = "You may choose not to untap it during your untap step";
        public const string DoesNotUntap = "Doesn't untap during your untap step";

        /// <summary>Nothing untaps it, whatever it is (Frozen in Ice).</summary>
        internal const string CannotBecomeUntapped = "Can't become untapped";

        /// <summary>Keywords without any further text, in the way cards write them.</summary>
        internal static readonly string[] Simple =
        {
            Daybound, Nightbound, Flying, Reach, Menace, FirstStrike, DoubleStrike, Deathtouch, Trample, TrampleOverPlaneswalkers, Lifelink, Infect, Wither, Vigilance, Haste,
            Defender, Hexproof, Shroud, Indestructible, Flash, Fear, Intimidate, Shadow, Skulk, Horsemanship, Changeling, Convoke, Delve, Improvise, Assist, Banding,
            SplitSecond, Rebound, Riot, Unleash, Phasing, UmbraArmor, Ascend, Paradigm, Epic, Decayed, SpaceSculptor
        };

        /// <summary>
        /// Whether this is something that is said about a permanent and not an ability it has. "Loses all abilities" does not
        /// take it away, and it is only decided at the end whom it is about.
        /// </summary>
        internal static bool IsRestriction(string keyword) => Restrictions.Contains(keyword) ||
            keyword.StartsWith(BlocksMore, StringComparison.Ordinal) || keyword.StartsWith(GoadedBy, StringComparison.Ordinal) || keyword.StartsWith(MustAttackPlayer, StringComparison.Ordinal) ||
            keyword.StartsWith(MustBlockCard, StringComparison.Ordinal) || keyword.StartsWith(AttacksOthersThan, StringComparison.Ordinal);

        private static readonly string[] Restrictions =
        {
            CannotBeBlocked, CannotBlock, CannotAttack, CannotAttackAlone, CannotBlockAlone, OnlyAttacksAlone, MustAttack, MustBlock, MustBeBlocked, MustBeBlockedByAll, AttacksDespiteDefender, NeedsThreeBlockers, OnlyOneBlocker, BlocksOnlyFlying, BlocksAnyNumber, DoesNotUntap, CannotBecomeUntapped, MayStayTapped,
            DamageByToughness, CannotBeSacrificed, CannotBeBeamedUp, NoCombatDamage
        };

        private static readonly string[] KindsOfLand = { "Snow", "Legendary", "Basic", "Nonbasic", "Artifact" };
        private static readonly string[] WalkedOn = { "Land", "Plains", "Island", "Swamp", "Mountain", "Forest", "Desert" };

        /// <summary>"Swampwalk", "Legendary landwalk", "Snow swampwalk" and so on, in the way cards write them (702.14a).</summary>
        internal static readonly string[] Landwalks = WalkedOn.Skip(1).Select(type => type + "walk")
            .Concat(KindsOfLand.SelectMany(kind => WalkedOn.Select(type => $"{kind} {type.ToLowerInvariant()}walk"))).ToArray();

        internal static bool IsLandwalk(string keyword) => keyword.EndsWith("walk", StringComparison.OrdinalIgnoreCase);

        private static IEnumerable<string> GetWalkedOn(string landwalk) => landwalk.Substring(0, landwalk.Length - "walk".Length).Split(' ').Select(Wording.Capitalize);

        /// <summary>Whether a creature with this landwalk can't be blocked by whoever controls this permanent (702.14c).</summary>
        internal static bool IsWalkedOn(string landwalk, CardInstance permanent) => permanent.Effective.HasType("Land") &&
            GetWalkedOn(landwalk).All(word => word == "Nonbasic" ? !permanent.Effective.HasType("Basic") : permanent.Effective.HasType(word));

        /// <summary>"A Swamp", "a legendary land", "a snow Swamp".</summary>
        internal static string DescribeWalkedOn(string landwalk) =>
            Wording.AddArticle(string.Join(" ", GetWalkedOn(landwalk).Select(word => Subtypes.LandTypes.Contains(word) ? word : word.ToLowerInvariant())));

        internal static bool Is(string text, string keyword) => string.Equals(text, keyword, StringComparison.OrdinalIgnoreCase);

        /// <summary>Ward is a triggered ability (702.21a), although the engine keeps it as a word. Other such abilities are triggers here as well.</summary>
        internal static bool IsTriggered(string keyword) => keyword.StartsWith(Ward, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What comes after "protection from" and "hexproof from".</summary>
    internal static class Quality
    {
        private const string PlayerNumber = "player ";

        /// <summary>"Hexproof from each of its colors": the colors of the card that has it.</summary>
        internal const string OwnColors = "each of its colors";

        /// <summary>For "protection from that player": everything that this player controls.</summary>
        internal static string OfPlayer(int playerId) => PlayerNumber + (playerId + 1);

        /// <summary>False for a text the engine cannot check, such as "protection from the chosen color".</summary>
        public static bool IsSupported(string quality) => Resolve(quality) != null;

        /// <param name="quality">For example "red" or "creatures".</param>
        /// <param name="source">What may have the quality.</param>
        /// <param name="controllerId">Who controls the protected permanent.</param>
        public static bool Matches(string quality, CardInstance source, int controllerId) => Resolve(quality)?.Invoke(source, controllerId) == true;

        private static Func<CardInstance, int, bool> Resolve(string quality)
        {
            switch (quality.ToLowerInvariant())
            {
                case "white": return (c, _) => c.Effective.Colors.Contains(ManaType.W);
                case "blue": return (c, _) => c.Effective.Colors.Contains(ManaType.U);
                case "black": return (c, _) => c.Effective.Colors.Contains(ManaType.B);
                case "red": return (c, _) => c.Effective.Colors.Contains(ManaType.R);
                case "green": return (c, _) => c.Effective.Colors.Contains(ManaType.G);
                case "each color":
                case "all colors": return (c, _) => c.Effective.Colors.Count > 0;
                case "colorless": return (c, _) => c.Effective.Colors.Count == 0;
                case "monocolored": return (c, _) => c.Effective.Colors.Count == 1;
                case "multicolored": return (c, _) => c.Effective.Colors.Count > 1;
                case "everything": return (_, __) => true;
                case "each of your opponents": return (c, controllerId) => c.ControllerId != controllerId;
                // Something that is cast now or was cast this turn, whatever it is.
                case "spells": return (c, _) => c.Zone == ZoneType.Stack;
                case "permanents that were cast this turn": return (c, _) => c.Zone == ZoneType.Battlefield && c.CastFrom != null &&
                    c.Game.History.Any(e => e.Type == TriggerType.EntersBattlefield && e.Card == c && e.Snapshot.ZoneChangeCount == c.ZoneChangeCount);
                // Asked where targets are chosen, because the source alone does not say it.
                case Keyword.Abilities: return (_, __) => false;
                case "artifacts": return (c, _) => c.Effective.HasType("Artifact");
                case "creatures": return (c, _) => c.Effective.HasType("Creature");
                case "enchantments": return (c, _) => c.Effective.HasType("Enchantment");
                case "instants": return (c, _) => c.Effective.HasType("Instant");
                case "sorceries": return (c, _) => c.Effective.HasType("Sorcery");
                case "planeswalkers": return (c, _) => c.Effective.HasType("Planeswalker");
                case "lands": return (c, _) => c.Effective.HasType("Land");
                case "snow": return (c, _) => c.Effective.HasType("Snow");
                case "noncreature permanents": return (c, _) => c.Zone == ZoneType.Battlefield && !c.Effective.HasType("Creature");
                case "ring-bearers": return (c, _) => c.Game.Players.Any(p => p.RingBearer == c);
                case OwnColors: return (_, __) => false; // Depends on the protected card, so CardInstance.HasQualityKeyword asks for it.
                case "demons": return (c, _) => c.Effective.HasType("Demon");
                case "dragons": return (c, _) => c.Effective.HasType("Dragon");
                case "humans": return (c, _) => c.Effective.HasType("Human");
                case "vampires": return (c, _) => c.Effective.HasType("Vampire");
                case "werewolves": return (c, _) => c.Effective.HasType("Werewolf");
                case "zombies": return (c, _) => c.Effective.HasType("Zombie");
                default:
                    if (quality.StartsWith(PlayerNumber, StringComparison.OrdinalIgnoreCase) && int.TryParse(quality.Substring(PlayerNumber.Length), out var seat)) return (c, _) => c.ControllerId == seat - 1;
                    var number = System.Text.RegularExpressions.Regex.Match(quality, @"^mana value (\d+) or (less|greater)$");
                    if (number.Success)
                    {
                        var limit = int.Parse(number.Groups[1].Value);
                        return number.Groups[2].Value == "less" ? (Func<CardInstance, int, bool>)((c, _) => c.ManaValue <= limit) : (c, _) => c.ManaValue >= limit;
                    }
                    var exact = System.Text.RegularExpressions.Regex.Match(quality, @"^mana value (\d+)$");
                    if (exact.Success)
                    {
                        var value = int.Parse(exact.Groups[1].Value);
                        return (c, _) => c.ManaValue == value;
                    }
                    var marked = System.Text.RegularExpressions.Regex.Match(quality, "^permanents with ([a-z]+) counters on them$");
                    if (marked.Success) return (c, _) => c.Zone == ZoneType.Battlefield && c.GetCounters(marked.Groups[1].Value) > 0;
                    // "Protection from non-Spirit creatures" and "from legendary creatures"
                    var creatures = System.Text.RegularExpressions.Regex.Match(quality, "^(non-)?([A-Za-z]+) creatures$");
                    if (creatures.Success)
                    {
                        var (isNot, word) = (creatures.Groups[1].Success, creatures.Groups[2].Value);
                        var kind = word == "legendary" ? "Legendary" : char.IsUpper(word[0]) ? Cards.Subtypes.Find(word) : null;
                        return kind == null ? (Func<CardInstance, int, bool>)null : (c, _) => c.Effective.HasType("Creature") && c.Effective.HasType(kind) != isNot;
                    }
                    // "Protection from Wizards"
                    var type = quality.Length > 0 && char.IsUpper(quality[0]) ? Cards.Subtypes.Find(quality) : null;
                    return type == null ? (Func<CardInstance, int, bool>)null : (c, _) => c.Effective.HasType(type);
            }
        }
    }
}

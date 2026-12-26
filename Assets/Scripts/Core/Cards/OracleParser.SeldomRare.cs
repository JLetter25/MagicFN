using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    /// <summary>
    /// The last of the seldom played cards that need a rule of their own: whole lines, conditions, events and rules that are always true.
    /// Only used for lines that nothing else explains. OracleParser.SeldomRareScenes.cs has their sentences, and <see cref="SeldomRare"/>
    /// what the longer ones do.
    /// </summary>
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] OddRewords = new[]
        {
            // The next one is this turn's only until this turn's upkeep has begun, when nobody can do anything yet.
            (@"\bat the beginning of the next upkeep\b", "at the beginning of the next turn's upkeep"),
            // The number is what is sacrificed, and nobody is asked for it before that.
            (@"\byou may sacrifice X ([A-Z][a-z]+s)\. When you do, ", "you may choose X and sacrifice X $1. When you do, "),
            (@"\bexile a number of cards from the top of your library equal to ([^.]+)\.", "exile the top X cards of your library, where X is $1."),
            // Capricopian
            (@" Only the player ~ is attacking may activate this ability and only during the declare attackers step\.", " Only your opponents may activate this ability. Activate only during the declare attackers step and only if ~ is attacking you."),
            // Both last equally long.
            (@"\buntil your next turn, (you may cast [^,.]+ as though they had flash), and ([^.]+)\.", "until your next turn, $1. Until your next turn, $2.")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        private bool _choosesTwoColors;

        private static readonly Reading<object>[] OddLines =
        {
            // Enduring Angel
            new Reading<object>(@"If your life total would be reduced to 0 or less, instead transform ~ and your life total becomes (?<n>\d+)\. Then if ~ didn't transform this way, you lose the game\.", (p, m) =>
            {
                p._behavior.Statics.Add(new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.TransformsAtNoLife) { Player = Side.You, Number = int.Parse(m.Groups["n"].Value) } });
                return true;
            }),
            // Night Shift of the Living Dead
            new Reading<object>(@"After you roll a die, you may pay (?<n>\d+) life\. If you do, increase or decrease the result by 1\. Do this only once each turn\.", (p, m) =>
            {
                p._behavior.Statics.Add(new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.ShiftsDie) { Player = Side.You, Number = int.Parse(m.Groups["n"].Value) } });
                return true;
            }),
            new Reading<object>(@"As ~ enters, choose a planeswalker type\.", (p, m) =>
            {
                if (p._behavior.ChoosesTypeFrom != null) return null;
                p._behavior.ChoosesTypeFrom = Subtypes.AllPlaneswalkerTypes;
                return true;
            }),
            new Reading<object>(@"As ~ enters, choose two colors\.", (p, m) =>
            {
                if (p._behavior.ChoosesTypeFrom != null) return null;
                p._behavior.ChoosesTypeFrom = ColorPair.All;
                return p._choosesTwoColors = true;
            }),
            new Reading<object>(@"Whenever you cast a spell, if it's at least one of the chosen colors, you gain (?<n>\d+) life for each of the chosen colors it is\.", (p, m) =>
            {
                if (!p._choosesTwoColors) return null;
                var (each, shared) = (int.Parse(m.Groups["n"].Value), new Amount("the chosen colors it is", SeldomRare.CountChosenColors));
                p.AddTrigger(m.Value, new TriggerCondition(TriggerType.CastSpell) { Player = Side.You }, new GainLife(PlayerSet.You, new Amount("life for each of the chosen colors it is", c => each * shared.Evaluate(c))),
                    new Condition("it's at least one of the chosen colors", c => shared.Evaluate(c) > 0));
                return true;
            })
        };

        // ---------------------------------------------------------------- Events

        private static readonly Reading<List<TriggerCondition>>[] OddEvents =
        {
            new Reading<List<TriggerCondition>>("you choose to put one or more cards on the bottom of your library while scrying", (p, m) =>
            {
                p._scope.ThatMuch = Amount.FromTrigger;
                return One(new TriggerCondition(TriggerType.ScriesToBottom) { Player = Side.You });
            }),
            // Market Gnome: also while the mana for it is made.
            new Reading<List<TriggerCondition>>("~ is exiled from the battlefield while you're activating a craft ability", (p, m) => One(new TriggerCondition(TriggerType.LeavesBattlefield, TriggerSubject.Source)
            {
                Fits = (e, c) => e.MovesTo == ZoneType.Exile && e.CrafterId == c.ControllerId
            })),
            new Reading<List<TriggerCondition>>("players finish voting", (p, m) => One(new TriggerCondition(TriggerType.FinishesVoting))),
            new Reading<List<TriggerCondition>>("the creature put onto the battlefield with ~ leaves the battlefield", (p, m) => One(new TriggerCondition(TriggerType.LeavesBattlefield)
            {
                Fits = (e, c) => e.Snapshot != null && c.Source.HasPutOntoBattlefield.Contains((e.Card.InstanceId, e.Snapshot.ZoneChangeCount))
            }))
        };

        // ---------------------------------------------------------------- Conditions

        private static readonly Reading<Condition>[] OddConditions =
        {
            new Reading<Condition>("~ is attacking you", (p, m) => new Condition("it is attacking you", c => c.Source.AttackTarget.PlayerId == c.ControllerId))
        };

        // ---------------------------------------------------------------- Rules that are always true

        private static readonly StaticRule[] OddStatics =
        {
            // Deification. The damage is dealt all the same.
            new StaticRule("if damage dealt to an? (?<what>[^,]+?) would result in all loyalty counters on it being removed, instead all but one of those counters are removed", (p, m) =>
                p.ParsePermanents(m.Groups["what"].Value) is CardFilter what ? Only(m, new RuleChange(RuleType.KeepsLastLoyalty) { Player = Side.Any, Cards = what }) : null),
            // Koh, the Face Stealer
            new StaticRule("~ has all activated and triggered abilities of the last chosen card", (p, m) => new[]
            {
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Change = new Modification { ActivatedOf = SeldomLast.FindLastChosen, AlsoTriggeredOf = true } }
            }),
            new StaticRule(@"creatures can't attack you(?<walkers> or planeswalkers you control)? unless their controller pays (?<n>\d+) life for each (?:of those creatures|creature they control that's attacking you)", (p, m) =>
                Only(m, new RuleChange(RuleType.AttackTax) { Player = Side.You, PaysLifeInstead = true, Number = int.Parse(m.Groups["n"].Value), OnlyToPlayers = !m.Groups["walkers"].Success })),
            // The line by itself is known already. This is for "Until your next turn, ...".
            new StaticRule(@"each (?<what>[^,.]+? you control) enters with an additional (?<type>[+-]1/[+-]1) counter on it", (p, m) => p.EntersWithExtra(m, _ => 1)),
            new StaticRule("if (?:~|this permanent) would be put into a graveyard, you may put it on top of its owner's library instead", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.MayGoToLibrary) }
            })
        };
    }
}

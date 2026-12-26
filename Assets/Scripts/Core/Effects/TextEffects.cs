using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>Changes of what is written on a card (612).</summary>
    internal static class TextScripts
    {
        /// <summary>"Change the text of target permanent by replacing all instances of one color word with another or one basic land type with another."</summary>
        /// <param name="to">The new word. Null when the player chooses it as well.</param>
        /// <param name="not">What the new word can't be, or null.</param>
        public static IEnumerable<ChoiceRequest> ReplaceWords(EffectContext c, CardSet cards, IReadOnlyList<WordKind> kinds, string to, string not, Duration lasts)
        {
            foreach (var card in cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield || o.Zone == ZoneType.Stack).ToList())
            {
                var found = kinds.SelectMany(kind => FindWords(card.Face, kind).Select(word => (Kind: kind, Word: word))).ToList();
                if (found.Count == 0 && to == null)
                {
                    c.Game.Write($"{card.Name} has no such word.");
                    continue;
                }
                var (chosen, other) = (found.FirstOrDefault(), to);
                if (kinds.Contains(WordKind.CreatureType))
                {
                    // Those that it has come first. Any other can be chosen too when the new one is fixed, but changes nothing.
                    var types = found.Select(f => f.Word).ToList();
                    if (to != null) types.AddRange(OracleParser.GetWords(WordKind.CreatureType).Where(t => t != to && !types.Contains(t)));
                    var ask = new ChoiceRequest(ChoiceType.CreatureType, c.ControllerId, $"{c.Source.Name}: which creature type becomes {to ?? "another one"} in the text of {card.Name}?", types.Where(t => t != to).Select(t => new ChoiceOption(t)), card.InstanceId);
                    yield return ask;
                    chosen = (WordKind.CreatureType, ask.Answer.Label);
                    if (to == null)
                    {
                        // The types that are in the game are the likely ones.
                        var used = new HashSet<string>(c.State.Battlefield.Where(o => o.IsCreature).SelectMany(o => o.Effective.Types));
                        var next = new ChoiceRequest(ChoiceType.CreatureType, c.ControllerId, $"{c.Source.Name}: what does {chosen.Word} become in the text of {card.Name}?",
                            OracleParser.GetWords(WordKind.CreatureType).Where(t => t != chosen.Word && t != not).OrderBy(t => used.Contains(t) ? 0 : 1).Select(t => new ChoiceOption(t)), card.InstanceId);
                        yield return next;
                        other = next.Answer.Label;
                    }
                }
                else
                {
                    var changes = found.SelectMany(f => OracleParser.GetWords(f.Kind).Where(w => w != f.Word).Select(w => (f.Kind, From: f.Word, To: w))).ToList();
                    var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which word changes in the text of {card.Name}?",
                        changes.Select((change, i) => new ChoiceOption($"{change.From} becomes {change.To}", value: i)), card.InstanceId);
                    yield return ask;
                    (chosen, other) = ((changes[ask.Value].Kind, changes[ask.Value].From), changes[ask.Value].To);
                }
                Change(c, card, new TextChange(chosen.Kind, chosen.Word, other) { Lasts = lasts });
                c.Game.Write($"{card.Name} says {other} instead of {chosen.Word}.");
            }
        }

        /// <summary>"For as long as ~ remains on the battlefield, exchange the text boxes of those creatures." Nothing happens when one of them is gone (612.5).</summary>
        public static void ExchangeBoxes(EffectContext c, CardSet cards)
        {
            var both = cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList();
            if (both.Count != 2 || !c.IsSourceStillThere) return;
            var (source, changes) = (c.Source, c.Source.ZoneChangeCount);
            both[0].ExchangeText(both[1], () => source.Zone != ZoneType.Battlefield || source.ZoneChangeCount != changes);
            c.Game.Write($"{both[0].Name} and {both[1].Name} exchange text boxes.");
        }

        /// <summary>The words of a kind that stand in a text or in a type line.</summary>
        private static IEnumerable<string> FindWords(CardCharacteristics face, WordKind kind) => OracleParser.GetWords(kind).Where(word =>
            (kind != WordKind.Color && face.HasType(word)) || OracleParser.ReplaceWord(kind, face.OracleText, face.Name, word, OracleParser.GetWords(kind).First(w => w != word)) != face.OracleText);

        /// <summary>Changes a text. A spell then does what is written now, with everything that was chosen for it.</summary>
        private static void Change(EffectContext c, CardInstance card, TextChange change)
        {
            var spell = card.Zone == ZoneType.Stack ? c.State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == card.InstanceId) : null;
            var before = card.Face.Behavior;
            card.ChangeText(change);
            spell?.ReadAgain(before, card.Face.Behavior);
        }
    }
}

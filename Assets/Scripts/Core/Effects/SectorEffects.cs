using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What Space Beleren does with the sectors of creatures (702.158d).</summary>
    internal static class SectorScripts
    {
        /// <summary>"... each creature in the sector of your choice": the effect is about the selected cards.</summary>
        public static IEnumerable<ChoiceRequest> ForOne(EffectContext c, Effect effect)
        {
            var ask = new ChoiceRequest(ChoiceType.Sector, c.ControllerId, $"{c.Source.Name}: choose a sector.",
                GameEngine.Sectors.Select((s, i) => new ChoiceOption(GameEngine.DescribeSector(c.State, s), value: i)));
            yield return ask;
            var sector = GameEngine.Sectors[ask.Answer.Value];
            c.Selected.Clear();
            c.Selected.AddRange(c.State.Battlefield.Where(o => o.IsCreature && o.Sector == sector).Select(o => o.InstanceId));
            foreach (var request in effect.Run(c)) yield return request;
        }

        /// <summary>"Creatures in each sector can be blocked this turn only by creatures in the same sector."</summary>
        public static void Separate(EffectContext c, string text)
        {
            foreach (var sector in GameEngine.Sectors)
            {
                CardFilter InIt() => new CardFilter($"creatures in the {sector} sector", "Creature") { Where = (o, _) => o.Sector == sector };
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = new RuleChange(RuleType.BlockRestriction) { Cards = InIt(), OtherCards = InIt() } }, Duration.EndOfTurn);
            }
        }
    }
}

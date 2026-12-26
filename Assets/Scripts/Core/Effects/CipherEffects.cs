using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// Cipher (702.99): the spell card may be exiled encoded on a creature of its player. As long as both stay where they are, whoever
    /// controls the creature may cast a copy each time it deals combat damage to a player.
    /// </summary>
    internal sealed class EncodeSpell : Effect
    {
        private const string Text = "Whenever this creature deals combat damage to a player, you may cast a copy of the encoded card without paying its mana cost.";

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var card = context.Source;
            var creatures = context.State.Battlefield.Where(c => c.IsCreature && c.ControllerId == context.ControllerId).ToList();
            // A copy of a spell is no card (702.99a).
            if (card.IsToken || card.Zone != ZoneType.Stack || card.HasLeftGame || creatures.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Card, context.ControllerId, $"{card.Name}: which creature do you want to encode it on? Whenever that creature deals combat damage to a player, you may cast a copy of this spell for free.",
                creatures.Select(c => new ChoiceOption(c.Name, c.InstanceId) { Target = GameTarget.Card(c.InstanceId) }).Append(new ChoiceOption("None of them")), card.InstanceId);
            yield return ask;
            if (!(ask.Answer.Target.CardId is int id)) yield break;
            context.Game.MoveCards(new[] { card.InstanceId }, ZoneType.Exile);
            if (card.Zone != ZoneType.Exile) yield break;
            var moves = card.ZoneChangeCount;
            var behavior = new CardBehavior();
            behavior.Triggers.Add(new TriggeredAbility(Text, new TriggerCondition(TriggerType.DealsCombatDamage, TriggerSubject.Source) { OnlyToPlayers = true }, new Mode(Text, new CastCopyFromExile(card)))
            {
                Condition = new Condition($"{card.Name} is still exiled", _ => card.Zone == ZoneType.Exile && card.ZoneChangeCount == moves)
            });
            context.Game.AddContinuousEffect(new ContinuousEffect(new[] { context.State.GetCard(id) }, new Modification { Abilities = behavior }, Duration.Permanent, context.ControllerId));
        }
    }
}

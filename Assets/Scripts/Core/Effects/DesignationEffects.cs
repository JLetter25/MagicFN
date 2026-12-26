using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>"You may sacrifice a creature", and the creature that did it "exploits" the other one.</summary>
    internal sealed class Exploit : Effect
    {
        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var creatures = context.Controller.Battlefield.Where(c => c.IsCreature && !c.HasKeyword(Keyword.CannotBeSacrificed)).ToList();
            if (creatures.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: sacrifice a creature?", creatures, "Sacrifice {0}", "Sacrifice nothing");
            yield return ask;
            if (ask.CardId == null) yield break;
            var card = context.State.GetCard(ask.CardId.Value);
            // Told first, because whatever sees it may be what is sacrificed.
            context.Game.Report(new TriggerEvent(TriggerType.Exploits) { Card = card, Snapshot = new CardSnapshot(card), Source = context.Source, PlayerId = context.ControllerId });
            context.Game.Sacrifice(new[] { card.InstanceId });
        }
    }

    /// <summary>"Unlock a locked door of a Room you control."</summary>
    internal sealed class UnlockDoor : Effect
    {
        private readonly CardSet _rooms;

        public UnlockDoor(CardSet rooms) => _rooms = rooms;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            foreach (var room in _rooms.Find(context).Where(r => r.IsRoom).ToList())
            {
                if (room.CurrentFaceIndex == SpecialFace.RoomWithBothDoors) continue;
                var half = 1 - room.CurrentFaceIndex;
                if (room.CurrentFaceIndex == SpecialFace.RoomWithoutDoors)
                {
                    var ask = new ChoiceRequest(ChoiceType.Mode, context.ControllerId, $"{context.Source.Name}: which door do you unlock?",
                        Enumerable.Range(0, 2).Select(i => new ChoiceOption("Unlock " + room.GetFace(i).Name, room.InstanceId, i)), room.InstanceId);
                    yield return ask;
                    half = ask.Value;
                }
                context.Game.UnlockDoor(room.InstanceId, half);
            }
        }
    }
}

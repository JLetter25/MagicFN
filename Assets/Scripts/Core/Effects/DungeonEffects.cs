using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>"Venture into the dungeon" and "venture into Undercity" (rule 701.49).</summary>
    internal sealed class Venture : Effect
    {
        private readonly PlayerSet _who;

        public Venture(PlayerSet who) => _who = who;

        /// <summary>For the initiative, whose dungeon can only be entered that way.</summary>
        public bool IsUndercity { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var player in _who.Find(context).ToList())
            {
                var dungeon = Dungeons.Find(player);
                var next = dungeon == null ? null : Dungeons.FindRoom(player).Next;
                if (next == null || next.Count == 0)
                {
                    if (dungeon != null) context.Game.CompleteDungeon(player.PlayerId);
                    var names = IsUndercity ? new List<string> { Dungeons.Undercity } : Dungeons.Common.ToList();
                    var which = 0;
                    if (names.Count > 1)
                    {
                        var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{context.Source.Name}: which dungeon do you enter?",
                            names.Select((n, i) => new ChoiceOption($"{n} ({Dungeons.GetRooms(n).Count} rooms)", value: i)), context.Source.InstanceId);
                        yield return ask;
                        which = ask.Value;
                    }
                    context.Game.EnterRoom(player.PlayerId, names[which], 1);
                    continue;
                }
                var name = dungeon.Definition.Name;
                var room = next[0];
                if (next.Count > 1)
                {
                    var rooms = Dungeons.GetRooms(name);
                    var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{name}: which room do you go to?",
                        next.Select(n => new ChoiceOption($"{rooms[n - 1].Name}: {rooms[n - 1].Text}", value: n)), context.Source.InstanceId);
                    yield return ask;
                    room = ask.Value;
                }
                context.Game.EnterRoom(player.PlayerId, name, room);
            }
        }
    }

    /// <summary>The rooms that need a script of their own.</summary>
    internal static class DungeonScripts
    {
        /// <summary>Mad Wizard's Lair: only one of the three cards that were just drawn.</summary>
        public static IEnumerable<ChoiceRequest> DrawAndCast(EffectContext c)
        {
            var before = c.Controller.Hand.ToList();
            foreach (var request in Draws.Take(c, c.ControllerId, 3)) yield return request;
            var drawn = c.Controller.Hand.Except(before).ToList();
            c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", drawn.Select(o => o.Name))}.");
            foreach (var request in new CastNow(new CardSet("those cards", _ => drawn.Where(o => o.Zone == ZoneType.Hand))).Run(c)) yield return request;
        }

        /// <summary>Throne of the Dead Three.</summary>
        public static IEnumerable<ChoiceRequest> Throne(EffectContext c)
        {
            var cards = c.Controller.Library.Take(10).ToList();
            c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", cards.Select(o => o.Name))}.");
            var creatures = cards.Where(o => o.Face.IsCreature).ToList();
            if (creatures.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which creature do you put onto the battlefield?", creatures, "{0}").Showing(cards);
                yield return ask;
                var card = c.State.GetCard(ask.CardId.Value);
                foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
                if (card.Zone == ZoneType.Battlefield)
                {
                    c.Game.AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, 3);
                    c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { Keywords = new[] { Keyword.Hexproof } }, Duration.UntilYourNextTurn, c.ControllerId));
                }
            }
            c.Game.Shuffle(c.ControllerId);
        }
    }
}

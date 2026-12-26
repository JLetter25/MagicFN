using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>
    /// What the monarch, the city's blessing, the Ring and speed do. The rules give these abilities to players without a card,
    /// but cards in the command zone show everybody who has them.
    /// </summary>
    internal static class Designations
    {
        public const string Layout = "designation";
        public const string Monarch = "The Monarch";
        public const string Initiative = "The Initiative";
        public const string CitysBlessing = "City's Blessing";
        public const string EnduringStory = "Enduring Story";
        public const string Ring = "The Ring";
        public const string Speed = "Speed";
        public const string Radiation = "Radiation";
        public const int MaximumSpeed = 4;

        public static CardDefinition Create(string name) => new CardDefinition
        {
            Id = "designation:" + name, OracleId = "designation:" + name, Name = name, Layout = Layout,
            TypeLine = Dungeons.FindText(name) == null ? "Emblem" : Dungeons.TypeLine, OracleText = Dungeons.FindText(name) ?? GetText(name)
        };

        private static string GetText(string name)
        {
            switch (name)
            {
                case Monarch: return "At the beginning of your end step, draw a card.\nWhenever a creature deals combat damage to you, its controller becomes the monarch.";
                case Initiative: return "Whenever one or more creatures a player controls deal combat damage to you, that player takes the initiative.\nWhenever you take the initiative and at the beginning of your upkeep, venture into Undercity.";
                case Ring: return "Your Ring-bearer is legendary and can't be blocked by creatures with greater power.\n" +
                    "Tempted twice: Whenever your Ring-bearer attacks, draw a card, then discard a card.\n" +
                    "Three times: Whenever your Ring-bearer becomes blocked by a creature, that creature's controller sacrifices it at end of combat.\n" +
                    "Four times: Whenever your Ring-bearer deals combat damage to a player, each opponent loses 3 life.";
                case Radiation: return "At the beginning of your precombat main phase, if you have any rad counters, mill that many cards. For each nonland card milled this way, you lose 1 life and a rad counter.";
                case Speed: return "Whenever one or more opponents lose life during your turn, if your speed is less than 4, increase your speed by 1. This ability triggers only once each turn.";
                default: return "";
            }
        }

        /// <summary>"Your Ring-bearer".</summary>
        public static readonly CardFilter RingBearer = new CardFilter("your Ring-bearer") { Side = Side.You, Where = (card, c) => c.Controller.RingBearer == card };

        public static CardBehavior CreateBehavior(string name)
        {
            if (Dungeons.FindBehavior(name) is CardBehavior dungeon) return dungeon;
            var behavior = new CardBehavior();
            void Add(string text, TriggerCondition when, Effect effect, Condition condition = null, bool isOnce = false) =>
                behavior.Triggers.Add(new TriggeredAbility(text, when, new Mode(text, effect)) { Condition = condition, IsOncePerTurn = isOnce });
            switch (name)
            {
                case Monarch:
                    Add("The monarch draws a card.", new TriggerCondition(TriggerType.EndStep) { Player = Side.You }, new DrawCards(PlayerSet.You, 1));
                    Add("The creature's controller becomes the monarch.", new TriggerCondition(TriggerType.DealsCombatDamage, TriggerSubject.Matching, new CardFilter("creature", "Creature"))
                    {
                        OnlyToPlayers = true, Player = Side.You
                    }, new Act(c => c.Game.BecomeMonarch(c.Remember(c.Trigger.Card).ControllerId)));
                    break;

                case Initiative:
                    foreach (var type in new[] { TriggerType.TakesInitiative, TriggerType.BeginningOfUpkeep }) Add("Venture into Undercity.", new TriggerCondition(type) { Player = Side.You }, new Venture(PlayerSet.You) { IsUndercity = true });
                    Add("The creatures' controller takes the initiative.", new TriggerCondition(TriggerType.DealsCombatDamage, TriggerSubject.Matching, new CardFilter("creature", "Creature"))
                    {
                        OnlyToPlayers = true, Player = Side.You, IsOncePerMoment = true
                    }, new Act(c => c.Game.TakeInitiative(c.Remember(c.Trigger.Card).ControllerId)));
                    break;

                case Speed:
                    Add("Increase your speed by 1.", new TriggerCondition(TriggerType.LoseLife) { Player = Side.Opponent }, new Act(c => c.Game.IncreaseSpeed(c.ControllerId)),
                        new Condition("it is your turn and your speed is less than 4", c => c.State.ActivePlayerId == c.ControllerId && c.Controller.Speed < MaximumSpeed), isOnce: true);
                    break;

                case Radiation:
                    Add("Mill a card for each rad counter. For each nonland card milled this way, lose 1 life and a rad counter.", new TriggerCondition(TriggerType.PrecombatMain) { Player = Side.You }, new Act(c =>
                    {
                        var cards = c.Controller.Library.Take(c.Game.FindMillCount(c.ControllerId, c.Controller.GetCounters(CounterType.Rad))).ToList();
                        var nonlands = cards.Count(o => !o.Face.IsLand);
                        c.Game.Mill(cards.Select(o => o.InstanceId).ToList());
                        if (nonlands == 0) return;
                        c.Game.ChangeLife(c.ControllerId, c.State.FindRules(RuleType.RadiationGivesLife, c.Controller).Any() ? nonlands : -nonlands);
                        c.Game.LoseRadCounters(c.ControllerId, nonlands);
                    }), new Condition("you have any rad counters", c => c.Controller.GetCounters(CounterType.Rad) > 0));
                    break;

                case Ring:
                    Condition Tempted(int times) => new Condition($"the Ring has tempted you {times} times", c => c.Source.ClassLevel >= times);
                    behavior.Statics.Add(new StaticAbility("Your Ring-bearer is legendary.")
                    {
                        AppliesTo = TriggerSubject.Matching, Cards = RingBearer, Change = new Modification { AddTypes = new[] { "Legendary" }, Keywords = new[] { Keyword.Skulk } }
                    });
                    Add("Draw a card, then discard a card.", new TriggerCondition(TriggerType.Attacks, TriggerSubject.Matching, RingBearer),
                        new Sequence(new DrawCards(PlayerSet.You, 1), new DiscardCards(PlayerSet.You, 1)), Tempted(2));
                    Add("Whoever controls the blocking creatures sacrifices them at end of combat.", new TriggerCondition(TriggerType.BecomesBlocked, TriggerSubject.Matching, RingBearer),
                        new Sequence(new Act(c =>
                        {
                            c.Selected.Clear();
                            c.Selected.AddRange(c.State.Combat?.Attackers.Where(a => a.CardId == c.Trigger.Card.InstanceId).SelectMany(a => a.BlockerIds) ?? new int[0]);
                        }), new SetUpTrigger("Their controllers sacrifice the creatures that blocked your Ring-bearer.", new TriggerCondition(TriggerType.EndOfCombat),
                            new Act(c => c.Game.Sacrifice(CardSet.Selected.Find(c).Where(b => b.Zone == ZoneType.Battlefield).Select(b => b.InstanceId).ToList())))), Tempted(3));
                    Add("Each opponent loses 3 life.", new TriggerCondition(TriggerType.DealsCombatDamage, TriggerSubject.Matching, RingBearer) { OnlyToPlayers = true },
                        new LoseLife(PlayerSet.Opponents, 3), Tempted(4));
                    break;
            }
            return behavior;
        }
    }
}

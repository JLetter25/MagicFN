using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// A game with all-Forest decks that is ready to play: player 0 goes first and everyone has kept. Positions
    /// are set up directly, and everything after that goes through SubmitAction.
    /// </summary>
    public sealed class TestGame
    {
        public static CardDefinition Forest => MockDecks.BasicLand('G');
        public static CardDefinition Bear => MockDecks.Creature("Bear", "{1}{G}", "Bear", 2, 2);

        public TestGame(int players = 4, IEffectResolver effects = null, int librarySize = 60, GameOptions options = null)
            : this(Enumerable.Range(0, players).Select(_ => Enumerable.Repeat(Forest, librarySize)), effects, options)
        {
        }

        /// <summary>A game with these libraries. All players keep their first hand.</summary>
        public TestGame(IEnumerable<IEnumerable<CardDefinition>> libraries, IEffectResolver effects = null, GameOptions options = null)
        {
            var seats = libraries.Select((cards, i) => new PlayerSeat("P" + i, new CardDefinition[0], cards)).ToList();
            options ??= new GameOptions { AutoAssignDamage = true };
            options.StartingPlayerId = 0;
            options.HoldsMoves |= System.Environment.GetEnvironmentVariable("HOLD") == "1";
            Engine = new GameEngine(1, seats, options, effects);
            Engine.EventRaised += Events.Add;
            Engine.EventRaised += CheckWords;
            Engine.Start();
            while (State.PendingChoice?.Type == ChoiceType.Mulligan) Choose(0);
        }

        /// <summary>
        /// What players must never read: "~", which the reader of card texts writes for the card itself, other signs for the program, the number that
        /// stands for "any number", and texts that were put together wrongly, such as "a artifact" and "how many? (0 so far)?".
        /// </summary>
        private static readonly Regex Unreadable = new Regex(@"~|<controller>|up to \d{9}|\?[^?]*so far\)\?|\bis yourself\b|\b[Aa] (?:artifact|enchantment|instant|opponent|untapped|attacking|other|Aura|Elf|Island|Equipment)\b|\b[Aa]n other\b");

        private static void CheckWords(GameEvent e)
        {
            Check(e.Text ?? "");
            if (!(e is ChoiceRequested asked)) return;
            Check(asked.Choice.Prompt);
            foreach (var option in asked.Choice.Options) Check(option.Label);

            static void Check(string words) => Assert.That(Unreadable.IsMatch(words), Is.False, words);
        }

        public GameEngine Engine { get; }
        public GameState State => Engine.State;
        public List<GameEvent> Events { get; } = new List<GameEvent>();

        public PlayerState Player(int id) => State.GetPlayer(id);

        /// <summary>Adds a card. Permanents are ready to attack.</summary>
        public CardInstance Put(int player, CardDefinition card, ZoneType zone = ZoneType.Battlefield, bool isCommander = false)
        {
            var instance = Engine.CreateCard(player, card, zone, isCommander);
            instance.SummoningSickness = false;
            return instance;
        }

        public CardInstance PutOnTop(int player, CardDefinition card)
        {
            var instance = Put(player, card, ZoneType.Exile);
            Engine.MoveCard(instance, ZoneType.Library);
            return instance;
        }

        /// <summary>The creatures and other permanents of a player with this name.</summary>
        public List<CardInstance> Named(int player, string name) => Player(player).Battlefield.Where(c => c.Name == name).ToList();

        public void GiveMana(int player, string mana)
        {
            foreach (var symbol in mana) Player(player).ManaPool.Add((ManaType)"WUBRGC".IndexOf(symbol));
        }

        public void Submit(GameAction action)
        {
            var result = Engine.SubmitAction(action);
            Assert.That(result.Error, Is.Null, action.GetType().Name);
            while (!AsksForCalls && State.PendingChoice?.Type == ChoiceType.CoinCall) Choose(0);
        }

        /// <summary>Most tests do not care what is called. Heads is called for them, unless this is on.</summary>
        public bool AsksForCalls { get; set; }

        public void AssertRejected(GameAction action, string reason)
        {
            var result = Engine.SubmitAction(action);
            Assert.That(result.IsAccepted, Is.False, action.GetType().Name + " should have been refused.");
            Assert.That(result.Error, Does.Contain(reason));
        }

        public void Choose(int option) => Submit(new ResolveChoice(State.DecisionPlayerId, State.PendingChoice.Id, option));

        /// <summary>Answers a question with the first option that contains a text.</summary>
        public void Choose(ChoiceType type, string option, int? player = null)
        {
            Assert.That(State.PendingChoice, Is.Not.Null, $"Nobody is asked about \"{option}\".");
            Assert.That(State.PendingChoice.Type, Is.EqualTo(type), State.PendingChoice.Prompt);
            if (player != null) Assert.That(State.PendingChoice.PlayerId, Is.EqualTo(player), "The wrong player is asked.");
            var labels = Options;
            var index = labels.FindIndex(l => l.Contains(option));
            Assert.That(index, Is.Not.Negative, $"\"{option}\" is not among: {string.Join(" | ", labels)}");
            Choose(index);
        }

        /// <summary>Answers one question after the other, each with the first option that contains the text.</summary>
        public void Say(params string[] answers)
        {
            foreach (var answer in answers)
            {
                Assert.That(State.PendingChoice, Is.Not.Null, $"Nobody is asked about \"{answer}\".");
                Choose(State.PendingChoice.Type, answer);
            }
        }

        /// <summary>Lets everything resolve and answers the questions that come up on the way.</summary>
        public void ResolveStack(params string[] answers)
        {
            ResolveStack();
            foreach (var answer in answers)
            {
                Say(answer);
                ResolveStack();
            }
        }

        /// <summary>Activates an ability by a part of its text.</summary>
        public void Use(int player, CardInstance card, string text, params GameTarget[] targets)
        {
            var abilities = card.Effective.Activated.ToList();
            var index = abilities.FindIndex(a => a.Text.Contains(text));
            Assert.That(index, Is.Not.Negative, $"\"{text}\" is not among: {string.Join(" | ", abilities.Select(a => a.Text))}");
            Submit(new ActivateAbility(player, card.InstanceId, index, targets));
        }

        /// <summary>The answers to the open question.</summary>
        public List<string> Options => State.PendingChoice.Options.Select(o => o.Label).ToList();

        /// <summary>Goes to the first main phase of a player.</summary>
        public TestGame Main(int player = 0)
        {
            AdvanceTo(TurnStep.PrecombatMain, player);
            return this;
        }

        /// <summary>Puts a card into a hand and casts it with exactly this mana. It is on the stack afterwards.</summary>
        public CardInstance Cast(int player, CardDefinition card, string mana, params GameTarget[] targets)
        {
            var instance = Put(player, card, ZoneType.Hand);
            GiveMana(player, mana);
            Submit(new CastSpell(player, instance.InstanceId, targets: targets));
            return instance;
        }

        /// <summary>Like Cast, and then everyone passes so that it resolves.</summary>
        public CardInstance Resolve(int player, CardDefinition card, string mana, params GameTarget[] targets)
        {
            var instance = Cast(player, card, mana, targets);
            PassAround();
            return instance;
        }

        /// <summary>Lets the stack resolve until it is empty or somebody has to decide something.</summary>
        public void ResolveStack()
        {
            while (State.Stack.Count > 0 && State.Decision == DecisionType.Priority) Pass();
        }

        /// <summary>Attacks and blocks, and stops when the attacker's controller has priority after blocks.</summary>
        public void Fight(CardInstance attacker, GameTarget target, params CardInstance[] blockers)
        {
            Attack((attacker, target));
            ResolveStack();
            if (State.Step == TurnStep.DeclareAttackers) PassAround();
            if (blockers.Length > 0 || State.Decision == DecisionType.DeclareBlockers)
            {
                Submit(new DeclareBlockers(State.DecisionPlayerId, blockers.Select(b => new BlockDeclaration(b.InstanceId, attacker.InstanceId)).ToArray()));
            }
        }

        public void Pass()
        {
            Assert.That(State.Decision, Is.EqualTo(DecisionType.Priority), State.PendingChoice?.Prompt);
            Submit(new PassPriority(State.DecisionPlayerId));
        }

        /// <summary>The game notices what the test itself has changed: state-based actions and triggered abilities. Nobody passes for that.</summary>
        public void Notice()
        {
            if (State.Decision == DecisionType.Priority) Engine.Run(() => State.Decision = DecisionType.None);
        }

        /// <summary>Turns the generator on until the next dice will show these numbers.</summary>
        public void LoadDice(int sides, params int[] wanted)
        {
            var field = typeof(DeterministicRandom).GetField("_state", BindingFlags.NonPublic | BindingFlags.Instance);
            for (var i = 0; i < 200000; i++)
            {
                var before = field.GetValue(State.Random);
                if (!wanted.All(n => State.Random.Next(sides) + 1 == n)) continue;
                field.SetValue(State.Random, before);
                return;
            }
            Assert.Fail("These numbers never came.");
        }

        /// <summary>Everyone passes once: the top of the stack resolves, or the step ends.</summary>
        public void PassAround()
        {
            var round = State.LivingPlayers.Count();
            for (var i = 0; i < round; i++) Pass();
        }

        /// <summary>
        /// Passes until the given step begins, without attacks or blocks on the way. If it is that step already,
        /// this goes on to the next time.
        /// </summary>
        public void AdvanceTo(TurnStep step, int? activePlayer = null)
        {
            var start = (State.TurnNumber, State.Step);
            for (var i = 0; i < 2000; i++)
            {
                if (State.Step == step && (activePlayer == null || State.ActivePlayerId == activePlayer) && (State.TurnNumber, State.Step) != start) return;
                switch (State.Decision)
                {
                    case DecisionType.Priority: Pass(); break;
                    case DecisionType.DeclareAttackers: Submit(new DeclareAttackers(State.DecisionPlayerId)); break;
                    case DecisionType.DeclareBlockers: Submit(new DeclareBlockers(State.DecisionPlayerId)); break;
                    case DecisionType.Choice: Choose(0); break;
                    default: Assert.Fail("The game stopped before reaching " + step); break;
                }
            }
            Assert.Fail("Never reached " + step);
        }

        /// <summary>Goes to the attack declaration of the active player and attacks.</summary>
        public void Attack(params (CardInstance Attacker, GameTarget Target)[] attacks)
        {
            if (State.Decision != DecisionType.DeclareAttackers) AdvanceTo(TurnStep.DeclareAttackers);
            Submit(new DeclareAttackers(State.ActivePlayerId,
                attacks.Select(a => new AttackDeclaration(a.Attacker.InstanceId, a.Target)).ToArray()));
        }

        public static GameTarget On(CardInstance card) => GameTarget.Card(card.InstanceId);

        public T LastEvent<T>() where T : GameEvent => Events.OfType<T>().Last();
        public int CountActions<T>(int player) where T : GameAction => LegalActionGenerator.GetLegalActions(State, player).OfType<T>().Count();
    }
}

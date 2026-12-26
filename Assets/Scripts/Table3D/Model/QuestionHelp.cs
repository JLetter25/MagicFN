using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>Says why a question comes up and what the answers lead to, and what somebody else is deciding.</summary>
    internal static class QuestionHelp
    {
        /// <summary>The most letters of a text from a card. Votes and lists of options are long, and their end matters as well.</summary>
        private const int MostText = 600;

        /// <summary>For the player who has to answer. Empty when the question says it all.</summary>
        public static string Explain(GameState state)
        {
            var choice = state.PendingChoice;
            var lines = new List<string>();
            var cause = FindCause(state, choice);
            if (cause != null) lines.Add($"The card says: \"{Wording.Shorten(cause, MostText)}\"");
            var meaning = ExplainType(state, choice);
            if (meaning != null) lines.Add(meaning);
            else if (choice.Prompt.IndexOf("search your library", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                lines.Add("You look through your library for such a card, and it is shuffled afterwards. You never have to find one.");
            }
            // Words such as "surveil" are explained where they are asked about, but not those in the name of the card.
            else
            {
                var name = FindAsking(state, choice)?.Name;
                var prompt = name != null && choice.Prompt.StartsWith(name, StringComparison.Ordinal) ? choice.Prompt.Substring(name.Length) : choice.Prompt;
                lines.AddRange(WordHelp.ExplainWords(prompt + " " + cause, 2));
            }
            if (FindOtherSide(state, choice) is string side) lines.Add($"The other side is {side}");
            return string.Join(" ", lines);
        }

        /// <summary>For "Transform Dowsing Dagger?": what it becomes, because only the side that is up now can be seen on the table.</summary>
        private static string FindOtherSide(GameState state, PendingChoice choice)
        {
            if (!((choice.CardId ?? FindAsking(state, choice)?.SourceCardId) is int id) || !state.TryGetCard(id, out var card) || !card.IsKnownTo(choice.PlayerId)) return null;
            return choice.Prompt.IndexOf("ransform " + card.Name, StringComparison.Ordinal) < 0 ? null : ActionFacts.DescribeOtherSide(card);
        }

        /// <summary>The ability that asks, in its own words, or null when the question has them already.</summary>
        private static string FindCause(GameState state, PendingChoice choice)
        {
            var top = FindAsking(state, choice);
            if (top == null) return null;
            var text = top.Kind == StackItemKind.Ability ? top.Describe() : top.DescribeModes();
            if (text.StartsWith(top.Name + ": ", StringComparison.Ordinal)) text = text.Substring(top.Name.Length + 2);
            return text.Length == 0 || choice.Prompt.Contains(text) ? null : text;
        }

        /// <summary>What is happening right now, if that is what asks. What is still being cast is not on the stack yet.</summary>
        private static StackItem FindAsking(GameState state, PendingChoice choice)
        {
            var top = IsAnnouncement(choice) || IsFromTheRules(choice.Type) ? null : state.Stack.LastOrDefault();
            return top != null && (choice.CardId == top.SourceCardId || choice.Prompt.StartsWith(top.Name, StringComparison.Ordinal)) ? top : null;
        }

        /// <summary>For questions that come up while a spell or ability is announced, and not while it happens.</summary>
        private static bool IsAnnouncement(PendingChoice choice) =>
            choice.Type == ChoiceType.Target || choice.Type == ChoiceType.CastingOption || choice.Type == ChoiceType.PhyrexianPayment || choice.Type == ChoiceType.TriggerOrder ||
            choice.Type == ChoiceType.Division || choice.Type == ChoiceType.Assistant || choice.Type == ChoiceType.Assistance || IsMakingMana(choice);

        /// <summary>True while a player makes the mana for something that they can still take back: a spell, an ability, or attacks and blocks that cost something.</summary>
        private static bool IsMakingMana(PendingChoice choice) => choice.Type == ChoiceType.Payment && choice.Options.Any(o => o.IsCancel);

        /// <summary>These questions come from the rules of the game and not from a card.</summary>
        private static bool IsFromTheRules(ChoiceType type) => type == ChoiceType.Mulligan || type == ChoiceType.PutCardOnBottom || type == ChoiceType.DiscardToHandSize || type == ChoiceType.Sector ||
            type == ChoiceType.LegendRule || type == ChoiceType.CommanderReturn || type == ChoiceType.CommanderRedirect || type == ChoiceType.LibraryInstead || type == ChoiceType.Miracle ||
            type == ChoiceType.CombatDamage || type == ChoiceType.InsteadOfGraveyard || type == ChoiceType.InsteadOfDestruction || type == ChoiceType.InsteadOfDamage || type == ChoiceType.ShieldedDamage || type == ChoiceType.Band;

        private static string ExplainType(GameState state, PendingChoice choice)
        {
            var canCancel = choice.Options.Any(o => o.IsCancel);
            switch (choice.Type)
            {
                case ChoiceType.Mulligan:
                    return choice.Options.Count == 1 ? "You cannot draw another hand."
                        : "Keep means that you start with these cards. Mulligan means that you shuffle them into your library and draw seven new ones.";
                case ChoiceType.PutCardOnBottom: return "That is the price of your mulligans. You will not draw these cards for a long time, so choose what you need least.";
                case ChoiceType.DiscardToHandSize: return "Your turn ends with more cards in your hand than you may keep. What you discard goes to your graveyard.";
                case ChoiceType.LegendRule: return "Of legendary permanents with the same name you may only have one. The others go to your graveyard.";
                case ChoiceType.Sector: return "Space Beleren divides the battlefield into three sectors, and what it does counts for one of them. A creature keeps its sector.";
                case ChoiceType.CommanderReturn: return "From the command zone you can cast it again, for {2} more each time. Elsewhere it stays until a card brings it back.";
                case ChoiceType.CommanderRedirect: return "From the command zone you can cast it again, for {2} more each time.";
                case ChoiceType.LibraryInstead: return "On top of the library it is the next card that you draw, instead of a new one. The last one that you choose is the first to be drawn.";
                case ChoiceType.InsteadOfGraveyard: return "Several effects say where it goes instead of a graveyard, and only one of them can happen. Whoever controls the card chooses, or its owner.";
                case ChoiceType.InsteadOfDestruction: return "Several things can save it. Only the one that you choose is used up, and the others can still save it later.";
                case ChoiceType.InsteadOfDamage:
                    return (choice.Options.All(o => o.CardId != null) ? "Click the card that it goes to. " : "") +
                           "Several effects change this damage. Whoever would be dealt it chooses their order, and what comes first can make a difference.";
                case ChoiceType.ShieldedDamage: return "The effect counts only for a certain amount of damage, and several sources deal more than that at the same time.";
                case ChoiceType.DamageSource: return "Only damage from the card that you choose is changed. It is not a target, so hexproof does not matter.";
                case ChoiceType.Miracle: return "This only works for the first card that you draw in a turn, and only right now. The others see the card if you reveal it.";
                case ChoiceType.TriggerOrder: return "It hardly ever matters. Press Any Order to leave it to the game.";
                case ChoiceType.PhyrexianPayment: return "Each of these symbols costs one mana or 2 life.";
                case ChoiceType.Target:
                    return (IsAboutPiles(state, choice) ? "Click one of the cards." : "Click a glowing card or player.") + (canCancel ? " Nothing is paid before that, so you can still take it back." : "");
                case ChoiceType.Division: return "Every target gets at least 1. The last one gets what is left.";
                case ChoiceType.CombatDamage: return "The last one gets what is left. Damage only goes on to a player or planeswalker if every blocker gets enough to die. Cancel shows the usual divisions again.";
                case ChoiceType.CardOrder:
                    return choice.Prompt.Contains("graveyard") ? "Usually this does not matter, but one of the cards that you know of looks at how others lie in a graveyard."
                        : choice.Prompt.Contains("bottom") ? "You draw these only after all the others in your library, the highest one first." : "The card on top is the next one to be drawn.";
                case ChoiceType.X when choice.Prompt.EndsWith("hoose X.", StringComparison.Ordinal): return "A higher X costs more and does more.";
                case ChoiceType.Band:
                    return "Creatures with banding can attack together with others, but with only one that has no banding. Whoever blocks one of them blocks all of them, and you divide the damage of the blockers.";
                case ChoiceType.CoinCall: return "If the coin comes up as you say, you win the flip. Both are equally likely.";
                case ChoiceType.Assistant: return "The spell has assist: one other player may pay for some of it, but not for its colored mana. They choose how much. Nothing is paid before that.";
                case ChoiceType.Assistance: return "The spell has assist, so you may pay for some of it. The game taps your lands for that. You do not have to help.";
                case ChoiceType.Payment when canCancel && choice.Options.Count == 1: return "The mana that you have made stays until this step is over. You can still use it for something else.";
                case ChoiceType.Payment when canCancel:
                    return "The price stays as it is now, whatever you give up for it. Choose what to make mana with. When you pay, the game taps your lands for the rest. " +
                           "Cancel takes it back, but not what you have given up.";
                case ChoiceType.Payment when choice.Options.Count > 2: return "If you pay, the game taps your lands for it. You can also make mana for it yourself first.";
                default: return null;
            }
        }

        /// <summary>Cards in a graveyard or in exile are shown as pictures, so nothing glows on the table.</summary>
        private static bool IsAboutPiles(GameState state, PendingChoice choice) =>
            choice.Options.Any(o => o.Target.CardId is int id && state.TryGetCard(id, out var card) && (card.Zone == ZoneType.Graveyard || card.Zone == ZoneType.Exile));

        /// <summary>
        /// What another player has to decide, such as "chooses what to block with". It must not say more than everybody at the
        /// table may know, so the question itself is never told: it may name a card from a library.
        /// </summary>
        public static string DescribeDecision(GameState state, int viewerId)
        {
            switch (state.Decision)
            {
                case DecisionType.DeclareAttackers: return "chooses whom to attack";
                case DecisionType.DeclareBlockers: return "chooses what to block with";
                case DecisionType.AssignDamage: return $"divides the damage of {state.GetCard(state.AssigningCardId.Value).Name}";
                case DecisionType.Choice: return DescribeChoice(state, state.PendingChoice);
            }
            if (state.Stack.Count > 0)
            {
                var top = state.Stack.Last();
                return top.ControllerId == state.DecisionPlayerId ? $"may add something before {top.Name} happens" : $"may respond to {(top.ControllerId == viewerId ? "your " : "")}{top.Name}";
            }
            if (state.ActivePlayerId != state.DecisionPlayerId) return "may do something first";
            switch (state.Step)
            {
                case TurnStep.PrecombatMain: return "chooses what to play";
                case TurnStep.PostcombatMain: return "chooses what to play after combat";
                case TurnStep.DeclareBlockers: return "may do something before the damage";
                default: return "may do something first";
            }
        }

        private static string DescribeChoice(GameState state, PendingChoice choice)
        {
            var card = FindOpenCard(state, choice);
            var about = card == null ? "" : $" for {card}";
            switch (choice.Type)
            {
                case ChoiceType.Mulligan: return "looks at an opening hand";
                case ChoiceType.PutCardOnBottom: return "puts cards on the bottom of the library after a mulligan";
                case ChoiceType.DiscardToHandSize: return "discards down to the hand size";
                case ChoiceType.LegendRule: return "chooses which legendary permanent to keep";
                case ChoiceType.Sector: return $"chooses a sector{about}";
                case ChoiceType.CommanderReturn:
                case ChoiceType.CommanderRedirect: return "decides whether the commander goes to the command zone";
                case ChoiceType.LibraryInstead: return "decides whether a permanent goes back to a library instead of the graveyard";
                case ChoiceType.InsteadOfGraveyard: return "decides where a card goes instead of a graveyard";
                case ChoiceType.InsteadOfDestruction: return "decides what saves a permanent from being destroyed";
                case ChoiceType.InsteadOfDamage: return "decides what happens to damage before it is dealt";
                case ChoiceType.ShieldedDamage: return "decides which damage is prevented or goes elsewhere";
                case ChoiceType.DamageSource: return $"chooses a source of damage{about}";
                case ChoiceType.CastingOption: return $"chooses how to cast {card ?? "a spell"}";
                case ChoiceType.Target: return $"chooses a target{about}";
                case ChoiceType.Mode: return $"chooses one of the options{about}";
                case ChoiceType.Miracle: return "looks at a card that was just drawn";
                case ChoiceType.Division: return "divides something among several targets";
                case ChoiceType.CombatDamage: return $"divides the damage of {card ?? "a creature"}";
                case ChoiceType.X: return $"chooses a number{about}";
                case ChoiceType.Payment when IsMakingMana(choice): return "makes mana to pay for something";
                case ChoiceType.PhyrexianPayment:
                case ChoiceType.Payment: return $"decides whether to pay{about}";
                case ChoiceType.CoinCall: return $"calls heads or tails{about}";
                case ChoiceType.Color: return $"chooses a color{about}";
                case ChoiceType.CreatureType: return $"chooses a type{about}";
                case ChoiceType.CardName: return $"names a card{about}";
                case ChoiceType.TriggerOrder: return "puts triggered abilities in order";
                case ChoiceType.CardOrder: return $"puts cards in order{about}";
                case ChoiceType.Player: return $"chooses a player{about}";
                case ChoiceType.Band: return "chooses who attacks in a band";
                case ChoiceType.Assistant: return "chooses whom to ask for help with a spell";
                case ChoiceType.Assistance: return "decides whether to help pay for a spell";
                case ChoiceType.Card: return $"chooses a card{about}";
                default: return $"makes a choice{about}";
            }
        }

        /// <summary>The name of the card that asks, if everybody can see it.</summary>
        private static string FindOpenCard(GameState state, PendingChoice choice)
        {
            var asking = FindAsking(state, choice);
            if (asking != null) return asking.Name;
            if (!(choice.CardId is int id) || !state.TryGetCard(id, out var card) || card.IsHidden || card.IsFaceDown) return null;
            return card.Zone == ZoneType.Hand || card.Zone == ZoneType.Library ? null : card.Name;
        }
    }
}

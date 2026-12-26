using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Opening hands, the order of steps, and what happens on its own at the start of each step.
    public sealed partial class GameEngine
    {
        // ---------------------------------------------------------------- Opening hands

        /// <summary>"If this card is in your opening hand, you may begin the game with it on the battlefield."</summary>
        private IEnumerable<ChoiceRequest> BeginInPlay(IReadOnlyList<PlayerState> order)
        {
            foreach (var player in order)
            {
                foreach (var card in player.Hand.Where(c => c.Face.Behavior.OpeningReveal != null).ToList())
                {
                    var show = ChoiceRequest.YesOrNo(player.PlayerId, $"Reveal {card.Name} from your opening hand?", card.InstanceId, "Reveal it", "No");
                    yield return show;
                    if (!show.IsYes) continue;
                    WriteLog($"{player.Name} reveals {card.Name} from their opening hand.");
                    var item = new StackItem(State.NextId++, StackItemKind.Ability, player.PlayerId, card) { SourceSnapshot = new CardSnapshot(card) };
                    foreach (var request in card.Face.Behavior.OpeningReveal.Run(new EffectContext(this, item, Array.Empty<GameTarget>()))) yield return request;
                }
                foreach (var card in player.Hand.Where(c => c.Face.Behavior.MayBeginInPlay && (c.Face.Behavior.BeginsLaterWith == null || player.PlayerId != State.StartingPlayerId)).ToList())
                {
                    // It may have been exiled for another one.
                    if (card.Zone != ZoneType.Hand) continue;
                    var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"Begin the game with {card.Name} on the battlefield?", card.InstanceId, "Yes", "Keep it in hand");
                    yield return ask;
                    if (!ask.IsYes) continue;
                    foreach (var request in EnterBattlefield(card, player.PlayerId, false, 0, text: $"{player.Name} begins the game with {card.Name} on the battlefield.")) yield return request;
                    if (!(card.Face.Behavior.BeginsLaterWith is string counter)) continue;
                    ChangeCounters(card, counter, 1, player.PlayerId);
                    if (player.Hand.Count == 0) continue;
                    var given = ChoiceRequest.ForCards(player.PlayerId, $"{card.Name}: exile a card from your hand.", player.Hand, "Exile {0}");
                    yield return given;
                    MoveCard(State.GetCard(given.CardId.Value), ZoneType.Exile, text: $"{player.Name} exiles {State.GetCard(given.CardId.Value).Name} from their hand.");
                }
            }
        }

        /// <summary>
        /// Players decide in turn order, then everyone who mulligans draws a new hand, and so on until all have
        /// kept. A kept hand gives up one card per mulligan that was not free (the London mulligan).
        /// </summary>
        private void AdvanceSetup()
        {
            var order = State.TurnOrderFrom(State.StartingPlayerId).ToList();

            var owing = order.FirstOrDefault(p => p.CardsToPutOnBottom > 0);
            if (owing != null)
            {
                Ask(ChoiceType.PutCardOnBottom, owing, $"Choose a card for the bottom of your library ({owing.CardsToPutOnBottom} to go).",
                    owing.Hand.Select(c => new ChoiceOption($"Put {c.Name} on the bottom", c.InstanceId)));
                return;
            }

            if (State.Rules.Mulligans == MulliganRule.None) foreach (var player in order) player.HasKeptHand = true;
            var undecided = order.FirstOrDefault(p => !p.HasKeptHand && !p.HasDecidedMulligan);
            if (undecided != null)
            {
                var options = new List<ChoiceOption> { new ChoiceOption("Keep this hand") };
                if (CountCardsOwed(undecided.MulligansTaken + 1) <= OpeningHandSize) options.Add(new ChoiceOption("Mulligan"));
                var owed = CountCardsOwed(undecided.MulligansTaken);
                Ask(ChoiceType.Mulligan, undecided, "Keep your opening hand?" +
                    (owed == 0 ? "" : $" Keeping puts {Wording.Count(owed, "card")} on the bottom."), options);
                return;
            }

            var mulliganing = order.Where(p => !p.HasKeptHand).ToList();
            if (mulliganing.Count == 0)
            {
                if (!State.HasOfferedOpeningCards)
                {
                    State.HasOfferedOpeningCards = true;
                    StartProcess(order[0], BeginInPlay(order));
                    return;
                }
                if (State.KeptByRestart is (int PlayerId, IReadOnlyList<int> CardIds) kept)
                {
                    State.KeptByRestart = null;
                    StartProcess(State.GetPlayer(kept.PlayerId), ReturnKeptCards(kept.PlayerId, kept.CardIds));
                    return;
                }
                BeginTurn(order[0]);
                return;
            }
            foreach (var player in mulliganing)
            {
                player.HasDecidedMulligan = false;
                foreach (var card in player.Hand.ToList()) MoveCard(card, ZoneType.Library);
                State.Random.Shuffle(player.MutableZone(ZoneType.Library));
                DrawCards(player, OpeningHandSize);
            }
        }

        private int CountCardsOwed(int mulligans)
        {
            switch (State.Rules.Mulligans)
            {
                case MulliganRule.AllAreFree: return 0;
                case MulliganRule.FirstIsFree: return Math.Max(0, mulligans - 1);
                default: return Math.Max(0, mulligans - (State.Players.Count > 2 ? 1 : 0));
            }
        }

        // ---------------------------------------------------------------- Turn structure

        /// <param name="player">Whose turn it is.</param>
        /// <param name="extraTurn">Null for a normal turn.</param>
        private void BeginTurn(PlayerState player, ExtraTurn extraTurn = null)
        {
            _guard.Reset(nameof(GameLimits.TriggersPerTurn));
            var before = State.ActivePlayerId;
            State.TurnNumber++;
            player.TurnsTaken++;
            player.AttackedInLastTurn.Clear();
            State.ActivePlayerId = player.PlayerId;
            foreach (var other in State.Players) other.TurnControls.RemoveAll(c => c.IsRunning);
            StartControl(player, isCombat: false);
            State.ThisExtraTurn = extraTurn;
            if (extraTurn == null) State.LastNormalTurnPlayerId = player.PlayerId;
            foreach (var other in State.Players) (other.LandsPlayedThisTurn, other.EnergyLostThisTurn) = (0, 0);
            // Wherever they are: permanents may be phased out, and some abilities work in a graveyard.
            foreach (var card in State.Cards.Concat(State.Emblems)) card.ForgetUses();
            ForgetTurn(before);
            State.LastActivePlayerId = before;
            State.ExtraPhases.Clear();
            State.StepAfterExtraPhases = null;
            (State.MoreUpkeeps, State.MoreEndSteps, State.IsLoneUpkeep) = (0, 0, false);
            EndTemporaryRules((duration, controllerId, _) => duration == Duration.UntilYourNextTurn && controllerId == player.PlayerId);
            State.DelayedTriggers.RemoveAll(d => d.Lasts == Duration.UntilYourNextTurn && (d.ControllerId == player.PlayerId || State.GetPlayer(d.ControllerId).HasLost));
            // What a player has controlled since the turn began can attack, also when there is no untap step (302.6). That goes for what is phased out, too (702.26d).
            foreach (var card in player.Battlefield.Concat(FindPhasedOut().Where(c => c.ControllerId == player.PlayerId)))
            {
                card.IsNewThisTurn = card.SummoningSickness;
                card.SummoningSickness = false;
            }
            extraTurn?.AsItBegins?.Invoke(extraTurn);
            EnterStep(TurnStep.Untap, $"--- Turn {State.TurnNumber}: {player.Name}{(extraTurn != null ? " (extra turn)" : "")} ---");
        }

        /// <summary>From now on somebody else makes the decisions of the player, if an effect has said so. The last one counts (724.1a).</summary>
        private void StartControl(PlayerState player, bool isCombat)
        {
            foreach (var control in player.TurnControls.Where(c => !c.IsRunning && c.IsOnlyForCombat == isCombat))
            {
                control.IsRunning = true;
                if (control.GivesExtraTurn) State.MutableExtraTurns.Add(new ExtraTurn(player.PlayerId));
            }
            if (player.ControlledById is int other) WriteLog($"{State.GetPlayer(other).Name} controls {player.Name} during this {(isCombat ? "combat" : "turn")}.");
        }

        /// <summary>
        /// Extra turns come first, the latest one before the others. After them the normal order goes on where it
        /// was interrupted.
        /// </summary>
        private void BeginNextTurn()
        {
            while (State.MutableExtraTurns.Count > 0)
            {
                var turn = State.MutableExtraTurns[State.MutableExtraTurns.Count - 1];
                State.MutableExtraTurns.RemoveAt(State.MutableExtraTurns.Count - 1);
                var player = State.GetPlayer(turn.PlayerId);
                if (IsTurnSkipped(player, isExtraTurn: true)) continue;
                BeginTurn(player, turn);
                return;
            }
            var next = State.GetPlayer((State.LastNormalTurnPlayerId + 1) % State.Players.Count);
            while (next.HasLost || IsTurnSkipped(next, isExtraTurn: false))
            {
                // Effects that last until this player's next turn, or some point in it, end when that turn would have begun (800.4m).
                if (next.HasLost)
                {
                    EndTemporaryRules((duration, controllerId, _) => controllerId == next.PlayerId && duration != Duration.EndOfTurn && duration != Duration.Permanent);
                    // What phased out under this player's control and belongs to somebody else comes back in the next untap step (702.26n).
                    foreach (var card in FindPhasedOut().Where(c => c.Phased?.UnderPlayerId == next.PlayerId)) card.Phased.UnderPlayerId = null;
                }
                next = State.GetPlayer((next.PlayerId + 1) % State.Players.Count);
            }
            BeginTurn(next);
        }

        /// <summary>A turn that is skipped does not begin at all, so whatever lasts until this player's next turn goes on (614.10).</summary>
        private bool IsTurnSkipped(PlayerState player, bool isExtraTurn)
        {
            var isNever = isExtraTurn && State.FindRules(RuleType.SkipsExtraTurns, player).Any();
            if (!isNever && player.TurnsToSkip == 0) return false;
            if (!isNever) player.TurnsToSkip--;
            WriteLog($"{player.Name} skips a turn.");
            return true;
        }

        private bool IsStepSkipped(TurnStep step)
        {
            var active = State.GetPlayer(State.ActivePlayerId);
            if (active.HasLost) return false;
            // What always skips it goes first, so that "skip your next ..." waits for one that would really happen.
            return (step == TurnStep.Untap && State.ThisExtraTurn?.SkipsUntapStep == true) || State.FindRules(RuleType.SkipsStep, active).Any(r => r.Ability.Rule.Step == step) || active.StepsToSkip.Remove(step);
        }

        private void EnterStep(TurnStep step, string text = null)
        {
            State.Step = step;
            if (State.Phase != TurnPhase.Combat) foreach (var player in State.Players) player.TurnControls.RemoveAll(c => c.IsRunning && c.IsOnlyForCombat);
            if (IsStepSkipped(step))
            {
                WriteLog(text ?? $"[{step}]");
                WriteLog($"{State.GetPlayer(State.ActivePlayerId).Name} skips it.");
                if (step == TurnStep.BeginningOfCombat) State.Step = TurnStep.EndOfCombat;
                AdvanceStep();
                return;
            }
            if (step == TurnStep.BeginningOfCombat)
            {
                State.CombatsThisTurn++;
                State.ChosenAttackers = null;
                State.GetPlayer(State.ActivePlayerId).BeginCombat();
                StartControl(State.GetPlayer(State.ActivePlayerId), isCombat: true);
            }
            if (step == TurnStep.PrecombatMain || step == TurnStep.PostcombatMain) State.MainPhasesThisTurn++;
            if (step == TurnStep.EndStep) EndTemporaryRules((duration, controllerId, _) => duration == Duration.UntilYourNextEndStep && controllerId == State.ActivePlayerId);
            State.HasTakenTurnBasedActions = false;
            State.CleanupNeedsPriority = false;
            State.NextPriorityPlayerId = State.ActivePlayerId;
            ClearPasses();
            State.Touch();
            Raise(new PhaseChanged(State.TurnNumber, State.ActivePlayerId, step), text ?? $"[{step}]");
        }

        /// <summary>As a step ends, what lasts until then is over, and unspent mana is lost, except for what cards let a player keep (500.5).</summary>
        private void EndStep(bool isEndOfTurn, bool isEndOfCombat)
        {
            if (isEndOfCombat) EndTemporaryRules((duration, _, __) => duration == Duration.EndOfCombat);
            foreach (var player in State.Players.Where(p => p.ManaPool.Total > 0))
            {
                var kept = State.FindRules(RuleType.KeepsMana, player).Select(r => r.Ability.Rule).ToList();
                var before = player.ManaPool.Total;
                player.ManaPool.EndStep(isEndOfTurn, isEndOfCombat, type =>
                    kept.Any(k => k.BecomesMana == null && (k.OnlyFor == null || k.OnlyFor == type)) ? type : kept.FirstOrDefault(k => k.BecomesMana != null)?.BecomesMana);
                var lost = before - player.ManaPool.Total;
                // Not more with two of them: both say the same about that mana.
                if (lost > 0 && State.FindRules(RuleType.UnspentManaHurts, player).Any()) ChangeLife(player, -lost);
            }
        }

        private void AdvanceStep()
        {
            EndStep(State.Step == TurnStep.Cleanup, State.Step == TurnStep.EndOfCombat);

            switch (State.Step)
            {
                case TurnStep.DeclareAttackers when State.Combat == null:
                    EnterStep(TurnStep.EndOfCombat); // Without attackers there are no blocks and no damage.
                    break;
                case TurnStep.DeclareBlockers when !NeedsFirstStrikeStep():
                    EnterStep(TurnStep.CombatDamage);
                    break;
                case TurnStep.Upkeep when State.MoreUpkeeps > 0:
                    State.MoreUpkeeps--;
                    EnterStep(TurnStep.Upkeep);
                    break;
                case TurnStep.EndStep when State.MoreEndSteps > 0:
                    State.MoreEndSteps--;
                    EnterStep(TurnStep.EndStep);
                    break;
                case TurnStep.Upkeep when State.IsLoneUpkeep:
                    EnterNextPhase(TurnStep.PrecombatMain);
                    break;
                // The end of an additional beginning phase. The turn does not go back to its first main phase.
                case TurnStep.Draw when State.StepAfterExtraPhases != null:
                    EnterNextPhase(TurnStep.PrecombatMain);
                    break;
                case TurnStep.EndOfCombat:
                    State.Combat = null;
                    EnterNextPhase(TurnStep.PostcombatMain);
                    break;
                case TurnStep.PrecombatMain:
                case TurnStep.PostcombatMain:
                    EnterNextPhase(State.Step + 1);
                    break;
                case TurnStep.Cleanup when State.CleanupNeedsPriority:
                    EnterStep(TurnStep.Cleanup); // Something happened during cleanup, so there is another one.
                    break;
                case TurnStep.Cleanup:
                    BeginNextTurn();
                    break;
                default:
                    EnterStep(State.Step + 1);
                    break;
            }
        }

        /// <summary>Extra phases come before the one that would normally be next, and then the turn goes on there.</summary>
        private void EnterNextPhase(TurnStep normal)
        {
            // Other effects add whole beginning phases, which begin with the untap step.
            State.IsLoneUpkeep = State.ExtraPhases.Count > 0 && State.ExtraPhases[0] == TurnStep.Upkeep;
            if (State.ExtraPhases.Count > 0)
            {
                State.StepAfterExtraPhases = State.StepAfterExtraPhases ?? normal;
                var next = State.ExtraPhases[0];
                State.ExtraPhases.RemoveAt(0);
                EnterStep(next);
                return;
            }
            var step = State.StepAfterExtraPhases ?? normal;
            State.StepAfterExtraPhases = null;
            EnterStep(step);
        }

        /// <summary>
        /// Does what the current step begins with. If that needs a decision, it asks and is called again after
        /// the answer. If the active player has left the game, the turn goes on without them.
        /// </summary>
        private void TakeTurnBasedActions()
        {
            var active = State.GetPlayer(State.ActivePlayerId);
            switch (State.Step)
            {
                case TurnStep.Untap:
                    TakeTurnsPhasing(active);
                    CheckDayAndNight();
                    foreach (var card in active.Battlefield.Where(c => active.StayTapped.Any(fits => fits(c)))) card.SkipsNextUntap = true;
                    active.StayTapped.Clear();
                    var choosable = active.Battlefield.Where(c => c.IsTapped && c.HasKeyword(Keyword.MayStayTapped) && !c.HasKeyword(Keyword.DoesNotUntap) && !c.IsHeldInUntapStep(active.PlayerId)).ToList();
                    var limited = FindUntapLimits(active);
                    choosable.RemoveAll(c => limited.Any(l => l.Cards.Contains(c)));
                    if (choosable.Count > 0 || limited.Count > 0) StartProcess(active, AskWhetherToUntap(active, choosable).Concat(ChooseWhatUntaps(active, limited)));
                    foreach (var card in active.Battlefield.ToList())
                    {
                        if (!card.HasKeyword(Keyword.DoesNotUntap) && !card.IsHeldInUntapStep(active.PlayerId) && !choosable.Contains(card) && !limited.Any(l => l.Cards.Contains(card))) SetTapped(card, false);
                        card.SkipsNextUntap = false;
                    }
                    foreach (var card in State.Battlefield) card.ExertedBy.Remove(active.PlayerId);
                    foreach (var rule in State.FindRules(RuleType.UntapsInOtherTurns).Where(r => r.ControllerId != active.PlayerId))
                    {
                        foreach (var card in State.Battlefield.Where(c => c.IsTapped && rule.Fits(rule.Ability.Rule.Cards, c)).ToList()) SetTapped(card, false);
                    }
                    break;

                case TurnStep.Draw:
                    // Only in a two-player game does the starting player skip the first draw.
                    var isSkipped = State.TurnNumber == 1 && State.Players.Count == 2;
                    if (active.HasLost || isSkipped) break;
                    // "You draw a card during each opponent's draw step" comes after that player's own draw.
                    var drawing = new[] { active }.Concat(State.FindRules(RuleType.DrawsInOtherTurns).Where(r => r.ControllerId != active.PlayerId).Select(r => State.GetPlayer(r.ControllerId))).ToList();
                    if (drawing.Any(p => Draws.CanBeReplaced(State, p)))
                    {
                        StartProcess(active, drawing.SelectMany(p => Draws.Take(State, this, p, 1, Array.Empty<object>())));
                        break;
                    }
                    foreach (var player in drawing) DrawCards(player, 1);
                    break;

                case TurnStep.PrecombatMain:
                    foreach (var saga in active.Battlefield.Where(HasChapters).ToList()) PutCounters(saga, CounterType.Lore, 1, active.PlayerId);
                    break;

                case TurnStep.DeclareAttackers:
                    if (!active.HasLost && LegalActionGenerator.GetPossibleAttacks(State, active.PlayerId).Count > 0)
                    {
                        if (State.ChosenAttackers == null && State.AttacksChosenBy is int general && !State.GetPlayer(general).HasLost)
                        {
                            StartProcess(State.GetPlayer(general), ChooseAttackers(general, active));
                            return;
                        }
                        WaitFor(DecisionType.DeclareAttackers, active);
                        return;
                    }
                    break;

                case TurnStep.DeclareBlockers:
                    var defenders = State.Combat.DefendersToDeclare;
                    while (defenders.Count > 0)
                    {
                        var defender = State.GetPlayer(defenders[0]);
                        if (!defender.HasLost && LegalActionGenerator.GetPossibleBlocks(State, defender.PlayerId).Count > 0)
                        {
                            if ((State.Combat.BlocksChosenBy ?? State.FindWhoChoosesBlocks(defender.PlayerId)) is int chooser && !State.GetPlayer(chooser).HasLost)
                            {
                                StartProcess(State.GetPlayer(chooser), ChooseBlocks(chooser, defender));
                                return;
                            }
                            WaitFor(DecisionType.DeclareBlockers, defender);
                            return;
                        }
                        defenders.RemoveAt(0);
                    }
                    foreach (var attack in State.Combat.Attackers.Where(a => !a.IsBlocked).ToList())
                    {
                        Trigger(new TriggerEvent(TriggerType.IsUnblocked)
                        {
                            Card = State.GetCard(attack.CardId), PlayerId = attack.DefendingPlayerId, DoneTo = attack.Target.PlayerId, IsToPlaneswalker = attack.IsAtPlaneswalker, Moment = State.Combat
                        });
                    }
                    break;

                case TurnStep.FirstStrikeDamage:
                case TurnStep.CombatDamage:
                    if (!AssignCombatDamage()) return;
                    DealCombatDamage();
                    break;

                case TurnStep.Cleanup:
                    if (!active.HasLost && active.Hand.Count > active.HandSizeLimit && !active.HasNoMaximumHandSize)
                    {
                        Ask(ChoiceType.DiscardToHandSize, active,
                            $"Discard down to {active.HandSizeLimit} cards ({active.Hand.Count - active.HandSizeLimit} to go).",
                            active.Hand.Select(c => new ChoiceOption($"Discard {c.Name}", c.InstanceId)));
                        return;
                    }
                    // Phased-out permanents, too (514.2). Only what stays on others does not concern them.
                    foreach (var card in State.Battlefield.Concat(FindPhasedOut()))
                    {
                        if (card.Zone == ZoneType.PhasedOut || !State.FindRules(RuleType.DamageStays).Any(r => r.Fits(r.Ability.Rule.Cards, card))) card.DamageMarked = 0;
                        card.HasDeathtouchDamage = false;
                        card.RegenerationShields = 0;
                        card.IsExiledIfDying = false;
                        card.IsSaddled = false;
                        card.SaddledBy.Clear();
                    }
                    EndTemporaryRules((duration, controllerId, turn) => duration == Duration.EndOfTurn || duration == Duration.EndOfCombat ||
                        (duration == Duration.UntilEndOfYourNextTurn && controllerId == active.PlayerId && turn < State.TurnNumber));
                    foreach (var over in State.Emblems.Where(e => e.IsOnlyThisTurn).ToList()) RemoveCopy(over);
                    foreach (var card in State.Cards) card.EndTextChanges(c => c.Lasts == Duration.EndOfTurn);
                    State.DelayedTriggers.RemoveAll(d => d.Lasts == Duration.EndOfTurn || (d.Lasts == Duration.UntilEndOfYourNextTurn && d.ControllerId == active.PlayerId && d.Turn < State.TurnNumber));
                    break;
            }
            State.HasTakenTurnBasedActions = true;
            if (FindStepTrigger(State.Step) is TriggerType trigger) Trigger(new TriggerEvent(trigger) { PlayerId = State.ActivePlayerId });
            if (State.Step.IsMainPhase()) Trigger(new TriggerEvent(TriggerType.MainPhase) { PlayerId = State.ActivePlayerId });
        }

        private IEnumerable<ChoiceRequest> AskWhetherToUntap(PlayerState player, List<CardInstance> cards)
        {
            foreach (var card in cards)
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"Untap {card.Name}?", card.InstanceId, "Untap it", "Leave it tapped");
                yield return ask;
                if (ask.IsYes) SetTapped(card, false);
            }
        }

        /// <summary>For "players can't untap more than one land": the tapped cards that such a limit is about, when there are too many of them.</summary>
        private List<(ActiveStatic Rule, List<CardInstance> Cards)> FindUntapLimits(PlayerState player) => State.FindRules(RuleType.UntapLimit, player)
            .Select(r => (Rule: r, Cards: player.Battlefield.Where(c => c.IsTapped && !c.HasKeyword(Keyword.DoesNotUntap) && !c.IsHeldInUntapStep(player.PlayerId) && r.Fits(r.Ability.Rule.Cards, c)).ToList()))
            .Where(l => l.Cards.Count > l.Rule.Ability.Rule.Number).ToList();

        private IEnumerable<ChoiceRequest> ChooseWhatUntaps(PlayerState player, List<(ActiveStatic Rule, List<CardInstance> Cards)> limits)
        {
            // A card that two limits are about has to be allowed by both.
            var allowed = limits.SelectMany(l => l.Cards).Distinct().ToList();
            var used = limits.Select(_ => 0).ToList();
            while (true)
            {
                var options = allowed.Where(c => c.IsTapped && Enumerable.Range(0, limits.Count).All(i => !limits[i].Cards.Contains(c) || used[i] < limits[i].Rule.Ability.Rule.Number)).ToList();
                if (options.Count == 0) yield break;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{limits[0].Rule.Source.Name}: choose what untaps.", options, "Untap {0}", "Untap nothing more");
                yield return ask;
                if (!(ask.CardId is int id)) yield break;
                var chosen = State.GetCard(id);
                SetTapped(chosen, false);
                for (var i = 0; i < limits.Count; i++) if (limits[i].Cards.Contains(chosen)) used[i]++;
            }
        }

        private static TriggerType? FindStepTrigger(TurnStep step)
        {
            switch (step)
            {
                case TurnStep.Upkeep: return TriggerType.BeginningOfUpkeep;
                case TurnStep.Draw: return TriggerType.DrawStep;
                case TurnStep.PrecombatMain: return TriggerType.PrecombatMain;
                case TurnStep.BeginningOfCombat: return TriggerType.BeginningOfCombat;
                // Only when nobody can attack. Otherwise it is told after the declaration.
                case TurnStep.DeclareAttackers: return TriggerType.AttackersWereDeclared;
                case TurnStep.EndOfCombat: return TriggerType.EndOfCombat;
                case TurnStep.PostcombatMain: return TriggerType.PostcombatMain;
                case TurnStep.EndStep: return TriggerType.EndStep;
                case TurnStep.Cleanup: return TriggerType.CleanupStep;
                default: return null;
            }
        }

        private void WaitFor(DecisionType decision, PlayerState player)
        {
            State.Decision = decision;
            State.DecisionPlayerId = player.PlayerId;
        }

        // ---------------------------------------------------------------- Choices

        private void Ask(ChoiceType type, PlayerState player, string prompt, IEnumerable<ChoiceOption> options, int? cardId = null, ChoiceRequest request = null)
        {
            State.PendingChoice = new PendingChoice(State.NextId++, type, player.PlayerId, prompt, options.ToList(), cardId) { Request = request };
            _unseen.RemoveAll(u => u.PlayerId == player.PlayerId && (State.PendingChoice.Options.Any(o => o.CardId == u.CardId) || State.PendingChoice.Shown.Any(s => s.CardId == u.CardId)));
            WaitFor(DecisionType.Choice, player);
            Raise(new ChoiceRequested(State.PendingChoice));
        }

        private void ExecuteChoice(PlayerState player, PendingChoice choice, int optionIndex)
        {
            var option = choice.Options[optionIndex];
            if (choice.Request != null)
            {
                Answer(option);
                return;
            }
            switch (choice.Type)
            {
                case ChoiceType.Mulligan:
                    if (optionIndex == 0)
                    {
                        player.HasKeptHand = true;
                        // A tiny deck may not even fill the hand.
                        player.CardsToPutOnBottom = Math.Min(player.Hand.Count, CountCardsOwed(player.MulligansTaken));
                        WriteLog($"{player.Name} keeps.");
                    }
                    else
                    {
                        player.HasDecidedMulligan = true;
                        player.MulligansTaken++;
                        WriteLog($"{player.Name} takes a mulligan.");
                    }
                    break;

                case ChoiceType.PutCardOnBottom:
                    player.CardsToPutOnBottom--;
                    MoveCard(State.GetCard(option.CardId.Value), ZoneType.Library, toBottom: true,
                        text: $"{player.Name} puts a card on the bottom of their library.");
                    break;

                case ChoiceType.DiscardToHandSize:
                    DiscardCards(player, new[] { State.GetCard(option.CardId.Value) });
                    break;

                case ChoiceType.LegendRule:
                    State.KeptLegends.Add(State.GetCard(option.CardId.Value));
                    break;

                case ChoiceType.Sector:
                    State.GetCard(choice.CardId.Value).Sector = Sectors[option.Value];
                    break;

                case ChoiceType.Player:
                    LetProtect(State.GetPlayer(option.Value), State.GetCard(choice.CardId.Value));
                    break;

                case ChoiceType.CommanderReturn:
                    var commander = State.GetCard(choice.CardId.Value);
                    commander.AwaitsCommandZoneChoice = false;
                    if (optionIndex == 0)
                    {
                        ReportStateBasedAction(StateBasedAction.CommanderReturn, player, commander,
                            $"{player.Name} returns {commander.Name} to the command zone.");
                        MoveCard(commander, ZoneType.Command);
                    }
                    break;

                case ChoiceType.Miracle:
                    var (drawn, _, ability, source) = State.Miracles[0];
                    State.Miracles.RemoveAt(0);
                    if (option.Value == 0) break;
                    WriteLog($"{player.Name} reveals {drawn.Name}.");
                    AddTrigger(ability, source, new TriggerEvent(source == drawn ? TriggerType.DrawsCard : TriggerType.RevealsFirstDraw) { Card = drawn, PlayerId = player.PlayerId, Amount = 1 });
                    break;

                case ChoiceType.LibraryInstead:
                case ChoiceType.InsteadOfGraveyard:
                case ChoiceType.InsteadOfDestruction:
                case ChoiceType.InsteadOfDamage:
                case ChoiceType.ShieldedDamage:
                case ChoiceType.CommanderRedirect:
                    _heldQuestion.Answer(option);
                    _heldQuestion = null;
                    break;

                case ChoiceType.CardOrder:
                    if (option.CardId is int next) State.OpenOrders[0].Chosen.Add(State.GetCard(next));
                    else State.OpenOrders[0].IsDone = true;
                    break;
            }
        }
    }
}

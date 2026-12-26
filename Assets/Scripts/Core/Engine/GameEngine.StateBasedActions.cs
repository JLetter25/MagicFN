using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // State-based actions, and what happens when players lose.
    public sealed partial class GameEngine
    {
        /// <summary>Repeats all checks until none of them applies any more.</summary>
        /// <returns>False when a player has to make a choice first, or when the game has ended.</returns>
        private bool RunStateBasedActions()
        {
            var rounds = 0;
            UpdateDesignations();
            UpdateControl();
            RemoveNoncreaturesFromCombat();
            while (ApplyStateBasedActions())
            {
                // What was exiled "until this leaves the battlefield" comes back right afterwards (610.3), before anything else is checked.
                if (State.IsGameOver || State.IsMoveOpen || HasCardsToReturn()) return false;
                LoopGuard.Check(nameof(GameLimits.StateBasedActionRounds), ++rounds, _guard.Limits.StateBasedActionRounds, DescribeSituation);
                UpdateControl();
                RemoveNoncreaturesFromCombat();
                UpdateDesignations();
            }
            if (State.Decision != DecisionType.None) return false; // Which legendary permanent stays.
            if (HasCardsToReturn()) return false;
            FireStateTriggers();
            return !AskAboutCommanders();
        }

        /// <summary>
        /// Applies all checks at the same time (704.3), except for the return of commanders. Before that, everybody says which of their legendary
        /// permanents stay.
        /// </summary>
        /// <returns>Whether anything was done. False also when somebody is asked first.</returns>
        private bool ApplyStateBasedActions()
        {
            CheckPreparedCopies();
            EndPairs();
            if (EndBestow() || CompleteDungeons()) return true;
            var losers = State.LivingPlayers.Select(p => (Player: p, Loss: FindLoss(p))).Where(l => l.Loss != null).ToList();
            // The game ended as somebody won it, so nothing that comes later takes that player out (104.1).
            if (losers.Any(l => l.Player.LosesToWinner)) losers.RemoveAll(l => !l.Player.LosesToWinner);
            if (losers.Any(l => TryKeepPlaying(l.Player))) return true;
            var permanents = State.Battlefield.ToList();
            var leaving = permanents.Select(c => (Card: c, Reason: FindReasonToLeave(c))).Where(d => d.Reason != null).ToList();
            var harmed = leaving.Where(l => l.Reason == StateBasedAction.LethalDamage).Select(l => l.Card).ToList();
            if (AskWhatSaves(harmed, State.ChosenSubstitutes, canRegenerate: true, isByEffect: false) is HeldQuestion question)
            {
                AskAbout(question);
                return false;
            }
            var saved = FindSaved(harmed, State.ChosenSubstitutes, canRegenerate: true, isByEffect: false);
            State.ChosenSubstitutes.Clear();
            if (saved.Count > 0)
            {
                var moment = new object();
                foreach (var (card, substitute) in saved) Save(card, substitute, moment);
                return true;
            }
            var newestWorld = permanents.Where(c => c.Effective.HasType("World")).OrderByDescending(c => c.Timestamp).FirstOrDefault();
            if (newestWorld != null)
            {
                // Those that entered together are equally new, and then none of them stays (704.5k).
                if (newestWorld.EnteredWith != null && permanents.Any(c => c != newestWorld && c.EnteredWith == newestWorld.EnteredWith && c.Effective.HasType("World"))) newestWorld = null;
                leaving.AddRange(permanents.Where(c => c != newestWorld && c.Effective.HasType("World") && leaving.All(l => l.Card != c))
                    .Select(c => (Card: c, Reason: (StateBasedAction?)StateBasedAction.WorldRule)));
            }
            foreach (var roles in permanents.Where(c => c.AttachedToId != null && c.Effective.HasType("Role")).GroupBy(c => (c.AttachedToId, c.ControllerId)).Where(g => g.Count() > 1))
            {
                leaving.AddRange(roles.OrderByDescending(c => c.Timestamp).Skip(1).Where(c => leaving.All(l => l.Card != c)).Select(c => (Card: c, Reason: (StateBasedAction?)StateBasedAction.IllegalAura)));
            }
            foreach (var player in State.TurnOrderFrom(State.ActivePlayerId).Where(p => losers.All(l => l.Player != p)))
            {
                foreach (var legends in FindSameLegends(player))
                {
                    var kept = legends.FirstOrDefault(State.KeptLegends.Contains);
                    if (kept == null)
                    {
                        Ask(ChoiceType.LegendRule, player, $"You control more than one {legends.Key}. Choose which one to keep.",
                            legends.Select(c => new ChoiceOption($"Keep {c.Name}{(leaving.Any(l => l.Card == c) ? ", which is lost anyway" : "")}", c.InstanceId)));
                        return false;
                    }
                    leaving.AddRange(legends.Where(c => c != kept && leaving.All(l => l.Card != c)).Select(c => (Card: c, Reason: (StateBasedAction?)StateBasedAction.LegendRule)).ToList());
                }
            }
            foreach (var battle in permanents.Where(c => LacksProtector(c) && leaving.All(l => l.Card != c)))
            {
                var protectors = FindProtectors(battle.Effective.HasType("Siege"), battle.ControllerId).Where(p => losers.All(l => l.Player != p)).ToList();
                if (protectors.Count == 0) leaving.Add((battle, StateBasedAction.BattleProtector));
                else if (protectors.Count == 1) LetProtect(protectors[0], battle);
                else if (losers.All(l => l.Player.PlayerId != battle.ControllerId))
                {
                    Ask(ChoiceType.Player, State.GetPlayer(battle.ControllerId), $"Nobody protects {battle.Name} any more. Choose an opponent to protect it.",
                        protectors.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), battle.InstanceId);
                    return false;
                }
            }
            if (AskAboutSectors()) return false;
            State.KeptLegends.Clear();
            // Deathtouch only matters for damage since the last check.
            foreach (var card in permanents) card.HasDeathtouchDamage = false;
            var detached = permanents.Where(IsOnIllegalHost).ToList();
            // A creature that dies now still has all of its counters when "when it dies" looks at them.
            var cancelling = permanents.Where(c => c.GetCounters(CounterType.PlusOnePlusOne) > 0 && c.GetCounters(CounterType.MinusOneMinusOne) > 0 && leaving.All(l => l.Card != c)).ToList();
            var overfull = State.FindRules(RuleType.CounterLimit).Where(r => r.Source.GetCounters(r.Ability.Rule.CounterType) > r.Ability.Rule.Number && leaving.All(l => l.Card != r.Source)).ToList();
            if (losers.Count + leaving.Count + detached.Count + cancelling.Count + overfull.Count + State.StrayTokens.Count == 0) return false;

            foreach (var card in cancelling)
            {
                var pairs = Math.Min(card.GetCounters(CounterType.PlusOnePlusOne), card.GetCounters(CounterType.MinusOneMinusOne));
                ReportStateBasedAction(StateBasedAction.CounterCancellation, State.GetPlayer(card.ControllerId), card, null);
                ChangeCounters(card, CounterType.PlusOnePlusOne, -pairs);
                ChangeCounters(card, CounterType.MinusOneMinusOne, -pairs);
            }
            foreach (var (card, limit) in overfull)
            {
                ReportStateBasedAction(StateBasedAction.CounterLimit, State.GetPlayer(card.ControllerId), card, $"{card.Name} can't have more than {limit.Rule.Number} {limit.Rule.CounterType} counters.");
                ChangeCounters(card, limit.Rule.CounterType, limit.Rule.Number - card.GetCounters(limit.Rule.CounterType));
            }
            foreach (var card in detached)
            {
                TakeOff(card);
                ReportStateBasedAction(StateBasedAction.IllegalEquipment, State.GetPlayer(card.ControllerId), card, $"{card.Name} comes off.");
                Raise(new PermanentAttached(card.InstanceId, null));
            }
            foreach (var (card, reason) in leaving)
            {
                ReportStateBasedAction(reason.Value, State.GetPlayer(card.ControllerId), card, DescribeDeath(card, reason.Value));
            }
            // Lethal damage destroys a creature, too (701.8b), but no spell or ability does it.
            foreach (var (card, _) in leaving.Where(l => l.Reason == StateBasedAction.LethalDamage)) Trigger(new TriggerEvent(TriggerType.IsDestroyed) { Card = card, Snapshot = new CardSnapshot(card), PlayerId = card.ControllerId });
            // Sacrificing is what "whenever you sacrifice" looks for, so it is not the same as just dying.
            SacrificeCards(leaving.Where(l => l.Reason == StateBasedAction.SagaFinished).Select(l => l.Card).ToList());
            MoveTogether(leaving.Where(l => l.Reason != StateBasedAction.SagaFinished).Select(l => l.Card).ToList(), ZoneType.Graveyard);
            RemoveStrayTokens();

            foreach (var (player, loss) in losers) ReportStateBasedAction(loss.Value.Action, player, null, null);
            if (losers.Count > 0) LosePlayers(losers.Select(l => (l.Player, l.Loss.Value.Text)).ToList());
            return true;
        }

        /// <summary>Legendary permanents of a player with the same name (704.5j), one group for each name.</summary>
        private List<IGrouping<string, CardInstance>> FindSameLegends(PlayerState player)
        {
            var ignored = State.FindRules(RuleType.IgnoresLegendRule, player).ToList();
            return CardNames.Group(player.Battlefield.Where(c => c.Effective.HasType("Legendary") && !ignored.Any(r => r.Fits(r.Ability.Rule.Cards, c)))).Where(g => g.Count() > 1).ToList();
        }

        /// <summary>Who can protect a battle: any opponent of the player who controls a Siege (310.12a), and only that player for all others (310.9a).</summary>
        private IEnumerable<PlayerState> FindProtectors(bool isSiege, int controllerId) => State.TurnOrderFrom(controllerId).Where(p => (p.PlayerId != controllerId) == isSiege);

        /// <summary>A battle without a protector, or with one that it cannot have. As long as it is attacked, it does not get another one (704.5x).</summary>
        private bool LacksProtector(CardInstance card) => card.IsBattle && FindProtectors(card.Effective.HasType("Siege"), card.ControllerId).All(p => p.PlayerId != card.ProtectorId) &&
            State.Combat?.Attackers.Any(a => !a.HasLostTarget && a.Target.CardId == card.InstanceId) != true;

        private void LetProtect(PlayerState player, CardInstance battle)
        {
            battle.ProtectorId = player.PlayerId;
            ReportStateBasedAction(StateBasedAction.BattleProtector, player, battle, $"{player.Name} protects {battle.Name} now.");
        }

        /// <summary>Soulbond lasts only as long as both are creatures of the same player (702.95e).</summary>
        private void EndPairs()
        {
            foreach (var card in State.Battlefield.Where(c => c.IsInPair && (c.FindPartner() is not CardInstance other || !c.IsCreature || !other.IsCreature)).ToList()) card.EndPair();
        }

        /// <summary>A bestowed Aura that is on nothing any more becomes a creature instead of going to the graveyard (702.103f).</summary>
        private bool EndBestow()
        {
            var fallen = State.Battlefield.Where(c => c.IsBestowed && !HasLegalHost(c)).ToList();
            foreach (var card in fallen)
            {
                card.AttachedToId = null;
                card.CurrentFaceIndex = 0;
                WriteLog($"{card.Name} is a creature now.");
            }
            return fallen.Count > 0;
        }

        private (StateBasedAction Action, string Text)? FindLoss(PlayerState player)
        {
            if (State.FindRules(RuleType.CannotLoseTheGame, player).Any())
            {
                // Those two are about a single moment. Life, poison and commander damage are looked at again later.
                player.ReasonToLose = null;
                player.LosesToWinner = false;
                player.AttemptedDrawFromEmptyLibrary = false;
                return null;
            }
            if (player.ReasonToLose != null) return (StateBasedAction.CardEffect, player.ReasonToLose);
            if (player.Life <= 0 && !State.FindRules(RuleType.SurvivesWithoutLife, player).Any()) return (StateBasedAction.ZeroLife, "has no life left");
            if (player.AttemptedDrawFromEmptyLibrary) return (StateBasedAction.EmptyLibraryDraw, "drew from an empty library");
            if (player.PoisonCounters >= State.Rules.LethalPoison) return (StateBasedAction.TenPoison, $"has {player.PoisonCounters} poison counters");
            if (player.CommanderDamageReceivedByCardId.Values.Any(damage => damage >= State.Rules.LethalCommanderDamage))
            {
                return (StateBasedAction.CommanderDamage, $"took {State.Rules.LethalCommanderDamage} combat damage from one commander");
            }
            return null;
        }

        /// <summary>"If you would lose the game, instead exile this and your life total becomes 1." It does not help when somebody else wins.</summary>
        private bool TryKeepPlaying(PlayerState player)
        {
            var rules = State.FindRules(RuleType.InsteadOfLosing, player).Where(r => r.Source.Zone == ZoneType.Battlefield).Take(1).ToList();
            if (player.LosesToWinner || rules.Count == 0) return false;
            var rule = rules[0];
            player.ReasonToLose = null;
            player.AttemptedDrawFromEmptyLibrary = false;
            WriteLog($"{player.Name} would lose the game, but {rule.Source.Name} is exiled instead.");
            MoveTogether(new[] { rule.Source }, ZoneType.Exile);
            ((IGameEffects)this).ChangeLife(player.PlayerId, rule.Ability.Rule.Number - player.Life);
            return true;
        }

        private StateBasedAction? FindReasonToLeave(CardInstance card)
        {
            if (card.IsCreature)
            {
                // A "*" that the engine cannot work out does not kill the creature.
                if (card.Toughness <= 0 && !card.Effective.HasUnknownToughness) return StateBasedAction.ZeroToughness;
                // Damage from a source with infect or wither is not marked, but deathtouch counts for it all the same.
                var isLethal = card.HasDeathtouchDamage || (card.DamageMarked > 0 && card.DamageMarked >= ActionRules.GetDamageToDie(card));
                if (isLethal && !card.HasKeyword(Keyword.Indestructible)) return StateBasedAction.LethalDamage;
            }
            if (card.IsPlaneswalker && card.Loyalty <= 0 && !State.FindRules(RuleType.SurvivesWithoutLoyalty, State.GetPlayer(card.ControllerId)).Any()) return StateBasedAction.ZeroLoyalty;
            // The "when defeated" ability still needs the battle, and the last chapter still needs the Saga.
            if (card.IsBattle && card.Defense <= 0 && !HasOpenTrigger(card, TriggerType.Defeated)) return StateBasedAction.ZeroDefense;
            if (HasChapters(card) && card.GetCounters(CounterType.Lore) >= card.Face.Behavior.LastChapter &&
                !HasOpenTrigger(card, TriggerType.ChapterReached) && !card.HasKeyword(Keyword.CannotBeSacrificed))
            {
                return StateBasedAction.SagaFinished;
            }
            return card.IsAura && (card.Enchant != null || card.EnchantsOnly != null) && !HasLegalHost(card) ? StateBasedAction.IllegalAura : (StateBasedAction?)null;
        }

        private bool HasOpenTrigger(CardInstance card, TriggerType type) =>
            State.PendingTriggers.Any(t => t.Source == card && t.Event.Type == type) ||
            State.Stack.Any(i => i.SourceCardId == card.InstanceId && i.Trigger?.Type == type);

        /// <summary>False for a Saga that has lost its abilities. It gets no more lore counters and stays.</summary>
        private static bool HasChapters(CardInstance card) =>
            card.Face.Behavior.LastChapter > 0 && card.Effective.Triggers.Any(t => t.When.Type == TriggerType.ChapterReached);

        private bool HasLegalHost(CardInstance aura) => aura.EnchantsOnly == null && aura.Enchant.Cards == null
            ? !aura.IsCreature && aura.AttachedToPlayerId is int playerId && !State.GetPlayer(playerId).HasLost && !State.GetPlayer(playerId).IsProtectedFrom(aura) &&
                (aura.Enchant.Players != Side.Opponent || playerId != aura.ControllerId)
            : !aura.IsCreature && aura.AttachedToId is int id && State.TryGetCard(id, out var host) && (host.Zone != ZoneType.Battlefield || StaysOn(host, aura)) &&
            CanEnchant(aura, host);

        /// <summary>Animate Dead enchants a card in a graveyard, until it has put that card onto the battlefield.</summary>
        private bool CanEnchant(CardInstance aura, CardInstance host) => aura.EnchantsOnly is (int cardId, int zoneChanges)
            ? host.InstanceId == cardId && host.ZoneChangeCount == zoneChanges && host.Zone == ZoneType.Battlefield && host.IsCreature
            : host.Zone == aura.Enchant.Zone && aura.Enchant.Cards?.Matches(host, new EffectContext(State, aura, aura.ControllerId)) == true;

        /// <summary>Nothing stays on a permanent with protection from it, unless the one that gives the protection makes an exception.</summary>
        private bool StaysOn(CardInstance host, CardInstance card)
        {
            if (!host.IsProtectedFrom(card)) return true;
            var keeping = State.Battlefield.Where(o => o.AttachedToId == host.InstanceId && o.Face.Behavior.KeepsAttached?.Invoke(card, o) == true).ToList();
            // The exception is only for the protection of that one, and not for what another card gives.
            return keeping.Count > 0 && host.CountProtection(host.Effective, card) <=
                LayerSystem.Explain(State, host).Where(c => c.Effect == null && keeping.Contains(c.Source)).Sum(c => host.CountProtection(c.After, card) - host.CountProtection(c.Before, card));
        }

        private void TakeOff(CardInstance card)
        {
            if (!(card.AttachedToId is int hostId)) return;
            card.AttachedToId = null;
            Trigger(new TriggerEvent(TriggerType.BecomesUnattached) { Card = card, PlayerId = card.ControllerId, Amount = hostId });
        }

        /// <summary>
        /// Equipment only stays on creatures, a Fortification on lands, and both only while they are no creatures themselves. Nothing stays on a permanent with
        /// protection from it. What is none of these any more comes off, such as Dowsing Dagger as a land (rules 704.5n and 704.5p).
        /// </summary>
        private bool IsOnIllegalHost(CardInstance card)
        {
            if (!(card.AttachedToId is int id) || card.Effective.HasType("Aura") && !card.IsEquipment && !card.IsFortification) return false;
            if (!card.IsEquipment && !card.IsFortification) return true;
            return State.TryGetCard(id, out var host) && (card.IsEquipment && !host.IsCreature || card.IsFortification && !host.Effective.HasType("Land") || card.IsCreature || !StaysOn(host, card) || !MayAttachTo(card, host));
        }

        private void RemoveStrayTokens()
        {
            foreach (var token in State.StrayTokens)
            {
                RemoveFromZone(token);
                token.HasLeftGame = true;
                ReportStateBasedAction(StateBasedAction.TokenCeased, State.GetPlayer(token.OwnerId), token, null);
            }
            State.StrayTokens.Clear();
        }

        private static string DescribeDeath(CardInstance card, StateBasedAction reason)
        {
            switch (reason)
            {
                case StateBasedAction.ZeroToughness: return $"{card.Name} dies with toughness {card.Toughness}.";
                case StateBasedAction.ZeroLoyalty: return $"{card.Name} has no loyalty left.";
                case StateBasedAction.ZeroDefense: return $"{card.Name} has no defense left.";
                case StateBasedAction.IllegalAura: return $"{card.Name} has nothing to enchant.";
                case StateBasedAction.SagaFinished: return $"{card.Name} is finished.";
                case StateBasedAction.WorldRule: return $"{card.Name} gives way to a newer world.";
                case StateBasedAction.LegendRule: return $"The legend rule applies to {card.Name}.";
                case StateBasedAction.BattleProtector: return $"Nobody can protect {card.Name}.";
                default: return $"{card.Name} is destroyed.";
            }
        }

        /// <summary>Asks the first owner of a commander that has gone to a graveyard or into exile (903.9a), going around the table from the active player.</summary>
        private bool AskAboutCommanders()
        {
            foreach (var player in State.TurnOrderFrom(State.ActivePlayerId))
            {
                var commander = player.Graveyard.Concat(player.Exile).FirstOrDefault(c => c.AwaitsCommandZoneChoice);
                if (commander != null)
                {
                    var place = commander.Zone == ZoneType.Exile ? "exile" : "the graveyard";
                    Ask(ChoiceType.CommanderReturn, player, $"{commander.Name} is in {place}. Return it to the command zone?", new[]
                    {
                        new ChoiceOption("Return it to the command zone"),
                        new ChoiceOption($"Leave it in {place}")
                    }, commander.InstanceId);
                    return true;
                }
            }
            return false;
        }

        private void ReportStateBasedAction(StateBasedAction action, PlayerState player, CardInstance card, string text)
        {
            if (State.Step == TurnStep.Cleanup) State.CleanupNeedsPriority = true;
            Raise(new SbaTriggered(action, player.PlayerId, card?.InstanceId), text);
        }

        // ---------------------------------------------------------------- Losing

        /// <summary>
        /// Players have lost, and the others play on. This comes right before their cards leave the game, as the last moment to see them, and
        /// must not change anything.
        /// </summary>
        public event Action<IReadOnlyList<int>> PlayersLeaving;

        private void LosePlayers(IReadOnlyCollection<(PlayerState Player, string Reason)> losers)
        {
            // Everyone is marked first, so that players who lose together end the game in a draw.
            foreach (var (player, reason) in losers)
            {
                player.HasLost = true;
                Raise(new PlayerLost(player.PlayerId, reason), $"{player.Name} loses the game: {reason}.");
            }
            State.Touch();
            foreach (var (player, _) in losers) Trigger(new TriggerEvent(TriggerType.LosesGame) { PlayerId = player.PlayerId });
            // Abilities of what belongs to them leave the game too, even when somebody else controls it (ruling of Share the Spoils).
            State.PendingTriggers.RemoveAll(t => t.Event?.Type == TriggerType.LosesGame && losers.Any(l => l.Player.PlayerId == t.Source.OwnerId));
            var living = State.LivingPlayers.ToList();
            if (living.Count > 1)
            {
                PlayersLeaving?.Invoke(losers.Select(l => l.Player.PlayerId).ToList());
                foreach (var (player, _) in losers) RemoveFromGame(player);
                PassOnMonarchy();
                PassOnInitiative();
            }
            // Nobody is left to finish what one of them was doing.
            if (_process != null && State.GetPlayer(_processOwnerId).HasLost) StopProcess();

            if (living.Count > 1) return;
            // The game is over at once (104.2a), so everything stays as it was and can still be looked at.
            RevealFaceDownCards(State.Players);
            State.IsGameOver = true;
            State.WinnerId = living.FirstOrDefault()?.PlayerId;
            Raise(new GameEnded(State.WinnerId), living.Count == 1 ? $"{living[0].Name} wins the game." : "The game is a draw.");
        }

        /// <summary>
        /// A player who leaves takes all their cards along. Permanents they had only gained control of go back;
        /// anything else they controlled ceases to exist on the stack, or is exiled from the battlefield.
        /// </summary>
        private void RemoveFromGame(PlayerState player)
        {
            RevealFaceDownCards(new[] { player });
            // Other players' abilities notice that these permanents leave the battlefield, although they do not die.
            foreach (var card in State.Battlefield.Where(c => c.OwnerId == player.PlayerId).ToList())
            {
                Trigger(new TriggerEvent(TriggerType.LeavesBattlefield) { Card = card, Snapshot = new CardSnapshot(card), PlayerId = card.ControllerId });
            }
            foreach (var card in State.Cards.Where(c => c.OwnerId == player.PlayerId && !c.HasLeftGame).ToList())
            {
                if (card.Zone == ZoneType.Battlefield || card.Zone == ZoneType.PhasedOut) EndLinkedExiles(card);
                RemoveFromZone(card);
                card.ResetForZoneChange();
                card.HasLeftGame = true;
            }
            State.StrayTokens.RemoveAll(c => c.HasLeftGame);
            State.PendingTriggers.RemoveAll(t => t.ControllerId == player.PlayerId);
            State.DelayedTriggers.RemoveAll(t => t.ControllerId == player.PlayerId);
            State.PlayPermissions.RemoveAll(p => p.PlayerId == player.PlayerId);
            State.MutableExtraTurns.RemoveAll(t => t.PlayerId == player.PlayerId);
            foreach (var other in State.Players) other.TurnControls.RemoveAll(c => c.ControllerId == player.PlayerId);
            State.MutableContinuousEffects.RemoveAll(e => e.NewControllerId == player.PlayerId);
            State.Touch();
            UpdateControl();

            // A spell that an effect gave them goes back to whoever had it before, too.
            foreach (var item in State.Stack.Where(i => i.TakenBy.RemoveAll(id => State.GetPlayer(id).HasLost) > 0).ToList()) LetCardFollow(item);
            foreach (var item in State.Stack.Where(i => State.GetPlayer(i.ControllerId).HasLost).ToList())
            {
                var source = State.GetCard(item.SourceCardId);
                if (item.Kind == StackItemKind.Spell && !source.HasLeftGame && !source.IsToken) MoveCard(source, ZoneType.Exile);
                else if (item.Kind == StackItemKind.Spell && !source.HasLeftGame) RemoveCopy(source);
                TakeOffStack(item);
            }
            MoveTogether(player.Battlefield.Concat(FindPhasedOut().Where(c => c.ControllerId == player.PlayerId)).ToList(), ZoneType.Exile);
            State.Miracles.RemoveAll(m => m.Card.HasLeftGame);
            player.ManaPool.Clear();
        }
    }
}

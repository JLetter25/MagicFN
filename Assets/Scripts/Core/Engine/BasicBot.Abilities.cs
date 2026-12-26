using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>Activated abilities, and everything the bot does when it is not its own main phase.</summary>
    public sealed partial class BasicBot
    {
        /// <summary>How often an ability like "{R}: This creature gets +1/+0 until end of turn." is used in one turn.</summary>
        private const int MaximumPumps = 10;

        /// <summary>A spell that costs less than this is not worth a counterspell, unless it is aimed at the bot.</summary>
        private const int WorthCountering = 3;

        /// <summary>With this many lands, a permanent that makes mana can be given up for something else.</summary>
        private const int EnoughLands = 6;

        private static readonly Regex Pump = new Regex(@"\bgets? \+(?<power>\d+)/\+(?<toughness>\d+)", Options);
        private static readonly Regex Saves = new Regex(@"\bregenerate\b|\bgains? [^.]*\bindestructible\b", Options);
        private static readonly Regex UntilEndOfTurn = new Regex(@"\b(gets?|gains?) [^.]*until end of turn|\bregenerate\b|\bprevent (all|the next)\b", Options);
        private static readonly Regex CountersTarget = new Regex(@"\bcounter (up to one )?target\b", Options);
        private static readonly Regex Animates = new Regex(@"\bbecomes? an? [^.]*\bcreature\b", Options);

        /// <summary>How often each ability was used this turn.</summary>
        private readonly Dictionary<(int CardId, int ZoneChanges, int Ability), int> _uses = new Dictionary<(int, int, int), int>();

        /// <summary>Limits what a harmful spell or ability is aimed at. Null for no limit.</summary>
        private Func<CardInstance, bool> _isWanted;

        /// <summary>When an ability could be used.</summary>
        private enum Moment { MainPhase, UnderAttack, BeforeOwnTurn }

        // ---------------------------------------------------------------- Other moments

        /// <summary>An answer to a spell, an attack or a fight, or whatever is left to do before its own turn.</summary>
        private GameAction Respond(GameState state)
        {
            var player = state.GetPlayer(_playerId);
            if (state.Stack.Count > 0) return state.Stack.Last().ControllerId == _playerId ? null : Counter(state, player);

            var combat = state.Combat;
            var isDefending = combat?.Attackers.Any(a => a.DefendingPlayerId == _playerId) == true;
            if (state.Step == TurnStep.DeclareBlockers && (isDefending || state.ActivePlayerId == _playerId)) return HelpFighters(state, player);
            if (state.Step == TurnStep.DeclareAttackers && isDefending)
            {
                _isWanted = c => combat.Attackers.Any(a => a.CardId == c.InstanceId && a.DefendingPlayerId == _playerId);
                var answer = UseFast(state, player, Moment.UnderAttack);
                _isWanted = null;
                return answer;
            }
            var isNext = state.ActivePlayerId != _playerId && state.TurnOrderFrom(state.ActivePlayerId).Skip(1).FirstOrDefault() == player;
            return state.Step == TurnStep.EndStep && isNext ? UseFast(state, player, Moment.BeforeOwnTurn) : null;
        }

        private GameAction UseFast(GameState state, PlayerState player, Moment moment)
        {
            var plays = LegalActionGenerator.GetPlays(state, _playerId);
            var spells = plays.OfType<CastSpell>().Where(s => !IsTrick(TextOf(state, s)) && (moment != Moment.UnderAttack || IsAimed(state.GetCard(s.CardId).GetFace(s.FaceIndex).Behavior.Spell, TextOf(state, s))));
            return CastBest(state, player, spells) ?? UseAbility(state, player, plays, moment);
        }

        /// <summary>For under attack: it has to be able to do something to an attacker, and not only to a player.</summary>
        private static bool IsAimed(Ability ability, string text) => ability?.Modes.Any(m => m.Targets.Any(t => t.Cards != null && t.Zone == ZoneType.Battlefield) &&
            Harm.IsMatch(ability.IsModal && m.Text.Length > 0 ? m.Text : text)) == true;

        private static bool IsFast(GameState state, CastSpell spell)
        {
            var face = state.GetCard(spell.CardId).GetFace(spell.FaceIndex);
            return face.HasType("Instant") || face.HasKeyword(Keyword.Flash);
        }

        /// <summary>What an instant or sorcery does, and nothing for a permanent.</summary>
        private static string TextOf(GameState state, CastSpell spell)
        {
            var face = state.GetCard(spell.CardId).GetFace(spell.FaceIndex);
            return face.IsPermanent ? "" : face.OracleText;
        }

        /// <summary>Something that is only good during a fight.</summary>
        private static bool IsTrick(string text) => UntilEndOfTurn.IsMatch(text) && !Harm.IsMatch(text) && !Animates.IsMatch(text);

        // ---------------------------------------------------------------- Counterspells

        private GameAction Counter(GameState state, PlayerState player)
        {
            var top = state.Stack.Last();
            if (top.CannotBeCountered) return null;
            var isAimedAtMe = top.Targets.Any(t => t.PlayerId == _playerId || (t.CardId is int id && state.TryGetCard(id, out var card) && IsMine(card)));
            if (!isAimedAtMe && (top.Kind != StackItemKind.Spell || state.GetCard(top.SourceCardId).ManaValue < WorthCountering)) return null;

            var wanted = top.Kind == StackItemKind.Spell ? GameTarget.Card(top.SourceCardId) : GameTarget.Ability(top.Id);
            foreach (var play in LegalActionGenerator.GetPlays(state, _playerId).Where(p => !(p is PlayLand) && !IsOfOthers(state, p)))
            {
                var card = state.GetCard(play is CastSpell cast ? cast.CardId : ((ActivateAbility)play).CardId);
                var ability = play is CastSpell spell ? card.GetFace(spell.FaceIndex).Behavior.Spell : (Ability)card.Effective.Activated[((ActivateAbility)play).AbilityIndex];
                if (ability == null || (play is ActivateAbility && !IsWorthIt(state, player, card, (ActivatedAbility)ability))) continue;
                // Either all of it happens, or one mode has to be picked.
                var ways = HasChoice(ability) ? ability.MinimumModes > 1 ? Enumerable.Empty<int[]>() : Enumerable.Range(0, ability.Modes.Count).Select(i => new[] { i }) : new[] { Enumerable.Range(0, ability.Modes.Count).ToArray() };
                var modes = ways.FirstOrDefault(w => Counters(w.Select(i => ability.Modes[i]).ToList(), card));
                if (modes == null) continue;
                var action = play is CastSpell way
                    ? (GameAction)new CastSpell(_playerId, way.CardId, way.FaceIndex, new[] { wanted }, modes, way.Option) { TapsForMana = true }
                    : new ActivateAbility(_playerId, card.InstanceId, ((ActivateAbility)play).AbilityIndex, new[] { wanted }, modes) { TapsForMana = true };
                if (ActionRules.GetError(state, action) == null) return action;
            }
            return null;
        }

        private static bool Counters(IReadOnlyList<Mode> modes, CardInstance card)
        {
            var targets = modes.SelectMany(m => m.Targets).ToList();
            return targets.Count == 1 && (targets[0].Zone == ZoneType.Stack || targets[0].Abilities != null) &&
                   modes.Any(m => CountersTarget.IsMatch(m.Text.Length > 0 ? m.Text : card.Face.OracleText));
        }

        /// <summary>False also for a spell with several lines that all happen.</summary>
        private static bool HasChoice(Ability ability) => ability.MinimumModes < ability.Modes.Count;

        /// <summary>The targets of something without a choice between modes, or null.</summary>
        private static List<TargetSpec> FindTargets(Ability ability) => ability == null || HasChoice(ability) ? null : ability.Modes.SelectMany(m => m.Targets).ToList();

        // ---------------------------------------------------------------- Fights

        /// <summary>Makes its own creature win or survive a fight that it would not without help.</summary>
        private GameAction HelpFighters(GameState state, PlayerState player)
        {
            var fights = state.Combat.Attackers.Where(a => a.BlockerIds.Count == 1).Select(a => (Attacker: state.GetCard(a.CardId), Blocker: state.GetCard(a.BlockerIds[0])))
                .Select(f => IsMine(f.Attacker) ? (Mine: f.Attacker, Theirs: f.Blocker) : (Mine: f.Blocker, Theirs: f.Attacker))
                .Where(f => IsMine(f.Mine) && !IsMine(f.Theirs)).OrderByDescending(f => GetValue(f.Mine)).ToList();
            var free = state.Combat.Attackers.Where(a => a.BlockerIds.Count == 0 && !a.IsBlocked && a.Target.PlayerId != null && IsMine(state.GetCard(a.CardId))).ToList();
            if (fights.Count + free.Count == 0) return null;

            foreach (var play in LegalActionGenerator.GetPlays(state, _playerId))
            {
                switch (play)
                {
                    case CastSpell spell when IsTrick(TextOf(state, spell)) && !_tried.Contains(KeyOf(state.GetCard(spell.CardId))):
                    {
                        var card = state.GetCard(spell.CardId);
                        var ability = card.GetFace(spell.FaceIndex).Behavior.Spell;
                        var specs = FindTargets(ability);
                        if (specs == null || specs.Count > 1) continue;
                        var text = card.GetFace(spell.FaceIndex).OracleText;
                        foreach (var fight in fights.Where(f => Helps(text, f.Mine, f.Theirs, 1)))
                        {
                            var targets = specs.Count == 0 ? Array.Empty<GameTarget>() : new[] { GameTarget.Card(fight.Mine.InstanceId) };
                            var action = new CastSpell(_playerId, spell.CardId, spell.FaceIndex, targets, option: spell.Option) { TapsForMana = true };
                            if (ActionRules.GetError(state, action) != null) continue;
                            _tried.Add(KeyOf(card));
                            return action;
                        }
                        break;
                    }
                    case ActivateAbility use:
                    {
                        var card = state.GetCard(use.CardId);
                        var ability = card.Effective.Activated[use.AbilityIndex];
                        var specs = FindTargets(ability);
                        if (specs == null || specs.Count > 1 || !IsTrick(AfterCost(ability.Text)) || !IsWorthIt(state, player, card, ability)) continue;
                        var key = KeyOf(card, use.AbilityIndex);
                        _uses.TryGetValue(key, out var used);
                        var price = Math.Max(1, ability.Cost.Mana?.ManaValue ?? 0);
                        var left = ability.Cost.TapsSource || ability.IsOncePerTurn || ability.IsExhaust ? 1 - used : Math.Min(MaximumPumps - used, ManaPlanner.CountAvailable(state, player) / price);
                        if (left <= 0) continue;
                        // A tapped blocker still fights, but something that only helps itself is no use to others.
                        var hasTarget = specs.Count > 0;
                        var fighter = fights.Where(f => (hasTarget || f.Mine == card) && Helps(AfterCost(ability.Text), f.Mine, f.Theirs, left)).Select(f => f.Mine).FirstOrDefault()
                            ?? (AddsPower(ability.Text) ? free.Select(a => state.GetCard(a.CardId)).FirstOrDefault(c => hasTarget || c == card) : null);
                        if (fighter == null) continue;
                        var action = new ActivateAbility(_playerId, card.InstanceId, use.AbilityIndex, hasTarget ? new[] { GameTarget.Card(fighter.InstanceId) } : null) { TapsForMana = true };
                        if (ActionRules.GetError(state, action) != null) continue;
                        _uses[key] = used + 1;
                        return action;
                    }
                }
            }
            return null;
        }

        private static bool AddsPower(string text) => Pump.Match(text) is Match match && match.Success && int.Parse(match.Groups["power"].Value) > 0;

        /// <summary>Whether using it so many times turns the fight around.</summary>
        private static bool Helps(string text, CardInstance mine, CardInstance theirs, int times)
        {
            var (wins, dies) = (Kills(mine, theirs), Kills(theirs, mine));
            if (dies && Saves.IsMatch(text)) return true;
            var pump = Pump.Match(text);
            if (!pump.Success) return false;
            var power = mine.Power + times * int.Parse(pump.Groups["power"].Value);
            var toughness = times * int.Parse(pump.Groups["toughness"].Value);
            return (!wins && !theirs.HasKeyword(Keyword.Indestructible) && !theirs.IsProtectedFrom(mine) && power >= ActionRules.GetLethalDamage(mine, theirs)) ||
                   (dies && !theirs.HasKeyword(Keyword.Deathtouch) && theirs.Power < ActionRules.GetLethalDamage(theirs, mine) + toughness);
        }

        // ---------------------------------------------------------------- Abilities

        private static (int, int, int) KeyOf(CardInstance card, int ability) => (card.InstanceId, card.ZoneChangeCount, ability);

        /// <summary>Bots leave alone what any player may activate on the cards of others.</summary>
        private bool IsOfOthers(GameState state, GameAction play) => play is ActivateAbility use && state.GetCard(use.CardId).ControllerId != _playerId;

        /// <summary>What an ability does, without the cost, which often says "sacrifice" or "discard".</summary>
        private static string AfterCost(string text)
        {
            var colon = text.IndexOf(": ", StringComparison.Ordinal);
            return colon < 0 ? text : text.Substring(colon + 2);
        }

        private GameAction UseAbility(GameState state, PlayerState player, IReadOnlyList<GameAction> plays, Moment moment)
        {
            var uses = plays.OfType<ActivateAbility>().Where(a => !IsOfOthers(state, a) && !_uses.ContainsKey(KeyOf(state.GetCard(a.CardId), a.AbilityIndex)))
                .OrderByDescending(a => GetLoyaltyRank(state.GetCard(a.CardId), state.GetCard(a.CardId).Effective.Activated[a.AbilityIndex]));
            foreach (var use in uses)
            {
                var card = state.GetCard(use.CardId);
                var ability = card.Effective.Activated[use.AbilityIndex];
                if (!IsGoodMoment(state, player, card, ability, moment) || !IsWorthIt(state, player, card, ability)) continue;
                var action = Prepare(state, player, card, ability, use.AbilityIndex);
                if (action == null) continue;
                _uses[KeyOf(card, use.AbilityIndex)] = 1;
                return action;
            }
            return null;
        }

        /// <summary>The strongest ability that the planeswalker survives, or its last one as soon as there is enough loyalty.</summary>
        private static int GetLoyaltyRank(CardInstance card, ActivatedAbility ability) =>
            !ability.IsLoyalty ? 0 : ability.Cost.Loyalty <= -5 ? 3 : ability.Cost.Loyalty < 0 && card.Loyalty + ability.Cost.Loyalty > 0 ? 2 : ability.Cost.Loyalty >= 0 ? 1 : -1;

        private bool IsGoodMoment(GameState state, PlayerState player, CardInstance card, ActivatedAbility ability, Moment moment)
        {
            var text = AfterCost(ability.Text);
            if (IsTrick(text)) return false; // See HelpFighters.
            if (ability.Modes.Any(m => m.Targets.Any(t => t.Zone == ZoneType.Stack || t.Abilities != null))) return false; // See Counter.
            if (moment == Moment.UnderAttack) return !ability.IsLoyalty && IsAimed(ability, text);

            var lands = player.Battlefield.Count(c => c.Effective.HasType("Land"));
            if (ability.Cost.DiscardsSource)
            {
                // Cycling is for lands that are not needed any more, and for what is far too expensive.
                if (moment != Moment.BeforeOwnTurn) return false;
                return card.Effective.HasType("Land") ? lands >= EnoughLands : card.ManaValue > lands + 2 || !card.PlayableFaces.Any();
            }
            if (moment == Moment.BeforeOwnTurn) return !ability.IsLoyalty;

            // Its own main phase is for whatever helps to play cards or to attack, or cannot be used later.
            if (ability.IsLoyalty) return GetLoyaltyRank(card, ability) > 0 && !ability.Cost.IsLoyaltyX;
            var isBeforeCombat = state.Step == TurnStep.PrecombatMain;
            if (ability.Cost.TapPower > 0) return isBeforeCombat && !card.IsCreature && !card.IsHeldBySummoningSickness && IsWorthCrewing(player, card, ability.Cost.TapPower);
            if (Animates.IsMatch(text)) return isBeforeCombat && !card.IsCreature && !card.IsTapped && !card.IsHeldBySummoningSickness;
            if ((card.IsEquipment || card.IsFortification) && ability.IsSorcerySpeed) return isBeforeCombat && card.AttachedToId == null;
            if (card.Effective.HasType("Land") && ability.Cost.SacrificesSource) return true;
            // Whoever taps for something cannot attack.
            return (ability.IsSorcerySpeed || ability.IsSuspend) && !(isBeforeCombat && ability.Cost.TapsSource && card.IsCreature);
        }

        /// <summary>Only when the vehicle is stronger than those who tap for it, or when they could not attack anyway.</summary>
        private static bool IsWorthCrewing(PlayerState player, CardInstance vehicle, int needed)
        {
            var power = 0;
            foreach (var creature in player.Battlefield.Where(c => c != vehicle && c.IsCreature && !c.IsTapped && c.Power > 0).OrderBy(GetValue))
            {
                if (!creature.IsHeldBySummoningSickness && creature.Power >= vehicle.Power) return false;
                power += creature.Power;
                if (power >= needed) return true;
            }
            return false;
        }

        /// <summary>Whether it is ready to pay what the ability costs besides mana.</summary>
        private static bool IsWorthIt(GameState state, PlayerState player, CardInstance card, ActivatedAbility ability)
        {
            var cost = ability.Cost;
            var context = new EffectContext(state, card, player.PlayerId);
            var life = cost.Life + Math.Max(0, cost.LifeAmount?.Evaluate(context) ?? 0);
            if (life > 0 && player.Life - life < LowLife) return false;
            if (cost.IsLifeX || cost.IsSacrificeX || (cost.Gathering != null && cost.Gathering.Kind != CostKind.ExileFromGraveyard) || cost.DiscardsHand || cost.ReturnCount > 0 || cost.ExileCount > 0 || cost.AddsCounterType == CounterType.MinusOneMinusOne) return false;
            if (cost.RemovesCounterType == CounterType.PlusOnePlusOne && card.IsCreature && card.Toughness <= cost.RemovesCounterCount) return false;
            if (cost.MillCount > 0 && player.Library.Count < 20) return false;
            if (cost.DiscardCount > 0 && player.Hand.Where(c => c != card).Select(c => GetHandValue(c, player)).OrderBy(v => v).Take(cost.DiscardCount).DefaultIfEmpty(0).Max() > 3) return false;
            foreach (var (lost, count) in new[] { (cost.Sacrifice, cost.SacrificeCount), (cost.PermanentExile, cost.PermanentExileCount) }.Where(c => c.Item1 != null && c.Item2 > 0))
            {
                // Only what is hardly worth anything, such as small tokens.
                var spare = player.Battlefield.Where(c => lost.Matches(c, context) && !((cost.SacrificesSource || cost.ExilesSource) && c == card)).Select(GetValue).OrderBy(v => v).Take(count).ToList();
                if (spare.Count < count || spare.Last() > 2) return false;
            }
            if (!cost.SacrificesSource && !(cost.ExilesSource && card.Zone == ZoneType.Battlefield)) return true;
            if (card.IsCreature) return card.IsToken ? GetValue(card) <= 2 : false;
            // Lands stay, unless they fetch another one.
            var lands = player.Battlefield.Count(c => c.Effective.HasType("Land"));
            if (card.Effective.HasType("Land")) return Regex.IsMatch(ability.Text, @"\bsearch your library for [^.]*\b(land|plains|island|swamp|mountain|forest)\b", Options);
            return card.Effective.ManaOptions.Count == 0 || lands >= EnoughLands;
        }

        /// <summary>Picks modes and targets. The rest is asked for later.</summary>
        /// <returns>Null when it would be a waste.</returns>
        private ActivateAbility Prepare(GameState state, PlayerState player, CardInstance card, ActivatedAbility ability, int index)
        {
            var text = AfterCost(ability.Text);
            if (SweepsCreatures.IsMatch(text) && GetCreatureValue(player) * 1.5 >= state.LivingPlayers.Where(p => p != player).Sum(GetCreatureValue)) return null;
            var context = new EffectContext(state, card, _playerId);
            var needed = Math.Max(1, ability.MinimumModes);
            var sensible = Enumerable.Range(0, ability.Modes.Count).Select(i => (Index: i, Targets: ChooseTargets(ability.Modes[i].Targets, ability.IsModal ? ability.Modes[i].Text : text, context)))
                .Where(m => m.Targets != null && (ability.Modes[m.Index].Targets.Count == 0 || m.Targets.Any(t => !t.IsNone))).Take(needed).ToList();
            if (sensible.Count < needed) return null;
            var action = new ActivateAbility(_playerId, card.InstanceId, index, sensible.SelectMany(m => m.Targets).ToList(), ability.IsModal ? sensible.Select(m => m.Index).ToList() : null) { TapsForMana = true };
            return ActionRules.GetError(state, action) == null ? action : null;
        }
    }
}

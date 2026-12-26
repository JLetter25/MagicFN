using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // The basic changes that card effects are made of.
    public sealed partial class GameEngine
    {
        /// <summary>Puts the top cards into the hand. What may happen instead of that was decided before, see <see cref="Draws"/>.</summary>
        private void DrawCards(PlayerState player, int count)
        {
            if (player.HasLost || count <= 0) return;
            if (State.Step != TurnStep.Setup) player.LastDrawTurn = State.TurnNumber;
            var drawn = 0;
            for (; drawn < count; drawn++)
            {
                if (!State.CanDraw(player)) break;
                var card = player.Library.FirstOrDefault(c => !IsAwaitingMove(c));
                if (card == null)
                {
                    player.AttemptedDrawFromEmptyLibrary = true;
                    WriteLog($"{player.Name} cannot draw from an empty library.");
                    break;
                }
                MoveOrAsk(new[] { card }, ZoneType.Hand, toBottom: false);
                card.DrawnOnTurn = State.TurnNumber;
                if (State.Step == TurnStep.Setup) continue;
                var isFirstThisTurn = !State.History.Any(e => e.Type == TriggerType.DrawsCard && e.PlayerId == player.PlayerId);
                Trigger(new TriggerEvent(TriggerType.DrawsCard) { PlayerId = player.PlayerId, Amount = 1, IsFirstInDrawStep = IsFirstDrawInDrawStep(player), Drawn = card });
                if (!isFirstThisTurn || card.Zone != ZoneType.Hand) continue;
                State.Miracles.AddRange(card.Effective.Triggers.Where(t => t.Zone == ZoneType.Hand).Select(t => (card, card.ZoneChangeCount, t, card)));
                var seen = new TriggerEvent(TriggerType.RevealsFirstDraw) { Card = card, Snapshot = new CardSnapshot(card), PlayerId = player.PlayerId };
                foreach (var source in player.Battlefield.ToList())
                {
                    var looks = source.Effective;
                    State.Miracles.AddRange(looks.Triggers.Where((t, i) => IsTriggered(t, source, seen, looks.FindGrant(i))).Select(t => (card, card.ZoneChangeCount, t, source)));
                }
            }
            if (drawn > 0) WriteLog($"{player.Name} draws {(drawn == 1 ? "a card" : drawn + " cards")}.");
        }

        /// <summary>Miracle: the ability only triggers when the card is revealed as it is drawn, so nobody else has to know about it (702.94a).</summary>
        private void AskAboutMiracle()
        {
            var (card, count, _, source) = State.Miracles[0];
            var player = State.GetPlayer(card.OwnerId);
            if (card.Zone != ZoneType.Hand || card.ZoneChangeCount != count || player.HasLost)
            {
                State.Miracles.RemoveAt(0);
                return;
            }
            Ask(ChoiceType.Miracle, player, $"You have drawn {card.Name}. Reveal it{(source == card ? ", to cast it for its miracle cost" : $" for {source.Name}")}?", new[]
            {
                new ChoiceOption("Reveal it", value: 1), new ChoiceOption("Keep it hidden")
            }, card.InstanceId);
        }

        /// <param name="player">Who discards.</param>
        /// <param name="cards">What is discarded.</param>
        /// <param name="onTop">Those of them that go on top of the library, the last one last. Null for none.</param>
        /// <param name="isCost">Whether they are paid for something, which no effect can forbid any more.</param>
        private void DiscardCards(PlayerState player, IReadOnlyList<CardInstance> cards, IReadOnlyList<CardInstance> onTop = null, bool isCost = false)
        {
            var discarded = cards.Where(c => c.Zone == ZoneType.Hand && !c.HasLeftGame).ToList();
            if (discarded.Count == 0 || (!isCost && State.IsKeptFrom(player, "discard"))) return;
            var kept = onTop?.Where(discarded.Contains).ToList() ?? new List<CardInstance>();
            // Nobody else gets to see what goes on top of the library.
            WriteLog($"{player.Name} discards {string.Join(", ", discarded.Except(kept).Select(c => c.Name).Concat(kept.Select(_ => "a card that goes on top of the library")))}.");
            // Madness: into exile first, and from there it can be cast.
            var mad = discarded.Where(c => c.Face.Behavior.Madness != null && !kept.Contains(c)).ToList();
            MoveTogether(discarded.Except(mad).Except(kept).ToList(), ZoneType.Graveyard, cause: MoveCause.Discarded);
            foreach (var card in kept) MoveTogether(new[] { card }, ZoneType.Library, cause: MoveCause.DiscardedUnseen);
            MoveTogether(mad, ZoneType.Exile, cause: MoveCause.Discarded);
            foreach (var card in mad.Where(c => c.Zone == ZoneType.Exile))
            {
                AddTrigger(new TriggeredAbility("Madness", new TriggerCondition(TriggerType.Discards, TriggerSubject.Source), new Mode("Cast it for its madness cost, or put it into your graveyard.", new CastForMadness())),
                    card, new TriggerEvent(TriggerType.Discards) { Card = card, PlayerId = player.PlayerId });
            }
            foreach (var card in discarded) Trigger(new TriggerEvent(TriggerType.Discards) { Card = card, PlayerId = player.PlayerId, Moment = discarded, DoneBy = State.Resolving?.ControllerId, IsUnseen = kept.Contains(card) });
        }

        /// <param name="cards">What is sacrificed, if that is possible.</param>
        /// <param name="isByEffect">Whether the spell or ability that resolves asks for it. Otherwise it is a cost, a rule, or an ability of what enters the battlefield.</param>
        private void SacrificeCards(IReadOnlyList<CardInstance> cards, bool isByEffect = false)
        {
            var sacrificed = cards.Where(c => c.Zone == ZoneType.Battlefield && !c.HasLeftGame && (isByEffect ? c.CanBeSacrificed : !c.HasKeyword(Keyword.CannotBeSacrificed))).ToList();
            foreach (var card in sacrificed)
            {
                WriteLog($"{State.GetPlayer(card.ControllerId).Name} sacrifices {card.Name}.");
                Trigger(new TriggerEvent(TriggerType.Sacrificed) { Card = card, Snapshot = new CardSnapshot(card), PlayerId = card.ControllerId, Moment = sacrificed });
            }
            MoveTogether(sacrificed, ZoneType.Graveyard, cause: MoveCause.Sacrificed);
        }

        private void DestroyCards(IReadOnlyList<CardInstance> cards, bool canRegenerate = true)
        {
            var destroyed = cards.Where(c => c.Zone == ZoneType.Battlefield && !c.HasLeftGame && !c.HasKeyword(Keyword.Indestructible)).ToList();
            foreach (var card in destroyed.Where(c => c.GetCounters(CounterType.Shield) > 0).ToList())
            {
                destroyed.Remove(card);
                UseShieldCounter(card);
            }
            if (canRegenerate) destroyed.RemoveAll(TryRegenerate);
            destroyed.RemoveAll(TryUmbraArmor);
            foreach (var card in destroyed) WriteLog($"{card.Name} is destroyed.");
            var moment = new object();
            foreach (var card in destroyed) Trigger(new TriggerEvent(TriggerType.IsDestroyed) { Card = card, Snapshot = new CardSnapshot(card), PlayerId = card.ControllerId, DoneBy = State.Resolving?.ControllerId, Moment = moment });
            MoveTogether(destroyed, ZoneType.Graveyard, cause: MoveCause.Destroyed);
        }

        /// <summary>Destroys an Aura with umbra armor instead of what it enchants.</summary>
        private bool TryUmbraArmor(CardInstance card)
        {
            var aura = State.Battlefield.FirstOrDefault(c => c.AttachedToId == card.InstanceId && c.HasKeyword(Keyword.UmbraArmor));
            if (aura == null) return false;
            WriteLog($"{aura.Name} protects {card.Name}.");
            card.DamageMarked = 0;
            card.HasDeathtouchDamage = false;
            DestroyCards(new[] { aura });
            return true;
        }

        /// <summary>Uses up a regeneration shield instead of destroying the permanent: it is tapped, healed and out of combat.</summary>
        private bool TryRegenerate(CardInstance card)
        {
            if (card.RegenerationShields == 0) return false;
            card.RegenerationShields--;
            WriteLog($"{card.Name} regenerates.");
            card.DamageMarked = 0;
            card.HasDeathtouchDamage = false;
            State.Combat?.Remove(card.InstanceId);
            DoAs(card.ControllerId, () => SetTapped(card, true));
            State.Touch();
            return true;
        }

        private void UseShieldCounter(CardInstance card)
        {
            WriteLog($"{card.Name} loses a shield counter instead.");
            ChangeCounters(card, CounterType.Shield, -1);
        }

        // Who does something that is not said by the spell or ability that resolves, if there is one: who pays, and whose creature deals damage.
        private int? _acting;

        /// <summary>Whose spell or ability is doing something right now, or whose turn it is when none is.</summary>
        private int ActingPlayerId => _acting ?? State.Resolving?.ControllerId ?? State.ActivePlayerId;

        private void DoAs(int playerId, Action action)
        {
            var before = _acting;
            _acting = playerId;
            try { action(); }
            finally { _acting = before; }
        }

        private void SetTapped(CardInstance card, bool isTapped)
        {
            if (card.IsTapped == isTapped) return;
            if (!isTapped && card.GetCounters(CounterType.Stun) > 0)
            {
                WriteLog($"{card.Name} loses a stun counter instead of untapping.");
                ChangeCounters(card, CounterType.Stun, -1);
                return;
            }
            card.IsTapped = isTapped;
            Raise(new CardTapped(card.InstanceId, isTapped));
            Trigger(new TriggerEvent(isTapped ? TriggerType.BecomesTapped : TriggerType.BecomesUntapped) { Card = card, PlayerId = card.ControllerId, DoneBy = ActingPlayerId, Moment = _tapping ?? State.Resolving ?? (State.Step == TurnStep.Untap ? (object)State.TurnNumber : null) });
        }

        /// <summary>For "whenever one or more creatures become tapped": what is tapped together while attacking or paying. The untap step is one moment too.</summary>
        private object _tapping;

        /// <param name="player">Whose life it is.</param>
        /// <param name="change">What is gained, or lost when it is negative.</param>
        /// <param name="isReplaced">For a loss that happens instead of another one, whose amount has been changed already.</param>
        private void ChangeLife(PlayerState player, int change, bool isReplaced = false)
        {
            if (change < 0 && _lostTogether != null && _rescued.Contains(player.PlayerId)) return;
            if (change > 0 && State.FindRules(RuleType.CannotGainLife, player).Any()) return;
            if (change > 0 && State.FindRules(RuleType.LosesInsteadOfGaining, player).Any()) change = -change;
            if (change != 0 && State.FindRules(RuleType.LifeCannotChange, player).Any()) return;
            if (change < 0 && State.FindRules(RuleType.CannotLoseLife, player).Any()) return;
            if (change > 0) change = ReplaceAmount(ReplacementType.GainLife, player.PlayerId, null, change);
            if (change < 0 && !isReplaced) change = -ReplaceAmount(ReplacementType.LoseLife, player.PlayerId, null, -change);
            if (change == 0 || player.HasLost) return;
            if (change < 0 && !isReplaced && player.Life + change <= 0)
            {
                // Of several, one that can transform is the best choice (616.1).
                foreach (var rescue in State.FindRules(RuleType.TransformsAtNoLife, player).OrderBy(r => ((IGameEffects)this).CanTransform(r.Source.InstanceId) ? 0 : 1).Take(1))
                {
                    Rescue(player, rescue);
                    return;
                }
            }
            player.Life += change;
            State.Touch();
            Raise(new LifeChanged(player.PlayerId, change, player.Life), $"{player.Name} is at {player.Life} life.");
            if (change < 0 && _lostTogether != null)
            {
                _lostTogether.TryGetValue(player.PlayerId, out var already);
                _lostTogether[player.PlayerId] = already - change;
                return;
            }
            Trigger(new TriggerEvent(change > 0 ? TriggerType.GainLife : TriggerType.LoseLife) { PlayerId = player.PlayerId, Amount = Math.Abs(change), Moment = change < 0 ? State.Resolving : null });
        }

        /// <summary>What each player loses by damage that is dealt at the same time. For "whenever a player loses life" that is one loss.</summary>
        private Dictionary<int, int> _lostTogether;

        /// <summary>Whose loss by damage that is dealt at the same time was replaced as a whole.</summary>
        private readonly HashSet<int> _rescued = new HashSet<int>();

        /// <summary>The creature transforms, and the life total becomes the number. Without transforming the player loses the game.</summary>
        private void Rescue(PlayerState player, ActiveStatic rescue)
        {
            var turns = rescue.Source.TimesTurnedOver;
            ((IGameEffects)this).Transform(rescue.Source.InstanceId);
            var isTurned = rescue.Source.TimesTurnedOver != turns;
            // Damage that is dealt at the same time is one loss, so none of it counts, also not what came first.
            if (_lostTogether != null && _lostTogether.TryGetValue(player.PlayerId, out var already))
            {
                _lostTogether.Remove(player.PlayerId);
                player.Life += already;
            }
            ChangeLife(player, rescue.Ability.Rule.Number - player.Life, isReplaced: true);
            if (_lostTogether != null) _rescued.Add(player.PlayerId);
            if (!isTurned) ((IGameEffects)this).LoseGame(player.PlayerId, $"lost to {rescue.Source.Name}");
        }

        /// <summary>Losing life as a cost, for "whenever you pay life".</summary>
        private void PayLife(PlayerState player, int life)
        {
            if (life <= 0) return;
            ChangeLife(player, -life);
            Trigger(new TriggerEvent(TriggerType.PaysLife) { PlayerId = player.PlayerId, Amount = life });
        }

        bool IGameEffects.CanGetCounters(int cardId, string counterType) => !CannotGetCounters(State.GetCard(cardId), counterType);

        private bool CannotGetCounters(CardInstance card, string type) => State.FindRules(RuleType.CannotGetCounters).Any(r =>
            r.Ability.Rule.Cards != null && r.Fits(r.Ability.Rule.Cards, card) && (r.Ability.Rule.CounterType == null || r.Ability.Rule.CounterType == type));

        private bool CannotLoseCounters(CardInstance card, string type) => State.FindRules(RuleType.KeepsCounters).Any(r =>
            string.Equals(r.Ability.Rule.CounterType, type, StringComparison.OrdinalIgnoreCase) && r.Fits(r.Ability.Rule.Cards, card));

        /// <summary>
        /// Counters that no effect puts there, but a cost, damage or the start of a main phase. "If you would put" counts for them
        /// too, and "if an effect would put" does not (614.16).
        /// </summary>
        private void PutCounters(CardInstance card, string type, int amount, int doneBy) =>
            ChangeCounters(card, type, amount > 0 ? ReplaceAmount(ReplacementType.PlaceCounters, card.ControllerId, card, amount, type, doneBy: doneBy, isByEffect: false) : amount, doneBy);

        /// <summary>Adds or, with a negative amount, removes counters, exactly as many as given.</summary>
        private void ChangeCounters(CardInstance card, string type, int amount, int? doneBy = null)
        {
            if (amount > 0 && CannotGetCounters(card, type)) return;
            if (amount < 0 && CannotLoseCounters(card, type)) return;
            var before = card.GetCounters(type);
            card.AddCounters(type, amount);
            var after = card.GetCounters(type);
            if (after == before) return;
            Raise(new CountersChanged(card.InstanceId, type, after, after - before));

            if (after > before)
            {
                var isByEvolve = State.Resolving?.Ability is TriggeredAbility { IsEvolve: true } && State.Resolving.SourceCardId == card.InstanceId;
                Trigger(new TriggerEvent(TriggerType.CounterPlaced) { Card = card, PlayerId = card.ControllerId, Amount = after - before, CounterType = type, DoneBy = doneBy ?? ActingPlayerId, IsByEvolve = isByEvolve });
            }
            else
            {
                Trigger(new TriggerEvent(TriggerType.CounterRemoved) { Card = card, PlayerId = card.ControllerId, Amount = before - after, CounterType = type, DoneBy = ActingPlayerId });
            }
            if (type == CounterType.Lore)
            {
                for (var chapter = before + 1; chapter <= after; chapter++)
                {
                    Trigger(new TriggerEvent(TriggerType.ChapterReached) { Card = card, Chapter = chapter });
                    if (chapter == card.Face.Behavior.LastChapter) Trigger(new TriggerEvent(TriggerType.FinalChapterTriggers) { Card = card, PlayerId = card.ControllerId });
                }
            }
            if (type == CounterType.Defense && after == 0) Trigger(new TriggerEvent(TriggerType.Defeated) { Card = card });
        }

        /// <summary>What permanents and earlier effects make of damage: less, more, or none at all.</summary>
        private int ChangeDamage(CardInstance source, GameTarget target, int amount, bool isCombatDamage, List<PreventedDamage> prevented)
        {
            if (amount <= 0 || (target.CardId is int harmedId && (!State.TryGetCard(harmedId, out var victim) || victim.Zone != ZoneType.Battlefield))) return 0;
            if (target.PlayerId is int playerId && State.GetPlayer(playerId).HasLost) return 0;
            var rules = FindDamageRules(source, target, isCombatDamage).Where(r => r.Ability.Rule.RedirectsTo == null && (!r.Ability.Rule.Prevents || r.Source != null)).ToList();
            if (rules.Count == 0) return amount;
            if (rules.Any(r => r.Ability.Rule.Prevents && !r.Ability.Rule.IsReplacement) && CannotBePrevented(source, isCombatDamage))
            {
                prevented.AddRange(rules.Where(r => r.Ability.Rule.Prevents && r.Ability.Rule.ActsOnAllDamage).Select(r => new PreventedDamage(r, source, target, amount, 0)));
                rules.RemoveAll(r => r.Ability.Rule.Prevents && !r.Ability.Rule.IsReplacement);
            }
            foreach (var rule in FindBestOrder(rules, amount))
            {
                var after = ApplyTo(amount, rule);
                if (rule.Ability.Rule.IsReplacement) prevented.Add(new PreventedDamage(rule, source, target, amount, 0));
                else if (rule.Ability.Rule.Prevents && after < amount)
                {
                    prevented.Add(new PreventedDamage(rule, source, target, amount - after, amount - after));
                    if (rule.Ability.Rule.Shield?.Left is int left) rule.Ability.Rule.Shield.Left = left - (amount - after);
                    WriteLog(after == 0 ? $"The damage from {source.Name} is prevented." : $"{amount - after} damage from {source.Name} is prevented.");
                }
                amount = after;
                if (amount == 0) break;
            }
            return amount;
        }

        /// <summary>"If X is 5 or more, this spell can't be countered and the damage can't be prevented."</summary>
        private bool IsSure(StackItem item) => item.Kind == StackItemKind.Spell && State.GetCard(item.SourceCardId).Face.Behavior.IsSureFromX is int least && item.X >= least;

        /// <summary>615.12</summary>
        private bool CannotBePrevented(CardInstance source, bool isCombatDamage) => (State.Resolving != null && State.Resolving.SourceCardId == source.InstanceId && IsSure(State.Resolving)) || State.FindRules(RuleType.DamageCannotBePrevented).Any(r =>
            (!r.Ability.Rule.OnlyCombat || isCombatDamage) && r.IsAbout(State.GetPlayer(source.ControllerId)) && r.Fits(r.Ability.Rule.Cards, source));

        private int ApplyTo(int damage, ActiveStatic active)
        {
            var rule = active.Ability.Rule;
            if (rule.RaisesTo != null) return Math.Max(damage, rule.RaisesTo.Evaluate(new EffectContext(State, active.Source, active.ControllerId)));
            if (!rule.Prevents) return damage * rule.Times + rule.Number + (rule.Amount?.Evaluate(new EffectContext(State, active.Source, active.ControllerId)) ?? 0);
            if (rule.PreventsHalf is Rounding rounding) return rounding == Rounding.Up ? damage / 2 : damage - damage / 2;
            var most = rule.PreventsOnly ?? rule.Shield?.Left ?? int.MaxValue;
            return Math.Min(damage, Math.Max(rule.LeavesDamage, damage - Math.Min(damage, most)));
        }

        /// <summary>
        /// Whoever is dealt the damage may choose the order (616.1). The least damage is best for them, and what gets used up is
        /// saved for later when it makes no difference.
        /// </summary>
        private IEnumerable<ActiveStatic> FindBestOrder(List<ActiveStatic> rules, int amount)
        {
            int Rank(RuleChange r) => r.RaisesTo != null ? 6 : !r.Prevents ? r.Times > 1 ? 4 : 5 : r.Shield != null ? 3 : r.PreventsHalf != null || r.PreventsOnly != null || r.LeavesDamage > 0 ? 2 : 1;
            var usual = rules.OrderBy(r => Rank(r.Ability.Rule)).ToList();
            // With more than a few, all the orders would take too long.
            if (usual.Count < 2 || usual.Count > 6 || !usual.Any(r => r.Ability.Rule.Prevents) || Rank(usual[0].Ability.Rule) == 1) return usual;
            List<ActiveStatic> best = null;
            var least = int.MaxValue;
            void Try(List<ActiveStatic> done, int left)
            {
                if (done.Count == usual.Count || left == 0)
                {
                    if (left < least) (best, least) = (done.ToList(), left);
                    return;
                }
                foreach (var rule in usual.Where(r => !done.Any(d => d.Ability == r.Ability && d.Source == r.Source)).ToList())
                {
                    done.Add(rule);
                    Try(done, ApplyTo(left, rule));
                    done.RemoveAt(done.Count - 1);
                }
            }
            Try(new List<ActiveStatic>(), amount);
            return best;
        }

        /// <summary>Damage that one effect prevented, or that it would have prevented if that were possible.</summary>
        private sealed class PreventedDamage
        {
            public PreventedDamage(ActiveStatic by, CardInstance source, GameTarget target, int amount, int really)
            {
                (By, Source, Target, Amount, Really) = (by, source, target, amount, really);
            }

            public ActiveStatic By { get; }
            public CardInstance Source { get; }
            public GameTarget Target { get; }
            public int Amount { get; }
            public int Really { get; }
        }

        /// <summary>615.5: what else happens for prevented damage, right after the rest of it has been dealt.</summary>
        private void FinishPrevention(List<PreventedDamage> prevented)
        {
            foreach (var shield in prevented.Select(p => p.By.Ability.Rule.Shield).Where(s => s != null)) shield.IsUsed = !(shield.Left > 0);
            foreach (var group in prevented.Where(p => p.By.Ability.Rule.WhenPrevented != null)
                .GroupBy(p => (p.By.Ability, p.By.Source, p.Target.PlayerId, p.Target.CardId, From: p.By.Ability.Rule.IsForEachSource ? p.Source : null)).ToList())
            {
                var first = group.First();
                first.By.Ability.Rule.WhenPrevented(this, new EffectContext(State, first.By.Source, first.By.ControllerId), first.Source, first.Target, group.Sum(p => p.Amount));
            }
            foreach (var group in prevented.Where(p => p.Really > 0 && p.Target.PlayerId != null).GroupBy(p => p.Target.PlayerId))
            {
                Trigger(new TriggerEvent(TriggerType.DamagePrevented) { PlayerId = group.Key, Amount = group.Sum(p => p.Really) });
            }
        }

        /// <summary>
        /// Who is dealt the damage in the end, for "all damage that would be dealt to you is dealt to this creature instead". Each
        /// such effect works once, and not at all when the other permanent cannot be dealt damage any more (614.9).
        /// </summary>
        private GameTarget Redirect(CardInstance source, GameTarget target, bool isCombatDamage)
        {
            var used = new List<StaticAbility>();
            while (true)
            {
                if (target.CardId is int id && !State.TryGetCard(id, out _)) return target;
                var found = FindDamageRules(source, target, isCombatDamage).Where(r => r.Ability.Rule.RedirectsTo != null && !used.Contains(r.Ability))
                    .Select(r => (r.Ability, Card: r.Ability.Rule.RedirectsTo.Find(new EffectContext(State, r.Source, r.ControllerId)).FirstOrDefault()))
                    .FirstOrDefault(r => r.Card != null && r.Card.InstanceId != target.CardId && (r.Card.IsCreature || r.Card.IsPlaneswalker || r.Card.IsBattle));
                if (found.Card == null) return target;
                used.Add(found.Ability);
                target = GameTarget.Card(found.Card.InstanceId);
            }
        }

        private List<ActiveStatic> FindDamageRules(CardInstance source, GameTarget target, bool isCombatDamage)
        {
            var harmedCard = target.CardId is int id ? State.GetCard(id) : null;
            var harmed = State.GetPlayer(target.PlayerId ?? harmedCard.ControllerId);
            return State.FindRules(RuleType.Damage).Where(r =>
            {
                var rule = r.Ability.Rule;
                if ((rule.OnlyCombat && !isCombatDamage) || (rule.OnlyNoncombat && isCombatDamage)) return false;
                if ((rule.OnlyToPlayers && harmedCard != null) || (rule.OnlyToPermanents && harmedCard == null)) return false;
                if (!r.IsAbout(State.GetPlayer(source.ControllerId)) || !RuleChange.IsAbout(rule.Harmed, r.ControllerId, harmed.PlayerId)) return false;
                if (rule.Shield?.IsUsed == true || rule.Shield?.Left <= 0) return false;
                if (rule.HarmedPlayerId != null && rule.HarmedPlayerId != target.PlayerId) return false;
                if (rule.HarmedSideOf != null && rule.HarmedSideOf != harmed.PlayerId) return false;
                if (rule.HarmsEnchantedPlayer && (target.PlayerId == null || r.Source.AttachedToPlayerId != target.PlayerId)) return false;
                if (rule.HarmsChosenPlayer && r.Source.ChosenPlayerId != harmed.PlayerId) return false;
                if (rule.HarmedCards != null && (harmedCard == null ? !rule.IncludesPlayer : !r.Fits(rule.HarmedCards, harmedCard))) return false;
                return r.Fits(rule.Cards, source);
            }).ToList();
        }

        private void DealDamage(CardInstance source, GameTarget target, int amount, bool isCombatDamage) =>
            DealDamageTogether(new[] { (source, target, amount) }, isCombatDamage);

        /// <summary>
        /// Deals damage at the same moment. What one source does to several players and permanents then is one event: its
        /// controller gains life once with lifelink, and "whenever this creature deals damage" triggers once.
        /// </summary>
        /// <param name="hits">What deals the damage, a player or a permanent, and how much.</param>
        /// <param name="isCombatDamage">Whether it comes from fighting in the combat damage step.</param>
        /// <param name="lastKnown">The only source as it last was, if it has left the battlefield since. Its keywords still count.</param>
        /// <returns>How much was dealt to all of them together, after everything that adds to damage or prevents it.</returns>
        private int DealDamageTogether(IEnumerable<(CardInstance Source, GameTarget Target, int Amount)> hits, bool isCombatDamage, CardSnapshot lastKnown = null)
        {
            var prevented = new List<PreventedDamage>();
            var all = hits.Select(h => (h.Source, Target: Redirect(h.Source, h.Target, isCombatDamage), h.Amount)).ToList()
                .Select(h => (h.Source, h.Target, Amount: ChangeDamage(h.Source, h.Target, h.Amount, isCombatDamage, prevented))).ToList();
            var moment = new object();
            // One shield counter stops everything that is dealt at the same time.
            var shielded = all.Where(h => h.Amount > 0 && h.Target.CardId != null).Select(h => (h.Source, Card: State.GetCard(h.Target.CardId.Value)))
                .Where(h => h.Card.Zone == ZoneType.Battlefield && h.Card.GetCounters(CounterType.Shield) > 0 && !h.Card.IsProtectedFrom(h.Source))
                .Select(h => h.Card).Distinct().ToList();
            all.RemoveAll(h => shielded.Any(c => c.InstanceId == h.Target.CardId) && !CannotBePrevented(h.Source, isCombatDamage));
            foreach (var card in shielded) UseShieldCounter(card);

            // Looked up first, because the damage itself may change them.
            var dealtToPlayers = new Dictionary<int, int>();
            var dealtToCards = new Dictionary<CardInstance, (int Amount, int Excess, CardInstance Source, int? DoneBy)>();
            var lost = _lostTogether = new Dictionary<int, int>();
            var dealtInAll = 0;
            _rescued.Clear();
            var sources = all.GroupBy(h => h.Source)
                .Select(g => (Card: g.Key, Keywords: lastKnown?.Keywords ?? g.Key.Effective.Keywords, Hits: g.ToList())).ToList();
            foreach (var (card, keywords, dealtBySource) in sources)
            {
                bool Has(string keyword) => keywords.Any(k => Keyword.Is(k, keyword)) || GivesDamageKeyword(card, keyword);
                var excess = new Dictionary<GameTarget, int>();
                var dealt = dealtBySource.Where(h =>
                {
                    var before = State.ExcessDamage;
                    var isDealt = TryDealDamage(card, keywords, h.Target, h.Amount, isCombatDamage);
                    excess[h.Target] = State.ExcessDamage - before;
                    return isDealt;
                }).ToList();
                if (dealt.Count == 0) continue;
                if (!card.HasDealtDamage)
                {
                    card.HasDealtDamage = true;
                    State.Touch();
                }
                foreach (var hit in dealt.Where(h => h.Target.PlayerId != null))
                {
                    dealtToPlayers.TryGetValue(hit.Target.PlayerId.Value, out var already);
                    dealtToPlayers[hit.Target.PlayerId.Value] = already + hit.Amount;
                    if (isCombatDamage) State.CombatDamageThisGame.Add((lastKnown?.Name ?? card.Name, hit.Target.PlayerId.Value));
                }

                // Lifelink is part of the damage itself and does not use the stack.
                var total = dealt.Sum(h => h.Amount);
                dealtInAll += total;
                if (Has(Keyword.Lifelink)) ChangeLife(State.GetPlayer(lastKnown?.ControllerId ?? card.ControllerId), total);
                foreach (var type in isCombatDamage ? new[] { TriggerType.DealsDamage, TriggerType.DealsCombatDamage } : new[] { TriggerType.DealsDamage })
                {
                    Trigger(new TriggerEvent(type) { Card = card, Amount = total, IsAllDamage = true, Moment = moment, IsCombatDamage = isCombatDamage });
                    foreach (var hit in dealt)
                    {
                        var isToBattle = hit.Target.CardId is int id && State.GetCard(id).IsBattle;
                        Trigger(new TriggerEvent(type) { Card = card, PlayerId = hit.Target.PlayerId, Amount = hit.Amount, IsToBattle = isToBattle, IsToPlaneswalker = hit.Target.CardId is int planeswalkerId && State.GetCard(planeswalkerId).IsPlaneswalker, Moment = moment });
                    }
                }
                foreach (var hit in dealt.Where(h => h.Target.CardId != null))
                {
                    var harmed = State.GetCard(hit.Target.CardId.Value);
                    dealtToCards.TryGetValue(harmed, out var sum);
                    dealtToCards[harmed] = (sum.Amount + hit.Amount, sum.Excess + excess[hit.Target], sum.Source ?? card, sum.DoneBy ?? card.ControllerId);
                    Trigger(new TriggerEvent(TriggerType.IsDealtDamage) { Card = harmed, PlayerId = harmed.ControllerId, Amount = hit.Amount, Excess = excess[hit.Target], Moment = moment, Source = card, IsCombatDamage = isCombatDamage, DoneBy = card.ControllerId, SourceItem = isCombatDamage ? null : State.Resolving });
                }
            }
            foreach (var (harmed, sum) in dealtToCards.Select(p => (p.Key, p.Value)))
            {
                Trigger(new TriggerEvent(TriggerType.IsDealtDamage) { Card = harmed, PlayerId = harmed.ControllerId, Amount = sum.Amount, Excess = sum.Excess, IsAllDamage = true, Moment = moment, Source = sum.Source, IsCombatDamage = isCombatDamage, DoneBy = sum.DoneBy });
            }
            _lostTogether = null;
            foreach (var pair in lost) Trigger(new TriggerEvent(TriggerType.LoseLife) { PlayerId = pair.Key, Amount = pair.Value, Moment = moment });
            foreach (var pair in dealtToPlayers) Trigger(new TriggerEvent(TriggerType.PlayerIsDealtDamage) { PlayerId = pair.Key, Amount = pair.Value, Moment = moment, IsCombatDamage = isCombatDamage });
            FinishPrevention(prevented);
            return dealtInAll;
        }

        /// <summary>Damage beyond what is lethal, or beyond the loyalty or defense counters. The greatest of these counts (120.4a).</summary>
        private static int FindExcess(CardInstance card, int amount, bool isDeathtouch)
        {
            var limits = new List<int>();
            if (card.IsCreature)
            {
                var lethal = Math.Max(0, card.Toughness - card.DamageMarked);
                limits.Add(isDeathtouch ? Math.Min(1, lethal) : lethal);
            }
            if (card.IsPlaneswalker) limits.Add(card.Loyalty);
            if (card.IsBattle) limits.Add(card.GetCounters(CounterType.Defense));
            return limits.Count == 0 ? 0 : Math.Max(0, amount - limits.Min());
        }

        /// <summary>"Instant and sorcery spells you control have lifelink."</summary>
        private bool GivesDamageKeyword(CardInstance source, string keyword) => State.FindRules(RuleType.DamageHasKeyword).Any(r =>
            r.Ability.Rule.Cards != null && r.Ability.Rule.Keyword == keyword && source.Zone == ZoneType.Stack && r.Fits(r.Ability.Rule.Cards, source));

        /// <returns>False when no damage is dealt.</returns>
        private bool TryDealDamage(CardInstance source, IReadOnlyList<string> keywords, GameTarget target, int amount, bool isCombatDamage)
        {
            bool Has(string keyword) => keywords.Any(k => Keyword.Is(k, keyword)) ||
                GivesDamageKeyword(source, keyword) || State.FindRules(RuleType.DamageHasKeyword).Any(r => r.Ability.Rule.Cards == null && r.Ability.Rule.Keyword == keyword && (!r.Ability.Rule.OnlyToPlayers || (target.PlayerId is int id && RuleChange.IsAbout(r.Ability.Rule.Harmed, r.ControllerId, id))));
            if (amount <= 0) return false;
            if (target.PlayerId is int playerId)
            {
                var player = State.GetPlayer(playerId);
                if (player.HasLost) return false;
                if (player.IsProtectedFrom(source) && !CannotBePrevented(source, isCombatDamage))
                {
                    WriteLog($"{player.Name} has protection from {source.Name}.");
                    return false;
                }
                Raise(new DamageDealt(source.InstanceId, target, amount, isCombatDamage), $"{source.Name} deals {amount} damage to {player.Name}.");
                if (isCombatDamage && source.IsCommander) player.AddCommanderDamage(source.CommanderPart.InstanceId, amount);

                var poison = isCombatDamage ? keywords.Sum(ParseToxic) : 0;
                if (Has(Keyword.Infect)) poison += amount;
                else if (!State.FindRules(RuleType.DamageCostsNoLife, player).Any()) ChangeLife(player, -(player.Life - amount < 1 && player.Life > 0 && State.FindRules(RuleType.DamageLeavesOneLife, player).Any() ? player.Life - 1 : amount));
                if (poison > 0) DoAs(source.ControllerId, () => AddPoison(player, poison));
                return true;
            }

            if (!State.TryGetCard(target.CardId.Value, out var card) || card.Zone != ZoneType.Battlefield) return false;
            if (card.IsProtectedFrom(source) && !CannotBePrevented(source, isCombatDamage))
            {
                WriteLog($"{card.Name} has protection from {source.Name}.");
                return false;
            }
            Raise(new DamageDealt(source.InstanceId, target, amount, isCombatDamage), $"{source.Name} deals {amount} damage to {card.Name}.");
            // Looked up first, because removing the last loyalty counter does not change what it was.
            var (isPlaneswalker, isBattle) = (card.IsPlaneswalker, card.IsBattle);
            State.ExcessDamage += FindExcess(card, amount, Has(Keyword.Deathtouch));
            if (card.IsCreature)
            {
                if (Has(Keyword.Infect) || Has(Keyword.Wither)) PutCounters(card, CounterType.MinusOneMinusOne, amount, source.ControllerId);
                else card.DamageMarked += amount;
                if (Has(Keyword.Deathtouch)) card.HasDeathtouchDamage = true;
            }
            if (isPlaneswalker)
            {
                var keepsOne = amount >= card.Loyalty && card.Loyalty > 0 && State.FindRules(RuleType.KeepsLastLoyalty).Any(r => r.Fits(r.Ability.Rule.Cards, card));
                ChangeCounters(card, CounterType.Loyalty, keepsOne ? 1 - card.Loyalty : -amount);
            }
            if (isBattle) ChangeCounters(card, CounterType.Defense, -amount);
            return true;
        }

        private void AddPoison(PlayerState player, int amount)
        {
            amount = amount > 0 ? ChangePlayerCounters(player, amount, "poison") : Math.Max(amount, -player.PoisonCounters);
            if (amount == 0) return;
            player.PoisonCounters += amount;
            WriteLog($"{player.Name} has {player.PoisonCounters} poison counters.");
            if (amount > 0) Trigger(new TriggerEvent(TriggerType.GetsCounters) { PlayerId = player.PlayerId, Amount = amount, CounterType = "poison", DoneBy = ActingPlayerId });
        }

        /// <summary>What other effects make of the number of counters that a player gets.</summary>
        private int ChangePlayerCounters(PlayerState player, int amount, string type)
        {
            if (State.FindRules(RuleType.CannotGetCounters, player).Any(r => r.Ability.Rule.Cards == null && (r.Ability.Rule.CounterType == null || r.Ability.Rule.CounterType == type))) return 0;
            // The same as for counters on permanents, but only for abilities that say "or player".
            foreach (var active in State.FindStatics(s => s.Replacement?.IncludesPlayers == true).OrderBy(s => s.Ability.Replacement.IsHalved ? int.MaxValue : s.Ability.Replacement.Times))
            {
                var replacement = active.Ability.Replacement;
                var playerId = replacement.IsAboutWhoPuts ? ActingPlayerId : player.PlayerId;
                if ((replacement.Player == Side.You) != (active.ControllerId == playerId) || (replacement.Cards != null && active.ControllerId != player.PlayerId)) continue;
                amount = replacement.IsHalved ? amount / 2 : amount * replacement.Times + replacement.Plus;
            }
            return amount;
        }

        private static int ParseToxic(string keyword) =>
            keyword.StartsWith(Keyword.Toxic + " ", StringComparison.OrdinalIgnoreCase) && int.TryParse(keyword.Substring(Keyword.Toxic.Length + 1), out var n) ? n : 0;

        // ---------------------------------------------------------------- Control

        /// <summary>
        /// Moves permanents to whoever controls them now. The effect that started last decides; when it ends, the
        /// permanent goes back.
        /// </summary>
        private void UpdateControl()
        {
            var abandoned = new List<CardInstance>();
            // What has moved may end an effect that lasts "for as long as you control ~", and that may move something else.
            var hasMoved = true;
            for (var round = 0; hasMoved && round < 10; round++)
            {
                if (State.MutableContinuousEffects.RemoveAll(e => e.IsOver?.Invoke() == true) > 0) State.Touch();
                EndCopies(o => o.IsOver?.Invoke() == true);
                hasMoved = false;
                abandoned.Clear();
                // Looked at before anything changes, because abilities of these permanents trigger for whoever controlled them until now.
                foreach (var card in State.Battlefield.ToList())
                {
                    var controllerId = FindController(card);
                    if (controllerId != card.ControllerId && !State.GetPlayer(controllerId).HasLost) Trigger(new TriggerEvent(TriggerType.ChangesControl) { Card = card, PlayerId = card.ControllerId, DoneBy = controllerId });
                }
                foreach (var card in State.Battlefield.ToList())
                {
                    var controllerId = FindController(card);
                    if (State.GetPlayer(controllerId).HasLost) abandoned.Add(card);
                    else if (controllerId != card.ControllerId)
                    {
                        MoveTo(card, controllerId);
                        hasMoved = true;
                    }
                }
            }
            // Nobody is left to take these back.
            if (abandoned.Count > 0) MoveTogether(abandoned, ZoneType.Exile);

            void MoveTo(CardInstance card, int controllerId)
            {
                // It is still an ability of whoever loses control.
                Trigger(new TriggerEvent(TriggerType.LosesControl) { Card = card, PlayerId = card.ControllerId });
                State.Combat?.Remove(card.InstanceId);
                State.GetPlayer(card.ControllerId).MutableZone(ZoneType.Battlefield).Remove(card);
                State.GetPlayer(controllerId).MutableZone(ZoneType.Battlefield).Add(card);
                card.ControllerId = controllerId;
                card.SummoningSickness = true;
                card.HasSuspendHaste = false;
                State.Touch();
                Raise(new ControlChanged(card.InstanceId, controllerId), $"{State.GetPlayer(controllerId).Name} controls {card.Name}.");
            }
        }

        private int FindController(CardInstance card)
        {
            var controllerId = card.BaseControllerId;
            var timestamp = -1;
            foreach (var effect in State.ContinuousEffects.Where(e => e.NewControllerId != null && e.Affects(card)))
            {
                if (effect.Timestamp > timestamp && !State.GetPlayer(effect.NewControllerId.Value).HasLost)
                {
                    (controllerId, timestamp) = (effect.NewControllerId.Value, effect.Timestamp);
                }
            }
            foreach (var (source, _) in State.FindStatics(s => s.GrantsControl).Where(s => s.Source.AttachedToId == card.InstanceId))
            {
                if (source.Timestamp > timestamp && !State.GetPlayer(source.ControllerId).HasLost) (controllerId, timestamp) = (source.ControllerId, source.Timestamp);
            }
            return controllerId;
        }

        /// <summary>Ends effects whose time is up.</summary>
        private void EndEffects(Func<ContinuousEffect, bool> isOver)
        {
            if (State.MutableContinuousEffects.RemoveAll(e => isOver(e)) == 0) return;
            State.Touch();
            UpdateControl();
        }

        // ---------------------------------------------------------------- IGameEffects

        private List<CardInstance> FindCards(IReadOnlyList<int> ids) => ids.Select(State.GetCard).Where(c => !c.HasLeftGame).ToList();

        int IGameEffects.DealDamage(int sourceCardId, GameTarget target, int amount) =>
            ((IGameEffects)this).DealDamage(sourceCardId, new[] { target }, amount);

        int IGameEffects.DealDamage(int sourceCardId, IReadOnlyList<GameTarget> targets, int amount)
        {
            var source = State.GetCard(sourceCardId);
            return DealDamageTogether(targets.Select(t => (source, t, amount)), isCombatDamage: false, FindLastKnown(source));
        }

        int IGameEffects.DealDamage(int sourceCardId, IReadOnlyList<(GameTarget Target, int Amount)> hits)
        {
            var source = State.GetCard(sourceCardId);
            return DealDamageTogether(hits.Select(h => (source, h.Target, h.Amount)), isCombatDamage: false, FindLastKnown(source));
        }

        /// <summary>
        /// The source of the ability that resolves, as it was on the battlefield, if it has left. Null when the card is still
        /// the object that the ability means.
        /// </summary>
        private CardSnapshot FindLastKnown(CardInstance source)
        {
            var then = State.Resolving?.SourceSnapshot?.CardId == source.InstanceId ? State.Resolving.SourceSnapshot
                : State.Resolving?.Trigger?.Snapshot?.CardId == source.InstanceId ? State.Resolving.Trigger.Snapshot : null;
            if (then == null || then.ZoneChangeCount == source.ZoneChangeCount) return null;
            // It may have changed between being used and leaving.
            return source.LastKnown?.ZoneChangeCount == then.ZoneChangeCount ? source.LastKnown : then;
        }

        void IGameEffects.ChangeLife(int playerId, int change) => ChangeLife(State.GetPlayer(playerId), change);

        void IGameEffects.DrawCards(int playerId, int count) => DrawCards(State.GetPlayer(playerId), count);
        int IGameEffects.CountDraws(int playerId, int count) => ReplaceAmount(ReplacementType.DrawSeveral, playerId, null, count);
        bool IGameEffects.IsFirstDrawInDrawStep(int playerId) => IsFirstDrawInDrawStep(State.GetPlayer(playerId));

        void IGameEffects.Discard(int playerId, IReadOnlyList<int> cardIds) => DiscardCards(State.GetPlayer(playerId), FindCards(cardIds));

        IEnumerable<ChoiceRequest> IGameEffects.DiscardByEffect(int playerId, IReadOnlyList<int> cardIds)
        {
            var (player, onTop) = (State.GetPlayer(playerId), new List<CardInstance>());
            var why = State.FindRules(RuleType.DiscardsOntoLibrary, player).FirstOrDefault(r => !r.Ability.Rule.OnlyByOpponents || (State.Resolving != null && State.Resolving.ControllerId != playerId));
            while (why.Source != null)
            {
                var options = FindCards(cardIds).Where(c => c.Zone == ZoneType.Hand && !onTop.Contains(c)).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(playerId, $"{why.Source.Name}: put a card that you discard on top of your library instead of into your graveyard?", options, "Put {0} on top", "Discard the rest into your graveyard");
                yield return ask;
                if (ask.CardId == null) break;
                onTop.Add(State.GetCard(ask.CardId.Value));
            }
            DiscardCards(player, FindCards(cardIds), onTop);
        }

        /// <summary>
        /// While a mana ability happens whose amount was not known before: the mana that it makes, what that is like, and for whom it is. It
        /// only goes into the pool afterwards, together with what other cards do to it. Empty at any other time.
        /// </summary>
        private (List<ManaUnit> Mana, ManaUnit Like, int PlayerId) _making;

        void IGameEffects.AddMana(int playerId, ManaType[] mana, bool isKept, ManaRestriction restriction)
        {
            if (mana.Length == 0) return;
            if (_making.Mana != null && _making.PlayerId == playerId)
            {
                var like = _making.Like;
                _making.Mana.AddRange(mana.Select(type => like.As(type, restriction, isKept)));
                return;
            }
            var source = State.Resolving == null ? null : State.GetCard(State.Resolving.SourceCardId);
            foreach (var type in mana) State.GetPlayer(playerId).ManaPool.Add(new ManaUnit(type, source?.Effective.HasType("Snow") == true, restriction, isKept, from: source));
            Raise(new ManaAdded(playerId, null, mana));
        }

        void IGameEffects.AddCounters(int cardId, string counterType, int amount, int? byPlayerId)
        {
            var card = State.GetCard(cardId);
            if ((card.Zone != ZoneType.Battlefield && card.Zone != ZoneType.Exile) || card.HasLeftGame) return;
            DoAs(byPlayerId ?? ActingPlayerId, () =>
            {
                if (amount > 0 && card.Zone == ZoneType.Battlefield) amount = ReplaceAmount(ReplacementType.PlaceCounters, card.ControllerId, card, amount, counterType);
                ChangeCounters(card, counterType, amount);
            });
        }

        int IGameEffects.MoveCounters(int fromId, int toId, string counterType, int count)
        {
            var (from, to) = (State.GetCard(fromId), State.GetCard(toId));
            count = Math.Min(count, from.GetCounters(counterType));
            if (count <= 0 || from == to || from.Zone != ZoneType.Battlefield || to.Zone != ZoneType.Battlefield) return 0;
            if (CannotGetCounters(to, counterType) || CannotLoseCounters(from, counterType)) return 0;
            IGameEffects game = this;
            game.AddCounters(fromId, counterType, -count);
            game.AddCounters(toId, counterType, count);
            return count;
        }

        void IGameEffects.TakeFromStack(int cardId, ZoneType destination)
        {
            var item = State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == cardId);
            if (item != null) RemoveFromStack(item, isCountered: false, $"{item.Name} leaves the stack.", destination);
        }

        void IGameEffects.AttachToPlayer(int cardId, int playerId)
        {
            var (card, player) = (State.GetCard(cardId), State.GetPlayer(playerId));
            if (card.Zone != ZoneType.Battlefield || !card.IsAura || player.HasLost || player.IsProtectedFrom(card)) return;
            TakeOff(card);
            card.AttachedToPlayerId = playerId;
            card.Timestamp = State.NextId++;
            State.Touch();
            WriteLog($"{card.Name} is attached to {player.Name}.");
        }

        void IGameEffects.Unattach(int cardId)
        {
            TakeOff(State.GetCard(cardId));
            State.Touch();
        }

        void IGameEffects.AddPoison(int playerId, int amount) => AddPoison(State.GetPlayer(playerId), amount);

        void IGameEffects.MoveCard(int cardId, ZoneType destination, bool toLibraryBottom) =>
            ((IGameEffects)this).MoveCards(new[] { cardId }, destination, toLibraryBottom);

        void IGameEffects.PutIntoLibraries(IReadOnlyList<int> onTop, IReadOnlyList<int> onBottom) => MoveOrAsk(FindCards(onTop.Concat(onBottom).ToList()), ZoneType.Library, false, under: FindCards(onBottom));

        void IGameEffects.MoveCards(IReadOnlyList<int> cardIds, ZoneType destination, bool toLibraryBottom, bool isInOrder)
        {
            if (destination == ZoneType.Stack) throw new ArgumentException("Cards get onto the stack by being cast.", nameof(destination));
            MoveOrAsk(FindCards(cardIds).Where(c => destination != ZoneType.Exile || c.CanBeExiled).ToList(), destination, toLibraryBottom, isInOrder);
            // Whatever an ability of a permanent exiles is "exiled with" it (607.2a).
            if (destination == ZoneType.Exile && State.Resolving?.Kind == StackItemKind.Ability && State.Stack.Contains(State.Resolving)) ((IGameEffects)this).LinkExiledCards(State.Resolving, cardIds, false);
        }

        void IGameEffects.DeclineMadness(int cardId) => MoveTogether(FindCards(new[] { cardId }), ZoneType.Graveyard, cause: MoveCause.NotCast);

        IEnumerable<ChoiceRequest> IGameEffects.PutOntoBattlefield(int cardId, int controllerId, bool isTapped, int faceIndex)
        {
            if (!State.TryGetCard(cardId, out var card) || card.IsToken) yield break;
            foreach (var request in card.ExiledWith.Count == 0 ? EnterBattlefield(card, controllerId, isTapped, faceIndex) : EnterWithExiledParts(card, controllerId, isTapped)) yield return request;
            if (card.Zone == ZoneType.Battlefield) RememberPutOntoBattlefield(new[] { card });
        }

        /// <summary>For "the creature put onto the battlefield with ~", if an ability of a permanent does it that is still there.</summary>
        private void RememberPutOntoBattlefield(IEnumerable<CardInstance> cards)
        {
            if (!(State.Resolving?.SourceSnapshot is CardSnapshot source) || State.GetCard(source.CardId).ZoneChangeCount != source.ZoneChangeCount) return;
            State.GetCard(source.CardId).HasPutOntoBattlefield.AddRange(cards.Select(c => (c.InstanceId, c.ZoneChangeCount)));
        }

        Action<CardInstance> IGameEffects.AsItEnters { get; set; }
        bool IGameEffects.IsEnteringWithoutAbilities { get; set; }
        TargetSpec IGameEffects.EntersEnchanting { get; set; }

        IEnumerable<ChoiceRequest> IGameEffects.PutOntoBattlefieldTogether(IReadOnlyList<int> cardIds, Func<CardInstance, int> findController, bool isTapped)
        {
            var entered = new List<CardInstance>();
            foreach (var card in FindCards(cardIds).Where(c => !c.IsToken).SelectMany(WithExiledParts).Distinct().ToList())
            {
                foreach (var request in EnterBattlefield(card, findController(card), isTapped, 0, entered: entered)) yield return request;
            }
            RememberPutOntoBattlefield(entered);
            foreach (var card in entered) AnnounceEntering(card, entered);
        }

        void IGameEffects.Destroy(IReadOnlyList<int> cardIds, bool canRegenerate) => DestroyCards(FindCards(cardIds), canRegenerate);

        void IGameEffects.Sacrifice(IReadOnlyList<int> cardIds, bool isByEffect) => SacrificeCards(FindCards(cardIds), isByEffect);

        void IGameEffects.CounterSpell(int cardId) =>
            Counter(State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == cardId));

        void IGameEffects.CounterAndExile(int cardId) =>
            Counter(State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == cardId), ZoneType.Exile);

        void IGameEffects.CounterInto(int cardId, ZoneType zone) =>
            Counter(State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == cardId), zone);

        void IGameEffects.CounterStackItem(int stackItemId) => Counter(State.Stack.FirstOrDefault(i => i.Id == stackItemId));

        void IGameEffects.LinkExiledCards(StackItem ability, IReadOnlyList<int> cardIds, bool isUntilSourceLeaves, Func<GameState, bool> isOver)
        {
            if (ability.SourceSnapshot == null) return; // A spell is gone afterwards, so nothing can ask what was exiled with it.
            foreach (var link in FindCards(cardIds).Where(c => c.Zone == ZoneType.Exile).Select(c => new LinkedExile(ability.SourceSnapshot, c, isUntilSourceLeaves) { IsOver = isOver, Origin = ability.Origin }).ToList())
            {
                var already = State.LinkedExiles.FindIndex(link.IsSameAs);
                if (already < 0) State.LinkedExiles.Add(link);
                else if (isUntilSourceLeaves || isOver != null) State.LinkedExiles[already] = link;
            }
        }

        void IGameEffects.ArrangeLibraryTop(int playerId, IReadOnlyList<int> cardIds)
        {
            var library = State.GetPlayer(playerId).MutableZone(ZoneType.Library);
            var cards = FindCards(cardIds).Where(library.Contains).ToList();
            library.RemoveAll(cards.Contains);
            library.InsertRange(0, cards);
            State.Touch();
        }

        void IGameEffects.SetTapped(int cardId, bool isTapped, int? byPlayerId)
        {
            if (State.TryGetCard(cardId, out var card) && card.Zone == ZoneType.Battlefield) DoAs(byPlayerId ?? ActingPlayerId, () => SetTapped(card, isTapped));
        }

        void IGameEffects.Attach(int cardId, int toCardId) => Attach(State.GetCard(cardId), State.GetCard(toCardId));

        void IGameEffects.AddContinuousEffect(ContinuousEffect effect)
        {
            if (effect.IsEmpty) return;
            effect.Timestamp = State.NextId++;
            effect.Turn = State.TurnNumber;
            effect.SourceCardId = effect.SourceCardId ?? State.Resolving?.SourceCardId;
            foreach (var card in State.Battlefield.Where(effect.Affects))
            {
                foreach (var keyword in effect.Change.Keywords.Where(card.Effective.CannotHave)) effect.LeaveOut(card, keyword);
            }
            State.MutableContinuousEffects.Add(effect);
            State.Touch();
            if (effect.NewControllerId != null) UpdateControl();
        }

        void IGameEffects.SkipNext(int playerId, TurnStep? step, int count)
        {
            var player = State.GetPlayer(playerId);
            if (step == null) player.TurnsToSkip += count;
            else player.StepsToSkip.AddRange(Enumerable.Repeat(step.Value, count));
        }

        /// <summary>In the order of rule 725.1. State-based actions are checked next, and then <see cref="GoToCleanup"/> goes on.</summary>
        void IGameEffects.EndTurn()
        {
            WriteLog("The turn ends.");
            ExileStack();
            State.Combat = null;
            State.ExtraPhases.Clear();
            State.StepAfterExtraPhases = null;
            (State.MoreUpkeeps, State.MoreEndSteps, State.IsLoneUpkeep) = (0, 0, false);
            State.IsTurnEnding = true;
            State.Touch();
        }

        void IGameEffects.EmptyMana(int playerId)
        {
            State.GetPlayer(playerId).ManaPool.EndStep(true, true, _ => null);
            State.Touch();
        }

        /// <summary>Does what ending a turn and ending a combat phase have in common. (725.1a and b)</summary>
        private void ExileStack()
        {
            State.PendingTriggers.Clear();
            foreach (var item in State.Stack.ToList())
            {
                var card = State.GetCard(item.SourceCardId);
                if (item.Kind == StackItemKind.Spell && card.Zone == ZoneType.Stack)
                {
                    if (card.IsToken) RemoveCopy(card);
                    else MoveCard(card, ZoneType.Exile);
                }
                TakeOffStack(item);
            }
        }

        /// <summary>Outside of a combat phase nothing happens. (725.2)</summary>
        void IGameEffects.EndCombat()
        {
            if (State.Step < TurnStep.BeginningOfCombat || State.Step > TurnStep.EndOfCombat) return;
            WriteLog("The combat phase ends.");
            ExileStack();
            State.Combat = null;
            State.IsCombatEnding = true;
            State.Touch();
        }

        /// <summary>Goes on after the combat phase, without its end of combat step, so nothing triggers there.</summary>
        private void LeaveCombat()
        {
            State.IsCombatEnding = false;
            LoseMana(isEndOfTurn: false, isEndOfCombat: true);
            EnterNextPhase(TurnStep.PostcombatMain);
        }

        private void GoToCleanup()
        {
            State.IsTurnEnding = false;
            LoseMana(isEndOfTurn: true, isEndOfCombat: true);
            EnterStep(TurnStep.Cleanup);
        }

        void IGameEffects.AddExtraTurn(int playerId)
        {
            State.MutableExtraTurns.Add(playerId);
            WriteLog($"{State.GetPlayer(playerId).Name} takes an extra turn after this one.");
        }

        void IGameEffects.ControlNextTurn(int playerId, TurnControl control)
        {
            State.GetPlayer(playerId).TurnControls.Add(control);
            var when = $"{State.GetPlayer(playerId).Name}'s next {(control.IsOnlyForCombat ? "combat" : "turn")}";
            WriteLog($"{State.GetPlayer(control.ControllerId).Name} makes the decisions during {when}.");
        }

        void IGameEffects.Shuffle(int playerId) => Shuffle(State.GetPlayer(playerId));

        bool IGameEffects.CanTransform(int cardId)
        {
            var card = State.GetCard(cardId);
            if (card.Zone != ZoneType.Battlefield || card.HasLeftGame || !CanTurnOver(card) || State.FindRules(RuleType.CannotTransform).Any(r => r.Fits(r.Ability.Rule.Cards, card))) return false;
            // An ability only turns its own permanent over if that has not happened since the ability went on the stack, and a delayed one if not since it was made (701.27g).
            var then = State.Resolving?.Kind == StackItemKind.Ability && State.Resolving.SourceCardId == cardId ? State.Resolving.SourceSnapshot : null;
            if (then != null && then.ZoneChangeCount == card.ZoneChangeCount && then.TimesTurnedOver != card.TimesTurnedOver) return false;
            return !card.HasKeyword(Keyword.Daybound) && !card.HasKeyword(Keyword.Nightbound); // Only day and night turn these over.
        }

        void IGameEffects.Transform(int cardId)
        {
            if (((IGameEffects)this).CanTransform(cardId)) TurnOver(State.GetCard(cardId));
        }

        void IGameEffects.Flip(int cardId)
        {
            var card = State.GetCard(cardId);
            if (card.Zone != ZoneType.Battlefield || card.IsFlipped) return;
            var before = card.Name;
            // A copy of a flip card is flipped as well, and stays that whatever it becomes later (710.4).
            card.IsFlipped = true;
            if (card.MergedCards.Count > 0) ChangeParts(card, (face, _) => Flip(face, true));
            if (card.Name != before) WriteLog($"{before} is flipped and is {card.Name} now.");
        }

        /// <summary>
        /// Both kinds of double-faced cards can transform (712.3), but not into an instant or a sorcery (701.27e). One that is a copy of
        /// something else turns over like any other, and goes on being that copy (701.27c). So does a token that copies such a card (707.8a).
        /// </summary>
        private static bool CanTurnOver(CardInstance card)
        {
            if (card.MergedCards.Count > 0) return !card.IsFaceDown && (HasPartToTurnOver(card, 0) || HasPartToTurnOver(card, 1));
            return card.CurrentFaceIndex <= 1 && card.IsDoubleFaced && card.GetFace(1 - card.CurrentFaceIndex).IsPermanent;
        }

        private void TurnOver(CardInstance card)
        {
            if (!CanTurnOver(card)) return;
            var before = card.Name;
            if (card.MergedCards.Count > 0) TurnPartsOver(card);
            if (card.IsDoubleFaced) card.CurrentFaceIndex = 1 - card.CurrentFaceIndex;
            card.TimesTurnedOver++;
            card.Timestamp = State.NextId++;
            Raise(new CardTransformed(card.InstanceId, card.CurrentFaceIndex), $"{before} transforms into {card.Name}.");
            Trigger(new TriggerEvent(TriggerType.Transforms) { Card = card, PlayerId = card.ControllerId });
        }

        void IGameEffects.Write(string text) => WriteLog(text);
    }
}

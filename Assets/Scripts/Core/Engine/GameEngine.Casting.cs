using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Playing lands, making mana, casting spells, activating abilities, and paying for all of it.
    public sealed partial class GameEngine
    {
        private IEnumerable<ChoiceRequest> ExecutePlayLand(PlayerState player, PlayLand action)
        {
            var card = State.GetCard(action.CardId);
            var from = card.Zone;
            player.LandsPlayedThisTurn++;
            var needsNone = (card.Zone == ZoneType.Hand && card.OwnerId == player.PlayerId) || ActionRules.IsBackFromAdventure(player, card);
            var permission = needsNone ? null : ActionRules.FindPermissions(State, player, card, card.GetFace(action.FaceIndex)).Where(p => p.ForLands)
                .OrderBy(p => p.IsLimited).ThenBy(p => p.LandsEnterTapped).First();
            if (permission != null) UsePermission(permission, card);
            foreach (var request in EnterBattlefield(card, player.PlayerId, permission?.LandsEnterTapped == true, action.FaceIndex, text: $"{player.Name} plays {card.GetFace(action.FaceIndex).Name}.", isPlayed: true)) yield return request;
            if (permission?.Gift != null && card.Zone == ZoneType.Battlefield) GiveAfterPlaying(card, permission.Gift, player.PlayerId);
            Trigger(new TriggerEvent(TriggerType.PlaysLand) { Card = card, PlayerId = player.PlayerId, CameFrom = AsSeenBy(player.PlayerId, card, from) });
        }

        /// <summary>Where a card is played from, as cards ask for it: the hand of somebody else is not "your hand".</summary>
        private static ZoneType AsSeenBy(int playerId, CardInstance card, ZoneType zone) => zone == ZoneType.Hand && card.OwnerId != playerId ? StackItem.HandOfAnother : zone;

        /// <summary>For "If you do, it gains ...". It is about this permanent only for as long as it stays there.</summary>
        private void GiveAfterPlaying(CardInstance card, ManaGift gift, int playerId)
        {
            if (gift.Change != null) ((IGameEffects)this).AddContinuousEffect(new ContinuousEffect(new[] { card }, gift.Change, gift.Lasts, gift.PlayerId ?? playerId));
        }

        /// <param name="player">Who uses it.</param>
        /// <param name="card">The permanent.</param>
        /// <param name="option">The mana ability.</param>
        /// <param name="begun">The card whose ability is paid for with the mana, or null.</param>
        private IEnumerable<ChoiceRequest> UseManaAbility(PlayerState player, CardInstance card, ManaOption option, CardInstance begun = null)
        {
            if (option.Help != null)
            {
                if (option.Help == Keyword.Delve)
                {
                    WriteLog($"{player.Name} exiles {card.Name}.");
                    MoveTogether(new[] { card }, ZoneType.Exile, moment: _payment);
                }
                else DoAs(player.PlayerId, () => SetTapped(card, true));
                if (option.Help == Keyword.Convoke) _convoked.Add((card, card.ZoneChangeCount));
                foreach (var unit in ManaUses.FindOwnMana(State, player, card, option)) player.ManaPool.Add(unit);
                yield break;
            }

            var (before, from) = (new CardSnapshot(card), card.Zone);
            var receiver = player;
            if (option.IsForAnother)
            {
                var others = State.TurnOrderFrom(player.PlayerId).Where(p => p != player);
                var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{card.Name}: who gets the mana?", others.Select(p => new ChoiceOption(p.Name, value: p.PlayerId) { Target = GameTarget.Player(p.PlayerId) }), card.InstanceId);
                yield return ask;
                receiver = State.GetPlayer(ask.Value);
            }

            CardInstance sacrificed = null;
            if (option.Sacrifice != null)
            {
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{card.Name}: choose what to sacrifice for mana.",
                    ActionRules.GetSacrificesForMana(State, player, card, option), "Sacrifice {0}");
                yield return ask;
                sacrificed = State.GetCard(ask.CardId.Value);
            }

            var used = Announcement.ForMana(State, player, card, option, begun, tapsForMana: State.IsPaying);
            if (option.Extra != null)
            {
                foreach (var request in ChooseCostCards(used, false, new Outcome())) yield return request;
            }
            if (option.Choices != null) used.PlanPayment(option.Choices);
            else
            {
                foreach (var request in ChooseLife(player, used, $"for {card.Name}")) yield return request;
                // Who pays for something does not have to make the mana for this first.
                if (option.Cost != null && State.IsPaying) foreach (var request in TapForCost(player, used)) yield return request;
            }

            // What the permanent looks like has to be known before it is tapped or sacrificed.
            var changes = ManaUses.FindChanges(State, player, card, option, sacrificed);
            var mana = ManaUses.FindOwnMana(State, player, card, option, sacrificed);

            var payment = used.FindPayment();
            if (payment == null) yield break;
            SpendMana(player, payment);
            if (option.TapsSource) DoAs(player.PlayerId, () => SetTapped(card, true));
            PayCosts(used);
            if (State.IsMoveOpen) yield return null;
            var types = new Queue<ManaType>(option.Choices?.Types ?? Array.Empty<ManaType>());
            if (option.AnyCombinationOf != null)
            {
                for (var i = 0; i < mana.Count; i++)
                {
                    if (types.Count > 0)
                    {
                        mana[i] = mana[i].As(types.Dequeue());
                        continue;
                    }
                    var ask = AskForMana(receiver, card, option.AnyCombinationOf);
                    yield return ask;
                    mana[i] = mana[i].As((ManaType)ask.Value);
                }
            }

            if (option.OnceFor != null) card.UseOncePerTurn(option.OnceFor);
            var yield = changes.Apply(mana);
            var open = MakeMana(player, receiver, card, yield, option.Choices == null ? null : types, option.TapsSource ? "taps" : "uses");
            Trigger(new TriggerEvent(TriggerType.ActivatesManaAbility) { Card = card, Snapshot = before, PlayerId = player.PlayerId, CameFrom = from, IsFromBattlefield = from == ZoneType.Battlefield, ManaAbility = option });
            DealDamage(new[] { new DamagePart(card, GameTarget.Player(player.PlayerId), option.DamageToController) }, isCombatDamage: false);
            if (option.LifeGain > 0) ChangeLife(player, option.LifeGain);
            if (option.TapsSource) Trigger(new TriggerEvent(TriggerType.TapsForMana) { Card = card, PlayerId = player.PlayerId, Produced = yield.Own.Select(u => u.Type).ToList() });
            Trigger(new TriggerEvent(TriggerType.ManaAbilityResolves) { Card = card, PlayerId = player.PlayerId, Amount = yield.Own.Count });
            if (option.After != null)
            {
                // It needs a source and a controller like any ability, but never goes on the stack (605.3b).
                var item = new StackItem(State.NextId++, StackItemKind.Ability, player.PlayerId, card) { SourceSnapshot = new CardSnapshot(card), ManaAbility = option };
                foreach (var request in option.After.Run(new EffectContext(this, item, Array.Empty<GameTarget>()) { ManaMade = yield.Own.Select(u => u.Type).ToList() })) yield return request;
            }
            foreach (var request in AddMana(player, open, changes)) yield return request;
            if (option.SacrificesSource || (option.SacrificedWithout != null && card.Zone == ZoneType.Battlefield && card.GetCounters(option.SacrificedWithout) == 0)) SacrificeCards(new[] { card });
            if (sacrificed != null) SacrificeCards(new[] { sacrificed });
        }

        /// <summary>Puts the mana of a mana ability into the pool, with what other cards add to it.</summary>
        /// <param name="player">Who used the ability. What other cards add is theirs.</param>
        /// <param name="receiver">Who gets the mana of the ability itself.</param>
        /// <param name="card">The permanent.</param>
        /// <param name="yield">All the mana.</param>
        /// <param name="types">The types that the automatic payment has chosen, or null when the player is asked.</param>
        /// <param name="verb">What the player does with the permanent.</param>
        /// <returns>The mana whose type the player still has to choose.</returns>
        private List<AddedMana> MakeMana(PlayerState player, PlayerState receiver, CardInstance card, ManaYield yield, Queue<ManaType> types, string verb)
        {
            var (open, added) = (new List<AddedMana>(), new List<ManaUnit>());
            foreach (var one in yield.Added)
            {
                if (one.IsOpen && types == null) open.Add(one);
                else added.Add(one.As(one.IsOpen && types.Count > 0 && types.Dequeue() is var type && one.Types.Contains(type) ? type : one.Types[0]));
            }
            foreach (var unit in yield.Own) receiver.ManaPool.Add(unit);
            foreach (var unit in added) player.ManaPool.Add(unit);
            var made = yield.Own.Concat(receiver == player ? added : new List<ManaUnit>()).Select(u => u.Type).ToList();
            Raise(new ManaAdded(receiver.PlayerId, card.InstanceId, made), $"{player.Name} {verb} {card.Name} for {ManaCost.Format(made)}{(receiver == player ? "" : " for " + receiver.Name)}.");
            if (receiver != player) foreach (var unit in added) Raise(new ManaAdded(player.PlayerId, unit.From.InstanceId, new[] { unit.Type }), $"{unit.From.Name} adds {{{unit.Type}}}.");
            return open;
        }

        /// <summary>Asks for the types of the mana that other cards add, and lets them deal the damage that comes with it.</summary>
        private IEnumerable<ChoiceRequest> AddMana(PlayerState player, List<AddedMana> open, ManaChanges changes)
        {
            foreach (var one in open)
            {
                var ask = AskForMana(player, one.Source, one.Types);
                yield return ask;
                var unit = one.As((ManaType)ask.Value);
                player.ManaPool.Add(unit);
                Raise(new ManaAdded(player.PlayerId, one.Source.InstanceId, new[] { unit.Type }), $"{one.Source.Name} adds {{{unit.Type}}}.");
            }
            foreach (var (source, amount) in changes.Damage) DealDamage(new[] { new DamagePart(source, GameTarget.Player(player.PlayerId), amount) }, isCombatDamage: false);
        }

        private static ChoiceRequest AskForMana(PlayerState player, CardInstance card, IEnumerable<ManaType> types) => new ChoiceRequest(ChoiceType.Color, player.PlayerId,
            $"{card.Name}: choose {(types.Contains(ManaType.C) ? "the type" : "a color")} of mana.", types.Select(c => new ChoiceOption("{" + c + "}", value: (int)c)), card.InstanceId);

        // ---------------------------------------------------------------- Spells and activated abilities

        /// <summary>
        /// Asks for everything that is still open and only then moves the card and takes the payment. Until that
        /// point the player can take the spell back, and nothing has happened.
        /// </summary>
        private IEnumerable<ChoiceRequest> Cast(PlayerState player, CastSpell action)
        {
            var card = State.GetCard(action.CardId);
            var ways = ActionRules.GetWaysToCast(State, player, card, action).Where(w => w.FindProblem() == null &&
                ActionRules.GetGivenChoicesError(w, action.Targets, action.Modes, action.X, action.PhyrexianPaidWithLife) == null).ToList();
            return Cast(player, card, ways, action, new Outcome());
        }

        /// <param name="player">Who casts it.</param>
        /// <param name="card">The card, wherever it is.</param>
        /// <param name="ways">The ways that are possible now. The player picks one.</param>
        /// <param name="action">The choices that were already made, or null while something resolves.</param>
        /// <param name="outcome">Successful once the spell is on the stack.</param>
        private IEnumerable<ChoiceRequest> Cast(PlayerState player, CardInstance card, IReadOnlyList<Announcement> ways, CastSpell action, Outcome outcome)
        {
            if (ways.Count == 0) yield break;
            var spell = ways[0];
            var isForced = spell.Permission?.IsForced == true;
            if (isForced && !ways.Any(w => w.IsOwed))
            {
                var may = ChoiceRequest.YesOrNo(player.PlayerId, $"You do not have to cast {spell.Face.Name}, because it still costs something. Cast it?", card.InstanceId, $"Cast {spell.Face.Name}", "Don't cast it");
                yield return may;
                if (!may.IsYes) yield break;
            }
            var cancel = isForced ? Array.Empty<ChoiceOption>() : new[] { CreateCancel() };
            if (ways.Count > 1)
            {
                var names = ways.Select(w => (ways.Any(o => o.Face != w.Face) ? w.Face.Name + ": " : "") + DescribeWay(w)).ToList();
                // Two permissions for the same price can still do different things, but not when the same card gives them.
                var labels = ways.Select((w, i) => names[i] + (w.Permission?.From is string from && names.Count(n => n == names[i]) > 1 ? $" ({from})" : "")).ToList();
                var options = labels.Select((l, i) => new ChoiceOption(l, value: i) { Way = ways[i] }).Where((_, i) => labels.IndexOf(labels[i]) == i).ToList();
                if (options.Count > 1)
                {
                    var ask = new ChoiceRequest(ChoiceType.CastingOption, player.PlayerId, $"How do you want to cast {spell.Face.Name}?", options.Concat(cancel), card.InstanceId);
                    yield return ask;
                    if (ask.Answer.IsCancel) yield break;
                    spell = ways[ask.Value];
                    spell.WasPicked = true;
                }
            }

            var choices = new Outcome();
            foreach (var request in MakeChoices(spell, action?.Modes ?? Array.Empty<int>(), action?.X, action?.Targets ?? Array.Empty<GameTarget>(), action?.PhyrexianPaidWithLife, !isForced, choices)) yield return request;
            if (!choices.IsSuccess) yield break;
            PlayerState gifted = null;
            if (spell.Option?.IsGift == true)
            {
                var opponents = State.TurnOrderFrom(player.PlayerId).Where(p => p != player).ToList();
                gifted = opponents[0];
                if (opponents.Count > 1)
                {
                    var ask = new ChoiceRequest(ChoiceType.Player, player.PlayerId, $"{spell.Face.Name}: who gets the gift?", opponents.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)).Concat(cancel), card.InstanceId);
                    yield return ask;
                    if (ask.Answer.IsCancel) yield break;
                    gifted = State.GetPlayer(ask.Value);
                }
            }
            if (spell.Assistants.Count > 0)
            {
                foreach (var request in AskForAssistance(spell, !isForced)) yield return request;
                if (!spell.IsCancelled && !spell.IsByHand) foreach (var request in ChooseHelp(spell, !isForced)) yield return request;
                if (spell.IsCancelled || (spell.ChosenHelpers != null && !spell.CanPayNow)) yield break;
            }
            if (spell.IsByHand)
            {
                var paid = new Outcome();
                foreach (var request in PayByHand(spell, paid)) yield return request;
                if (!paid.IsSuccess) yield break;
            }
            var help = spell.Assistance;
            if (help?.Player.HasLost == true) yield break;
            if (help != null) foreach (var request in TapForCost(help.Player, help)) yield return request;
            foreach (var request in TapForCost(player, spell)) yield return request;
            var payment = spell.FindPayment();
            var assisted = help == null ? Array.Empty<ManaUnit>() : help.FindPayment();
            if (payment == null || assisted == null) yield break;

            // Something that resolves is still in the middle of its effect, and the active player gets priority after it.
            if (action != null) KeepPriority(player);
            SpendMana(player, payment);
            if (help != null) SpendMana(help.Player, assisted);
            var spent = payment.Select(u => (Unit: u, By: player.PlayerId)).Concat(assisted.Select(u => (Unit: u, By: help.Player.PlayerId))).ToList();
            if (spell.Permission != null) UsePermission(spell.Permission, card);
            var castFrom = card.Zone;
            var isSorceryTime = action != null && ActionRules.IsSorceryTime(State, player);
            var isFromCommandZone = castFrom == ZoneType.Command;
            MoveCard(card, ZoneType.Stack, faceIndex: spell.FaceIndex, controllerId: player.PlayerId);
            card.SpellX = spell.X;
            if (spell.ChosenType != null) card.ChosenType = spell.ChosenType;
            card.IsExiledFromStack = spell.Option?.IsFromGraveyard == true && !spell.Option.StaysAfterwards;
            if (spell.Permission?.ExilesAfterwards == true) card.Ends.Add(new SpellEnd());
            if (spell.Permission?.GoesUnderLibrary == true) card.Ends.Add(new SpellEnd { Zone = ZoneType.Library });
            if (isFromCommandZone) player.AddCommanderTax(card.InstanceId, CommanderTaxStep);

            var item = PutOnStack(spell, StackItemKind.Spell);
            item.Payment = spent.Select(s => s.Unit).Where(u => !u.IsHelp).ToList();
            item.AssistantId = help?.Player.PlayerId;
            item.ManaSpent = item.Payment.Select(u => u.Type).ToList();
            item.Noted = card.Face.Behavior.NotedAsCast?.Evaluate(new EffectContext(State, card, player.PlayerId)) ?? 0;
            // Known at once, for "When you cast ~, ... where X is the amount of mana spent to cast it" and for what it is worth as it enters.
            card.ManaSpent = item.ManaSpent;
            card.Convokers = item.Convokers = _convoked.ToList();
            card.TreasureMana = item.TreasureMana = spent.Count(s => s.Unit.IsFromTreasure);
            card.ArtifactMana = item.ArtifactMana = spent.Count(s => s.Unit.IsFromArtifact);
            item.ManaGifts = spent.Select(s => (s.Unit.Restriction?.Gift, s.By)).Append((Gift: spell.Permission?.Gift, By: player.PlayerId)).Where(g => g.Gift != null && g.Gift.Fits(card, State, g.By)).Select(g => g.Gift).ToList();
            card.ChangeAsSpell = item.ManaGifts.FirstOrDefault(g => g.AlsoChangesSpell)?.Change;
            item.CastFrom = AsSeenBy(player.PlayerId, card, castFrom);
            item.WasSorceryTime = isSorceryTime;
            item.CommanderTaxPaid = spell.Tax;
            item.CannotBeCountered = spent.Any(s => s.Unit.Restriction?.MakesUncounterable == true || (s.Unit.Restriction?.Gift?.CannotBeCountered == true && s.Unit.Restriction.Gift.Fits(card, State, s.By)));
            UseUpRules(player, card, item);
            item.CastingOption = CastingOption.JoinNames(spell.Permission?.Name, spell.Option?.Name);
            item.GiftedPlayerId = gifted?.PlayerId;
            card.Given = item.Given = FindGivenAbilities(card, spell.Option);
            item.TimesPaid = spell.FindTimesPaid();
            item.PhyrexianPaidWithLife = spell.PhyrexianPaidWithLife;
            item.AsCast = card.Face.Behavior.AsCast.Select(a => a.Evaluate(new EffectContext(this, item, item.Targets))).ToList();
            var givers = CountGivers(player, card, castFrom);
            PayCosts(spell, item);
            // What was paid with is gone before anything triggers because of the spell.
            if (State.IsMoveOpen) yield return null;
            // With Wort sacrificed as a cost, the spell no longer has conspire at the moment it becomes cast (601.2i).
            if (item.Given != null && CountGivers(player, card, castFrom) is var left && givers.Any(g => !left.TryGetValue(g.Key, out var number) || number < g.Value))
            {
                card.Given = item.Given = FindGivenAbilities(card, spell.Option, left);
            }
            Raise(new SpellCast(item), $"{player.Name} casts {item.Describe()}{DescribeTargets(item)}" +
                (isFromCommandZone ? $" from the command zone (tax {spell.Tax})" : "") + (gifted == null ? "" : $", with a gift for {gifted.Name}") + (help == null ? "" : $", and {help.Player.Name} pays {{{spell.AssistedMana}}} of it") + TellModes(item));
            State.SpellsCast.Add((player.PlayerId, card.Name));
            if (card.OnlyFace != null) ForgetPreparedCopy(card);
            player.SpellsCastThisGame++;
            Trigger(new TriggerEvent(TriggerType.CastSpell) { Card = card, PlayerId = player.PlayerId, Item = item });
            TriggerManaSpent(player, card, item, payment);
            if (help != null) TriggerManaSpent(help.Player, card, item, assisted);
            TriggerTargets(item);
            ReportDeeds(item);
            outcome.IsSuccess = true;
        }

        /// <summary>The end of the line about a spell: which modes were chosen for it, and by whom if it was an opponent.</summary>
        private string TellModes(StackItem item)
        {
            var modes = item.DescribeModes();
            return modes.Length == 0 ? "." : (item.ModeChooserId is int id && id != item.ControllerId ? $". {State.GetPlayer(id).Name} has chosen: " : ": ") + modes;
        }

        /// <summary>For "When that mana is spent to cast a creature spell, scry 1." It happens once for each such mana.</summary>
        /// <param name="player">Who spent it.</param>
        /// <param name="card">The spell, or the source of the ability.</param>
        /// <param name="item">What it paid for.</param>
        /// <param name="payment">All the mana that was spent.</param>
        private void TriggerManaSpent(PlayerState player, CardInstance card, StackItem item, IEnumerable<ManaUnit> payment)
        {
            var isSpell = item.Kind == StackItemKind.Spell;
            foreach (var unit in payment.Where(u => u.Restriction?.WhenSpent != null && (isSpell || u.Restriction.SpentOnAbilities)))
            {
                var (spells, ability) = unit.Restriction.WhenSpent.Value;
                // It comes from the permanent that made the mana, which can have left since (603.7e).
                var source = unit.From ?? card;
                if (isSpell && spells?.Matches(card, new EffectContext(State, source, player.PlayerId)) == false) continue;
                var spent = new TriggerEvent(isSpell ? TriggerType.CastSpell : TriggerType.ActivatesAbility) { Card = card, PlayerId = player.PlayerId, Item = item };
                var trigger = new PendingTrigger(ability, source, player.PlayerId, spent);
                if (source.ZoneChangeCount != unit.FromZoneChanges && source.LastKnown?.ZoneChangeCount == unit.FromZoneChanges) trigger.SourceSnapshot = source.LastKnown;
                State.PendingTriggers.Add(trigger);
            }
        }

        /// <summary>Uses up what applies to "the next spell you cast", and gives it to this one.</summary>
        private void UseUpRules(PlayerState player, CardInstance card, StackItem item)
        {
            var used = State.RuleEffects.Where(e => (e.Ability.Rule?.IsOnlyNext == true || e.Ability.CostChange?.IsOnlyNext == true) && e.ControllerId == player.PlayerId &&
                (e.Ability.Rule?.IsFrom == null || (item.CastFrom is ZoneType from && e.Ability.Rule.IsFrom(from))) &&
                (e.Ability.Rule?.Cards ?? e.Ability.CostChange?.Spells)?.Matches(card, new EffectContext(State, e.Source, e.ControllerId)) != false).ToList();
            State.RuleEffects.RemoveAll(used.Contains);
            item.CannotBeCountered |= used.Any(e => e.Ability.Rule?.Type == RuleType.SpellsCannotBeCountered);
            item.ManaGifts = item.ManaGifts.Concat(used.Where(e => e.Ability.Rule?.Type == RuleType.SpellsGetMore && e.Ability.Rule.Gift != null).Select(e => e.Ability.Rule.Gift)).ToList();
            foreach (var end in used.Where(e => e.Ability.Rule?.EndsIn != null)) card.Ends.Add(new SpellEnd { Zone = end.Ability.Rule.EndsIn.Value, OnlyAsItResolves = true, ControllerId = end.ControllerId, Cause = end.Source.Name });
        }

        /// <summary>One way to cast a card, for the question which one it is.</summary>
        private static string DescribeWay(Announcement way)
        {
            // A prototype has the name of the whole card.
            var usual = way.FaceIndex == SpecialFace.Alternate ? AlternateFace.Prototype : CastSpell.Normally;
            if (way.Permission != null)
            {
                var name = CastingOption.JoinNames(way.Permission.Name, way.Option?.Name);
                var isFree = name == null && way.Permission.IsFree;
                var costs = way.Costs.Select(c => c.TextWithoutMana).Where(t => t.Length > 0).ToList();
                if (way.Mana.ManaValue > 0 || way.Mana.XCount > 0 || (!isFree && costs.Count == 0)) costs.Insert(0, way.Mana.Total);
                return $"{name ?? (isFree ? (usual == CastSpell.Normally ? "Without" : usual + " without") + " paying its mana cost" : usual)}{(way.Permission.As == null ? "" : $" as {Wording.AddArticle(way.Permission.As)} spell")}" +
                    (costs.Count == 0 ? "" : $" for {string.Join(", ", costs)}");
            }
            if (way.Option == null || way.Option.Parts.All(p => p.Extra == null && !p.IsInstead)) return $"{way.Option?.Name ?? usual} for {way.Mana.Text}";
            if (way.Costs.Any(c => c.IsNamed) && way.Mana.XCount == 0) return $"{way.Option.Name} for {string.Join(", ", new[] { way.DescribePrice() }.Concat(way.Costs.Select(c => c.TextWithoutMana)))}";
            return string.Join(" + ", way.Option.Parts.Select(p => Wording.DescribeWay(p.Name, p.InsteadOfMana?.Text, p.Extra?.Text, !p.IsInstead)));
        }

        /// <summary>How many permanents and effects give each of these abilities to the spell right now.</summary>
        private Dictionary<CardBehavior, int> CountGivers(PlayerState player, CardInstance card, ZoneType castFrom) => card.Given == null ? new Dictionary<CardBehavior, int>()
            : ActionRules.FindGivenBehaviors(State, player, card, card.CurrentFaceIndex, castFrom).GroupBy(g => g).ToDictionary(g => g.Key, g => g.Count());

        /// <summary>The abilities of keywords that something else has given to the spell, such as replicate, if they were used to cast it.</summary>
        /// <param name="left">How often each of them is still given, or null when nothing has changed. What only does something as the spell is cast needs that.</param>
        private static CardBehavior FindGivenAbilities(CardInstance card, CastingOption option, IReadOnlyDictionary<CardBehavior, int> left = null)
        {
            CardBehavior found = null;
            foreach (var same in (option?.Parts ?? Array.Empty<CastingOption>()).GroupBy(p => p.Name))
            {
                // One ability for each time, but only one for replicate and the like, which counts all that was paid. A card with the same keyword of its own has one already.
                var needed = (same.First().IsRepeatable ? 1 : same.Count()) - (card.Face.Behavior.CastingOptions.Any(o => o.Name == same.Key) ? 1 : 0);
                foreach (var of in same.Where(p => p.Given != null).Take(needed).GroupBy(p => p.Given))
                {
                    var most = left == null || !of.Key.Triggers.Any(t => t.When.Type == TriggerType.CastSpell) ? of.Count() : left.TryGetValue(of.Key, out var number) ? number : 0;
                    for (var i = 0; i < Math.Min(of.Count(), most); i++) found = found == null ? of.Key : found.With(of.Key);
                }
            }
            return found;
        }

        /// <summary>Who is activating a craft ability right now, or null.</summary>
        private int? _crafterId;

        private IEnumerable<ChoiceRequest> Activate(PlayerState player, ActivateAbility action)
        {
            var card = State.GetCard(action.CardId);
            var ability = card.Effective.Activated[action.AbilityIndex];
            var announcement = Announcement.ForActivated(State, player, card, ability, action.TapsForMana || action.PaysByHand);
            announcement.IsByHand = action.PaysByHand;
            var choices = new Outcome();
            foreach (var request in MakeChoices(announcement, action.Modes, action.X, action.Targets, null, true, choices)) yield return request;
            if (!choices.IsSuccess) yield break;
            // Making the mana for it is a part of activating it (602.2b).
            if (ability.Cost.Craft != null) _crafterId = player.PlayerId;
            if (announcement.IsByHand)
            {
                var paid = new Outcome();
                foreach (var request in PayByHand(announcement, paid)) yield return request;
                if (!paid.IsSuccess)
                {
                    _crafterId = null;
                    yield break;
                }
            }
            foreach (var request in TapForCost(player, announcement)) yield return request;
            var payment = announcement.FindPayment();
            if (payment == null) yield break;

            // In the middle of a payment nobody has priority.
            if (!State.IsPaying) KeepPriority(player);
            SpendMana(player, payment);
            if (ability.IsExhaust || ability.IsOnlyOnceEver) card.Exhaust(ability);
            if (ability.IsSpecialAction)
            {
                var place = card.Zone == ZoneType.Library ? "the top of their library" : "their hand";
                if (ability.IsOncePerTurn) ActionRules.UseUp(card, ability);
                // The item never gets onto the stack, but it knows what was paid, such as the creature that Food Chain exiled.
                var direct = CreateItem(announcement, StackItemKind.Ability);
                // With X, or an amount that depends on what is paid, it is no option of the automatic payment, but still a mana ability.
                var changes = ManaChanges.Find(State, player, card, ability.Cost.TapsSource, ability.Cost.SacrificesSource ? card : null);
                var (before, from) = (new CardSnapshot(card), card.Zone);
                var (made, like) = (new List<ManaUnit>(), ManaUses.CreateMana(card));
                PayCosts(announcement, direct);
                if (State.IsMoveOpen) yield return null;
                if (ability.IsManaAbility) Trigger(new TriggerEvent(TriggerType.ActivatesManaAbility) { Card = card, Snapshot = before, PlayerId = player.PlayerId, CameFrom = from, IsFromBattlefield = from == ZoneType.Battlefield, ManaAbility = ability });
                if (ability.IsExhaust) Trigger(new TriggerEvent(TriggerType.ActivatesExhaustAbility) { Card = card, Snapshot = before, PlayerId = player.PlayerId });
                _making = (made, like, player.PlayerId);
                try
                {
                    foreach (var request in _effects.Resolve(direct, this)) yield return request;
                }
                finally
                {
                    _making = default;
                }
                if (made.Count > 0)
                {
                    var yield = changes.Apply(made);
                    var open = MakeMana(player, player, card, yield, null, ability.Cost.TapsSource ? "taps" : "uses");
                    if (ability.Cost.TapsSource) Trigger(new TriggerEvent(TriggerType.TapsForMana) { Card = card, PlayerId = player.PlayerId, Produced = yield.Own.Select(u => u.Type).ToList() });
                    Trigger(new TriggerEvent(TriggerType.ManaAbilityResolves) { Card = card, PlayerId = player.PlayerId, Amount = made.Count });
                    foreach (var request in AddMana(player, open, changes)) yield return request;
                    yield break;
                }
                if (ability.IsCompanionMove) WriteLog($"{player.Name} puts their companion {card.Name} into their hand.");
                // Nobody else may learn which card was foretold.
                if (card.Zone == ZoneType.Battlefield && !ability.IsByRules) WriteLog($"{player.Name} uses {card.Name}.");
                else if (!ability.IsByRules) WriteLog(card.IsHidden ? $"{player.Name} exiles a card from {place} face down." : $"{player.Name} exiles {card.Name} from {place} to cast it later.");
                yield break;
            }
            var item = PutOnStack(announcement, StackItemKind.Ability);
            item.Payment = payment.Where(u => !u.IsHelp).ToList();
            item.ManaSpent = payment.Select(u => u.Type).ToList();
            if (ability.IsLoyalty || card.Effective.IsOnceEachTurn(ability)) ActionRules.UseUp(card, ability);
            var isPermanent = card.Zone == ZoneType.Battlefield;
            PayCosts(announcement, item);
            if (State.IsMoveOpen) yield return null;
            _crafterId = null;
            Raise(new AbilityActivated(item), $"{player.Name} uses {item.Describe()}{DescribeTargets(item)}");
            Trigger(new TriggerEvent(TriggerType.ActivatesAbility) { Card = card, Snapshot = item.SourceSnapshot, PlayerId = player.PlayerId, Item = item, IsFromBattlefield = isPermanent });
            if (ability.IsExhaust) Trigger(new TriggerEvent(TriggerType.ActivatesExhaustAbility) { Card = card, Snapshot = item.SourceSnapshot, PlayerId = player.PlayerId, Item = item });
            if (ability.IsCycling) player.Cycled.Add(card.Name);
            if (ability.IsCycling) Trigger(new TriggerEvent(TriggerType.Cycles) { Card = card, PlayerId = player.PlayerId, Amount = item.X, Item = item });
            TriggerManaSpent(player, card, item, payment);
            TriggerTargets(item);
            ReportDeeds(item);
        }

        private StackItem PutOnStack(Announcement announcement, StackItemKind kind)
        {
            var item = CreateItem(announcement, kind);
            State.MutableStack.Add(item);
            State.Touch();
            return item;
        }

        private StackItem CreateItem(Announcement announcement, StackItemKind kind) =>
            new StackItem(State.NextId++, kind, announcement.Player.PlayerId, announcement.Card, announcement.Ability)
            {
                Modes = announcement.Modes,
                ModeChooserId = announcement.Context.ModeChooserId,
                X = announcement.X,
                Targets = announcement.Targets,
                Shares = announcement.Shares,
                TargetSpecs = announcement.TargetSpecs,
                TargetZoneChanges = announcement.Targets.Select(t => t.CardId is int id ? State.GetCard(id).ZoneChangeCount : 0).ToList(),
                LegalTargets = announcement.Targets,
                SourceSnapshot = kind == StackItemKind.Ability ? new CardSnapshot(announcement.Card) : null
            };

        private string DescribeTargets(StackItem item) => DescribeTargets(item.Targets);

        private string DescribeTargets(IEnumerable<GameTarget> targets)
        {
            var names = targets.Where(t => !t.IsNone).Select(t => DeclareAttackers.NameOf(State, t)).ToList();
            return names.Count == 0 ? "" : " targeting " + string.Join(" and ", names);
        }

        // ---------------------------------------------------------------- Choices on the way to the stack

        private static ChoiceOption CreateCancel() => new ChoiceOption("Cancel") { IsCancel = true };

        /// <summary>
        /// Modes, X, targets, Phyrexian mana, and what to sacrifice or discard, in this order. Choices that came
        /// along with the action are taken as they are.
        /// </summary>
        /// <param name="a">Gets the choices.</param>
        /// <param name="modes">Empty to ask.</param>
        /// <param name="x">Null to ask.</param>
        /// <param name="targets">Empty to ask.</param>
        /// <param name="phyrexianPaidWithLife">Null to ask.</param>
        /// <param name="canCancel">False for triggered abilities, which cannot be taken back.</param>
        /// <param name="outcome">Not successful when the player cancels or there is no legal choice.</param>
        private IEnumerable<ChoiceRequest> MakeChoices(Announcement a, IReadOnlyList<int> modes, int? x, IReadOnlyList<GameTarget> targets,
            int? phyrexianPaidWithLife, bool canCancel, Outcome outcome)
        {
            var name = a.Face?.Name ?? a.Card.Name;
            ChoiceRequest Request(ChoiceType type, string prompt, IEnumerable<ChoiceOption> options) => new ChoiceRequest(type, a.Player.PlayerId,
                $"{name}: {prompt}", canCancel ? options.Concat(new[] { CreateCancel() }) : options, a.Card.InstanceId) { Outcome = ActionFacts.DescribeOutcome(a) };

            // "Choose X": how many modes there are is known only after X.
            var xComesFirst = a.Ability?.ChoosesXModes == true;
            if (xComesFirst)
            {
                foreach (var request in ChooseX(a, x, Request)) yield return request;
                if (a.IsCancelled) yield break;
            }

            if (a.Ability?.OpponentChoosesModes == true)
            {
                var opponents = State.TurnOrderFrom(a.Player.PlayerId).Where(p => p != a.Player).ToList();
                if (opponents.Count == 0) yield break;
                a.Context.ModeChooserId = opponents[0].PlayerId;
                if (opponents.Count > 1)
                {
                    var who = Request(ChoiceType.Player, "which opponent chooses what it does?", opponents.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)));
                    yield return who;
                    if (who.Answer.IsCancel) yield break;
                    a.Context.ModeChooserId = who.Value;
                }
                // What the caster would have chosen does not matter.
                (modes, targets) = (Array.Empty<int>(), Array.Empty<GameTarget>());
            }

            var impliedModes = ActionRules.GetImpliedModes(a.Ability, modes);
            a.Modes = impliedModes ?? new List<int>();
            while (impliedModes == null && a.Modes.Count < a.Ability.GetMaximumModes(a.Context))
            {
                var options = a.GetPossibleModes().Where(m => a.Ability.MayRepeatModes || !a.Modes.Contains(m)).Select(m => new ChoiceOption(a.Ability.Modes[m].Text, value: m) { Mode = a.Ability.Modes[m] }).ToList();
                if (options.Count == 0) break;
                if (a.Ability.ChoosesAtRandom && a.Ability.ChoosesItselfIf?.IsMet(a.Context) != true)
                {
                    a.Modes.Add(options[State.Random.Next(options.Count)].Value);
                    WriteLog($"{name}: {a.Ability.Modes[a.Modes[a.Modes.Count - 1]].Text}");
                    continue;
                }
                if (a.Modes.Count >= a.Ability.GetMinimumModes(a.Context) || (a.Modes.Count == 0 && a.Ability.MayChooseNoMode)) options.Add(new ChoiceOption("No more modes", value: -1));
                var number = a.Ability.GetMinimumModes(a.Context) > 1 ? $" ({a.Modes.Count + 1} of {a.Ability.GetMinimumModes(a.Context)})" : "";
                // Somebody else cannot take back what this player has begun.
                var ask = a.Context.ModeChooserId is int chooserId ? new ChoiceRequest(ChoiceType.Mode, chooserId, $"{name}: choose what it does. \"You\" is {a.Player.Name}.", options, a.Card.InstanceId)
                    : Request(ChoiceType.Mode, $"choose what it does{number}.", options);
                (ask.Outcome, ask.Closed) = (null, ActionFacts.FindClosedModes(a));
                yield return ask;
                if (ask.Answer.IsCancel) yield break;
                if (ask.Value < 0) break;
                a.Modes.Add(ask.Value);
                if (a.Ability.OnlyNewModesForGood) a.Card.Exhaust((a.Ability.LimitKey, ask.Value));
                else if (a.Ability.OnlyNewModes) a.Card.UseOncePerTurn((a.Ability.LimitKey, ask.Value));
            }
            if (a.Ability != null && a.Modes.Count < a.Ability.GetMinimumModes(a.Context)) yield break;
            a.Modes.Sort(); // They happen in the order in which they are printed.
            a.Costs = a.Costs.Concat(a.GetEscalateCosts(a.Modes.Count)).ToList();

            if (!xComesFirst)
            {
                foreach (var request in ChooseX(a, x, Request)) yield return request;
                if (a.IsCancelled) yield break;
            }

            foreach (var part in a.Option?.Repeated ?? Enumerable.Empty<CastingOption>())
            {
                var times = a.GetPossibleTimes(part).ToList();
                if (times.Count > 0) a.SetTimes(part, times[0]);
                if (times.Count > 1)
                {
                    var ask = Request(ChoiceType.X, $"how many times do you {(part.Extra.Text[0] == '{' ? "pay " : "")}{part.Extra.Text}?", times.Select(n => new ChoiceOption(Wording.Count(n, "time"), value: n)));
                    yield return ask;
                    if (ask.Answer.IsCancel) yield break;
                    a.SetTimes(part, ask.Value);
                }
            }

            // How much damage there is to divide depends on the Equipment, so that is chosen before the targets.
            var paysFirst = a.Costs.Any(c => c.UnattachesEquipment);
            if (paysFirst)
            {
                var picked = new Outcome();
                foreach (var request in ChooseCostCards(a, canCancel, picked)) yield return request;
                if (!picked.IsSuccess) yield break;
                a.Context.Pay(a.CostCards.Select(p => (p.Kind, new CardSnapshot(State.GetCard(p.CardId)))));
            }

            // What somebody else chooses cannot come along with the action.
            if (a.TargetSpecs.Any(s => s.ChosenBy != null)) targets = Array.Empty<GameTarget>();
            a.Targets = targets.Count == 0 ? new List<GameTarget>() : Targeting.FillUp(a.TargetSpecs, targets, a.Context);
            var specs = targets.Count > 0 ? Array.Empty<TargetSpec>() : a.TargetSpecs;
            // Nobody is asked for the first targets when one of the others cannot be chosen.
            if (specs.Any(s => s.IsRequired != null) && !Targeting.CanChooseAll(specs, a.Context)) yield break;
            while (a.Targets.Count < specs.Count)
            {
                // "Any number of" and "X" targets have a specification for each of them.
                var spec = specs[a.Targets.Count];
                if (spec.IsLeftOut(a.Context) || (spec.IsOptional && spec.IsDistinct && a.Targets.Count > 0 && a.Targets[a.Targets.Count - 1].IsNone && specs[a.Targets.Count - 1].Cards == spec.Cards))
                {
                    a.Targets.Add(GameTarget.None);
                    continue;
                }
                var legal = Targeting.GetLegalTargets(spec, a.Context, a.Targets).Where(t => Targeting.CanChooseRest(specs, a.Targets.Append(t).ToList(), a.Context)).ToList();
                var chooserId = a.Player.PlayerId;
                if (spec.ChosenBy != null)
                {
                    bool IsForThem(int id, GameTarget target) => !spec.OnlyOwnOfChooser || (target.CardId is int cardId && State.GetCard(cardId).ControllerId == id);
                    var choosers = spec.ChosenBy(a.Context, a.Targets).Where(id => !State.GetPlayer(id).HasLost && legal.Any(t => IsForThem(id, t))).Distinct().ToList();
                    if (choosers.Count == 0) yield break;
                    chooserId = choosers[0];
                    if (choosers.Count > 1)
                    {
                        var who = Request(ChoiceType.Player, $"who chooses {spec.Text}?", choosers.Select(id => new ChoiceOption(State.GetPlayer(id).Name, value: id)));
                        yield return who;
                        if (who.Answer.IsCancel) yield break;
                        chooserId = who.Value;
                    }
                    legal.RemoveAll(t => !IsForThem(chooserId, t));
                }
                var options = legal.Select(CreateTargetOption).ToList();
                // Strive: nobody is asked for a target that could not be paid for.
                if (a.CostsByNumber && options.Count > 0 && (a.Face?.Behavior.Strive == null || a.Targets.Any(t => !t.IsNone)))
                {
                    a.Targets.Add(options[0].Target);
                    if (!a.GetPhyrexianChoices(a.X).Any()) options.Clear();
                    a.Targets.RemoveAt(a.Targets.Count - 1);
                }
                if (options.Count == 0 && (!spec.IsOptional || spec.IsRequired?.Invoke(a.Context) == true || (spec.NeedsX > 0 && !spec.CanStop))) yield break;
                if (options.Count == 0)
                {
                    a.Targets.Add(GameTarget.None);
                    continue;
                }
                if (spec.IsAtRandom)
                {
                    a.Targets.Add(options[State.Random.Next(options.Count)].Target);
                    WriteLog($"{name} targets {State.NameOf(a.Targets[a.Targets.Count - 1])} at random.");
                    continue;
                }
                options.AddRange(OfferAll(a, specs, options).ToList());
                if (spec.IsOptional && !spec.IsNeededIfPossible && (spec.NeedsX == 0 || spec.CanStop) && a.CanStopAddingTargets()) options.Add(new ChoiceOption("No target"));
                // Somebody else cannot take back what this player has begun.
                var ask = chooserId == a.Player.PlayerId ? Request(ChoiceType.Target, $"choose {spec.Describe(a.Context)}.", options)
                    : new ChoiceRequest(ChoiceType.Target, chooserId, $"{name}: choose {spec.Describe(a.Context)}.", options, a.Card.InstanceId);
                yield return ask;
                if (ask.Answer.IsCancel) yield break;
                a.Targets.AddRange(ask.Answer.AllTargets ?? new[] { ask.Answer.Target });
            }

            // 601.2d: how it is divided is announced now, and not decided when it happens.
            foreach (var group in a.TargetSpecs.Select((spec, i) => (spec.Division, Index: i)).Where(s => s.Division != null && s.Index < a.Targets.Count && !a.Targets[s.Index].IsNone).GroupBy(s => s.Division).ToList())
            {
                if (a.Shares.Length == 0) a.Shares = new int[a.Targets.Count];
                var sharing = group.Select(s => s.Index).ToList();
                var left = group.Key.Total.Evaluate(a.Context);
                // Some numbers are only known later. Then it is divided when it happens.
                if (left < sharing.Count) continue;
                for (var n = 0; n < sharing.Count; n++)
                {
                    var most = left - (sharing.Count - 1 - n);
                    var share = most;
                    if (n < sharing.Count - 1 && most > 1)
                    {
                        var target = a.Targets[sharing[n]];
                        var ask = new ChoiceRequest(ChoiceType.Division, a.Player.PlayerId, $"{name}: how much of the {left} {group.Key.What} for {State.NameOf(target)}?",
                            Enumerable.Range(1, most).Select(value => new ChoiceOption($"{value} for {State.NameOf(target)}", value: value)).Concat(canCancel ? new[] { CreateCancel() } : Array.Empty<ChoiceOption>()), target.CardId);
                        yield return ask;
                        if (ask.Answer.IsCancel) yield break;
                        share = ask.Value;
                    }
                    a.Shares[sharing[n]] = n < sharing.Count - 1 ? Math.Min(share, most) : left;
                    left -= a.Shares[sharing[n]];
                }
            }

            if (a.Face != null)
            {
                var price = a.Targets.Where(t => t.CardId != null).Select(t => t.CardId.Value).Distinct().Sum(id => Targeting.GetPrice(State.GetCard(id), a.Context));
                if (price > 0) a.Costs = a.Costs.Concat(new[] { new Cost { Life = price } }).ToList();
                if (!a.Player.CanPayLife(price)) yield break;
            }

            var lifeChoices = a.GetPhyrexianChoices(a.X).ToList();
            a.PhyrexianPaidWithLife = phyrexianPaidWithLife ?? lifeChoices.FirstOrDefault();
            if (phyrexianPaidWithLife == null && lifeChoices.Count > 1)
            {
                var ask = Request(ChoiceType.PhyrexianPayment, "how do you want to pay for the Phyrexian mana?", lifeChoices.Select(n =>
                    new ChoiceOption(n == 0 ? "Pay all of it with mana" : $"Pay {n * ManaCost.LifePerPhyrexianSymbol} life for {Wording.Count(n, "symbol")}", value: n)));
                yield return ask;
                if (ask.Answer.IsCancel) yield break;
                a.PhyrexianPaidWithLife = ask.Value;
            }

            if (paysFirst)
            {
                outcome.IsSuccess = true;
                yield break;
            }
            foreach (var request in ChooseCostCards(a, canCancel, outcome)) yield return request;
        }

        /// <param name="a">Gets X, or <see cref="Announcement.IsCancelled"/> when the player cancels or no X is possible.</param>
        /// <param name="x">Null to ask.</param>
        /// <param name="request">Makes a question about this spell or ability.</param>
        private static IEnumerable<ChoiceRequest> ChooseX(Announcement a, int? x, Func<ChoiceType, string, IEnumerable<ChoiceOption>, ChoiceRequest> request)
        {
            if (x != null)
            {
                a.X = x.Value;
                yield break;
            }
            if (!a.HasX) yield break;
            var possible = a.GetPossibleX().ToList();
            a.IsCancelled = possible.Count == 0;
            if (a.IsCancelled) yield break;
            // Nobody chooses an X that the ability explains itself.
            if (a.OnlyX != null)
            {
                a.X = possible[0];
                yield break;
            }
            var ask = request(ChoiceType.X, "choose X.", possible.Select(n => new ChoiceOption($"X = {n}{(a.NeedsAssistance(n) ? " (with help)" : "")}", value: n)));
            yield return ask;
            a.IsCancelled = ask.Answer.IsCancel;
            if (!a.IsCancelled) a.X = ask.Value;
        }

        /// <summary>
        /// For "any number of target permanents you control": all of them at once, because nobody wants to choose thirty of them one by
        /// one. It is left out where it matters how many there are, or which ones go together.
        /// </summary>
        private IEnumerable<ChoiceOption> OfferAll(Announcement a, IReadOnlyList<TargetSpec> specs, IReadOnlyList<ChoiceOption> options)
        {
            var spec = specs[a.Targets.Count];
            var isFree = spec.IsOptional && spec.CanStop && spec.IsDistinct && spec.NeedsX == 0 && spec.Division == null && spec.Total == null && !spec.HasToFit && !spec.HasOwnName && !spec.SharesToughness && !a.CostsByTargets;
            var open = specs.Skip(a.Targets.Count).TakeWhile(s => s.Cards == spec.Cards && s.CanStop).Count();
            if (!isFree || options.Count < 3 || open < options.Count) yield break;
            var targets = options.Select(o => o.Target).ToList();
            var yours = targets.Where(t => t.CardId is int id && State.GetCard(id) is CardInstance card && (card.Zone == ZoneType.Battlefield ? card.ControllerId : card.OwnerId) == a.Player.PlayerId).ToList();
            if (yours.Count > 1 && yours.Count < targets.Count) yield return new ChoiceOption($"All of yours ({yours.Count})") { AllTargets = yours };
            yield return new ChoiceOption($"All of them ({targets.Count})") { AllTargets = targets };
        }

        private ChoiceOption CreateTargetOption(GameTarget target)
        {
            if (target.PlayerId is int playerId) return new ChoiceOption(State.GetPlayer(playerId).Name) { Target = target };
            if (target.AbilityId is int abilityId)
            {
                var item = State.Stack.First(i => i.Id == abilityId);
                return new ChoiceOption($"{item.Describe()} ({State.GetPlayer(item.ControllerId).Name})", item.SourceCardId) { Target = target };
            }
            var card = State.GetCard(target.CardId.Value);
            return new ChoiceOption($"{card.Name} ({State.GetPlayer(card.ControllerId).Name})", card.InstanceId) { Target = target };
        }

        /// <summary>Lets the player pick what to sacrifice, discard and exile. Nothing is paid yet.</summary>
        private IEnumerable<ChoiceRequest> ChooseCostCards(Announcement a, bool canCancel, Outcome outcome)
        {
            foreach (var cost in a.Costs)
            {
                var kinds = Announcement.CostKinds.Select(k => (Kind: k, Verb: VerbOf(k), Count: cost.GetCount(k, a.X)));
                foreach (var kind in kinds.SelectMany(k => Enumerable.Repeat(k, k.Count)))
                {
                    var cards = a.LeaveOutNeeded(kind.Kind, a.GetCostOptions(cost, kind.Kind).ToList());
                    if (cards.Count == 0) yield break;
                    if (cost.IsNamed && (a.WasPicked || a.Ability is ActivatedAbility) && cards.Count == 1)
                    {
                        a.CostCards.Add((kind.Kind, cards[0].InstanceId));
                        continue;
                    }
                    var isBuried = kind.Kind == CostKind.FromExile;
                    var options = cards.Select(c => new ChoiceOption(isBuried ? $"Put {c.Name} into its owner's graveyard" : $"{kind.Verb} {c.Name}", c.InstanceId)).ToList();
                    if (canCancel) options.Add(CreateCancel());
                    var ask = new ChoiceRequest(ChoiceType.Card, a.Player.PlayerId,
                        $"{a.Card.Name}: choose {(isBuried ? "an exiled card to put into its owner's graveyard" : "what to " + kind.Verb.ToLowerInvariant())} as a cost.", options, a.Card.InstanceId);
                    yield return ask;
                    if (ask.Answer.IsCancel) yield break;
                    a.CostCards.Add((kind.Kind, ask.CardId.Value));
                }
            }
            foreach (var cost in a.Costs.Where(c => c.SharesCreatureType))
            {
                var ask = ChooseCreatureType.CreateRequest(State, a.Player.PlayerId, a.Card, a.Card.Name, a.FindSharedTypes(cost).ToList());
                yield return ask;
                a.ChosenType = ask.Answer.Label;
                WriteLog($"{a.Player.Name} chooses {a.ChosenType} for {a.Card.Name}.");
            }
            foreach (var cost in a.Costs.Where(c => c.TapPower > 0))
            {
                for (var power = 0; ;)
                {
                    // More creatures than necessary may be tapped, too (702.122a). That is only asked about where something looks at it.
                    var isEnough = power >= cost.TapPower;
                    var crew = a.FindCrew(isEnough).ToList();
                    if (isEnough && (crew.Count == 0 || !a.MattersWhoElseTaps(crew))) break;
                    if (crew.Count == 0) yield break;
                    var options = crew.Select(c => new ChoiceOption($"Tap {c.Name} ({a.GetCrewPower(c)} power)", c.InstanceId)).ToList();
                    if (isEnough) options.Insert(0, new ChoiceOption("That is enough"));
                    if (canCancel) options.Add(CreateCancel());
                    var isCrew = a.Face == null;
                    var prompt = isEnough ? $"{(isCrew ? "who else crews it" : "more creatures to tap")} (there is enough power)" : $"{(isCrew ? "who crews it" : "creatures to tap")} ({cost.TapPower - power} more power needed)";
                    var ask = new ChoiceRequest(ChoiceType.Card, a.Player.PlayerId, $"{a.Card.Name}: choose {prompt}.", options, a.Card.InstanceId);
                    yield return ask;
                    if (ask.Answer.IsCancel) yield break;
                    if (ask.CardId == null) break;
                    a.CostCards.Add((CostKind.Tap, ask.CardId.Value));
                    power += a.GetCrewPower(State.GetCard(ask.CardId.Value));
                }
            }
            foreach (var cost in a.Costs.Where(c => c.Craft != null))
            {
                foreach (var request in ChooseMaterials(a, cost.Craft, canCancel)) yield return request;
                if (!a.HasMaterials) yield break;
            }
            foreach (var cost in a.Costs.Where(c => c.Gathering != null))
            {
                foreach (var request in Gather(a, cost, canCancel)) yield return request;
                if (!a.HasGathered) yield break;
            }
            foreach (var cost in a.Costs.Where(c => c.TakesCountersFrom != null))
            {
                for (var left = cost.TakesCounterX ? a.X : cost.TakesCounterCount; left > 0; left--)
                {
                    var counters = a.FindCostCounters(cost).ToList();
                    if (counters.Count == 0) yield break;
                    var options = counters.Select((n, i) => new ChoiceOption($"Remove {Wording.AddArticle(n.Type)} counter from {n.Card.Name}", n.Card.InstanceId, i)).ToList();
                    if (canCancel) options.Add(CreateCancel());
                    var ask = new ChoiceRequest(ChoiceType.Card, a.Player.PlayerId, $"{a.Card.Name}: choose a counter to remove ({left} to go).", options, a.Card.InstanceId);
                    yield return ask;
                    if (ask.Answer.IsCancel) yield break;
                    a.CostCounters.Add((counters[ask.Value].Card.InstanceId, counters[ask.Value].Type));
                }
            }
            foreach (var cost in a.Costs.Where(c => c.Evidence > 0))
            {
                for (var total = 0; total < cost.Evidence;)
                {
                    var evidence = a.FindEvidence().ToList();
                    if (evidence.Count == 0) yield break;
                    var options = evidence.Select(c => new ChoiceOption($"Exile {c.Name} (mana value {c.ManaValue})", c.InstanceId)).ToList();
                    if (canCancel) options.Add(CreateCancel());
                    var ask = new ChoiceRequest(ChoiceType.Card, a.Player.PlayerId, $"{a.Card.Name}: choose evidence to exile ({cost.Evidence - total} more mana value needed).", options, a.Card.InstanceId);
                    yield return ask;
                    if (ask.Answer.IsCancel) yield break;
                    a.CostCards.Add((CostKind.ExileFromGraveyard, ask.CardId.Value));
                    total += State.GetCard(ask.CardId.Value).ManaValue;
                }
            }
            // Whoever makes the mana by hand or asks another player for some of it decides about that later, because it is a part of paying (601.2h).
            if (!a.IsByHand && a.Assistants.Count == 0) foreach (var request in ChooseHelp(a, canCancel)) yield return request;
            outcome.IsSuccess = !a.IsCancelled && (a.ChosenHelpers == null || a.CanPayNow);
        }

        /// <summary>Asks for one card after the other until it is enough and the player wants no more.</summary>
        private IEnumerable<ChoiceRequest> Gather(Announcement a, Cost cost, bool canCancel)
        {
            var (gathering, chosen, verb) = (cost.Gathering, new List<CardInstance>(), VerbOf(cost.Gathering.Kind));
            a.HasGathered = false;
            while (true)
            {
                var cards = a.LeaveOutNeeded(gathering.Kind, gathering.FindNext(chosen, a.FindToGather(cost).ToList(), a.Context));
                var isEnough = gathering.IsEnough(chosen, a.Context);
                if (cards.Count == 0)
                {
                    a.HasGathered = isEnough;
                    yield break;
                }
                var options = cards.Select(c => new ChoiceOption($"{verb} {c.Name}", c.InstanceId)).ToList();
                if (isEnough) options.Insert(0, new ChoiceOption(chosen.Count == 0 ? "Nothing" : "That is enough"));
                if (canCancel) options.Add(CreateCancel());
                var ask = new ChoiceRequest(ChoiceType.Card, a.Player.PlayerId, $"{a.Card.Name}: choose what to {verb.ToLowerInvariant()} ({gathering.Text}{(chosen.Count > 0 ? $", {chosen.Count} so far" : "")}).", options, a.Card.InstanceId);
                yield return ask;
                if (ask.Answer.IsCancel) yield break;
                if (ask.CardId == null)
                {
                    a.HasGathered = true;
                    yield break;
                }
                chosen.Add(State.GetCard(ask.CardId.Value));
                a.CostCards.Add((gathering.Kind, ask.CardId.Value));
            }
        }

        // ---------------------------------------------------------------- Payment

        /// <summary>The creatures that were tapped for the convoke of the spell that is being paid for.</summary>
        private readonly List<(CardInstance Card, int ZoneChangeCount)> _convoked = new List<(CardInstance, int)>();

        /// <summary>All cards exiled for one delve are exiled at the same moment.</summary>
        private object _payment;

        /// <summary>Uses mana abilities for what the pool is missing, if the player wanted that.</summary>
        private IEnumerable<ChoiceRequest> TapForCost(PlayerState player, Announcement announcement)
        {
            _convoked.Clear();
            _payment = new object();
            for (var taps = announcement.PlanPayment(); taps.Count > 0;)
            {
                foreach (var (card, option) in taps)
                {
                    // A sacrifice before it can have changed that.
                    if (option.Help == null && ActionRules.GetManaError(State, player, card, option, ignoresMana: true) != null) continue;
                    foreach (var request in UseManaAbility(player, card, option, announcement.Begun)) yield return request;
                }
                taps = announcement.FindPayment() == null ? announcement.PlanPayment() : Array.Empty<(CardInstance, ManaOption)>();
            }
        }

        private static string VerbOf(CostKind kind)
        {
            switch (kind)
            {
                case CostKind.Sacrifice: return "Sacrifice";
                case CostKind.Discard: return "Discard";
                case CostKind.Tap: return "Tap";
                case CostKind.ReturnToHand: return "Return";
                case CostKind.Untap: return "Untap";
                case CostKind.Blight: return "Blight";
                case CostKind.Reveal: return "Reveal";
                case CostKind.Unattach: return "Unattach";
                case CostKind.ToLibrary: return "Put on top";
                default: return "Exile";
            }
        }

        /// <summary>
        /// Lets the player decide what to exile for delve and what to tap for convoke and improvise. Only as much as the
        /// cost really takes is used in the end.
        /// </summary>
        private IEnumerable<ChoiceRequest> ChooseHelp(Announcement a, bool canCancel)
        {
            if ((a.Face == null && !a.Costs.Any(c => c.IsWaterbend)) || a.Mana == null) yield break;
            var (delve, others) = (a.FindDelveCards(), a.FindTapHelpers());
            if (delve.Count + others.Count == 0) yield break;
            ChoiceRequest Request(ChoiceType type, string prompt, IEnumerable<ChoiceOption> options) => new ChoiceRequest(type, a.Player.PlayerId,
                $"{a.Face?.Name ?? a.Card.Name}: {prompt}", canCancel ? options.Concat(new[] { CreateCancel() }) : options, a.Card.InstanceId);

            var chosen = new List<CardInstance>();
            var maximum = Math.Min(delve.Count, a.GenericMana);
            if (maximum > 0)
            {
                bool IsEnough(int count)
                {
                    a.ChosenHelpers = delve.Take(count).Concat(others).ToList();
                    return a.CanPayNow;
                }
                var counts = Enumerable.Range(0, maximum + 1).Where(IsEnough).ToList();
                var count = counts.DefaultIfEmpty(maximum).First();
                if (counts.Count > 1)
                {
                    var ask = Request(ChoiceType.X, "how many cards do you exile from your graveyard for delve?", counts.Select(n => new ChoiceOption(n.ToString(), value: n)));
                    yield return ask;
                    if (ask.Answer.IsCancel)
                    {
                        a.ChosenHelpers = new List<CardInstance>();
                        a.IsCancelled = true;
                        yield break;
                    }
                    count = ask.Value;
                }
                if (count == delve.Count) chosen.AddRange(delve);
                while (chosen.Count < count)
                {
                    var ask = Request(ChoiceType.Card, $"choose what to exile ({count - chosen.Count} to go).", delve.Except(chosen).Select(c => new ChoiceOption("Exile " + c.Name, c.InstanceId)));
                    yield return ask;
                    if (ask.Answer.IsCancel)
                    {
                        a.IsCancelled = true;
                        yield break;
                    }
                    chosen.Add(State.GetCard(ask.CardId.Value));
                }
            }

            var most = chosen.Count + Math.Min(a.GenericMana + a.Mana.Symbols.Count, a.FindMostTapHelpers(a.X) ?? int.MaxValue);
            a.ChosenHelpers = chosen;
            while (chosen.Count < most)
            {
                var isEnough = a.CanPayNow;
                var options = others.Except(chosen).Select(c => new ChoiceOption("Tap " + c.Name, c.InstanceId)).ToList();
                if (options.Count == 0) yield break;
                if (isEnough) options.Insert(0, new ChoiceOption("Tap nothing more"));
                var ask = Request(ChoiceType.Card, "choose what to tap to help pay for it.", options);
                yield return ask;
                if (ask.Answer.IsCancel)
                {
                    a.IsCancelled = true;
                    yield break;
                }
                if (ask.CardId == null) yield break;
                chosen.Add(State.GetCard(ask.CardId.Value));
            }
        }

        /// <summary>Pays everything except mana.</summary>
        /// <param name="a">What is paid for.</param>
        /// <param name="item">Remembers what was used, for "the sacrificed creature". Null for payments while something resolves.</param>
        /// <param name="outcome">Remembers the same for such payments.</param>
        private void PayCosts(Announcement a, StackItem item = null, Outcome outcome = null) => DoAs(a.Player.PlayerId, () => PayAll(a, item, outcome));

        private void PayAll(Announcement a, StackItem item, Outcome outcome)
        {
            NoteCosts(a, item, outcome);
            PayNoted(a);
        }

        /// <summary>Finds everything that is paid with, and remembers how it was before that.</summary>
        private void NoteCosts(Announcement a, StackItem item, Outcome outcome)
        {
            if (a.Costs.Any(c => c.SacrificesSource)) a.CostCards.Add((CostKind.Sacrifice, a.Card.InstanceId));
            if (a.Costs.Any(c => c.DiscardsSource)) a.CostCards.Add((CostKind.Discard, a.Card.InstanceId));
            if (a.Costs.Any(c => c.DiscardsHand)) a.CostCards.AddRange(a.Player.Hand.Where(c => c != a.Card).Select(c => (CostKind.Discard, c.InstanceId)));
            a.CostCards.AddRange(a.Costs.Where(c => c.UsesGiver != null).Select(c => (c.GiverKind, a.FindGiver(c).InstanceId)));
            var paid = a.CostCards.Select(c => (c.Kind, new CardSnapshot(State.GetCard(c.CardId)))).ToList();
            if (item != null) item.PaidCards = paid;
            if (outcome != null) outcome.PaidCards = paid;
        }

        private void PayNoted(Announcement a)
        {
            var life = a.PhyrexianPaidWithLife * ManaCost.LifePerPhyrexianSymbol + a.Costs.Sum(c => a.GetLife(c, a.X));
            List<CardInstance> CardsFor(CostKind kind) => a.CostCards.Where(c => c.Kind == kind).Select(c => State.GetCard(c.CardId)).ToList();

            foreach (var cost in a.Costs)
            {
                if (cost.TapsSource) SetTapped(a.Card, true);
                if (cost.UntapsSource) SetTapped(a.Card, false);
                if (cost.ExertsSource) ((IGameEffects)this).Exert(a.Card.InstanceId, a.Player.PlayerId);
                if (cost.UnattachesSource) ((IGameEffects)this).Unattach(a.Card.InstanceId);
                if (cost.IsLoyalty) PutCounters(a.Card, CounterType.Loyalty, (cost.IsLoyaltyX ? -a.X : cost.Loyalty.Value) + ActionRules.FindMoreLoyalty(State, a.Player), a.Player.PlayerId);
                if (cost.RemovesCounterType != null) ChangeCounters(a.Card, cost.RemovesCounterType, cost.RemovesCounterX ? -a.X : -cost.RemovesCounterCount);
                if (cost.AddsCounterType != null) PutCounters(a.Card, cost.AddsCounterType, cost.AddsCounterCount, a.Player.PlayerId);
            }
            _tapping = a;
            foreach (var card in CardsFor(CostKind.Tap)) SetTapped(card, true);
            _tapping = null;
            foreach (var card in CardsFor(CostKind.Untap)) SetTapped(card, false);
            foreach (var card in CardsFor(CostKind.Unattach)) ((IGameEffects)this).Unattach(card.InstanceId);
            var toLibrary = CardsFor(CostKind.ToLibrary);
            if (toLibrary.Count > 0) MoveTogether(toLibrary, ZoneType.Library);
            foreach (var counter in a.CostCounters.GroupBy(c => c)) ChangeCounters(State.GetCard(counter.Key.CardId), counter.Key.Type, -counter.Count());
            foreach (var card in CardsFor(CostKind.Blight)) PutCounters(card, CounterType.MinusOneMinusOne, a.Costs.Max(c => c.IsBlightX ? a.X : c.Blight), a.Player.PlayerId);
            foreach (var cost in a.Costs.Where(c => c.MillCount > 0)) MillCards(a.Player.Library.Take(((IGameEffects)this).FindMillCount(a.Player.PlayerId, cost.MillCount)).ToList());
            foreach (var cost in a.Costs.Where(c => c.Energy > 0 || c.IsEnergyX)) a.Player.ChangeCounters(CounterType.Energy, -(cost.IsEnergyX ? a.X : cost.Energy));
            PayLife(a.Player, life);
            foreach (var cost in a.Costs.Where(c => c.Poison > 0)) AddPoison(a.Player, cost.Poison);
            DiscardCards(a.Player, CardsFor(CostKind.Discard), isCost: true);
            var exiled = CardsFor(CostKind.Exile).Concat(CardsFor(CostKind.ExileFromGraveyard)).Concat(CardsFor(CostKind.ExilePermanent)).ToList();
            if (a.Costs.Any(c => c.ExilesSource)) exiled.Add(a.Card);
            if (exiled.Count > 0)
            {
                WriteLog($"{a.Player.Name} exiles {string.Join(", ", exiled.Select(c => c.Name))}.");
                MoveTogether(exiled, ZoneType.Exile);
            }
            var buried = CardsFor(CostKind.FromExile);
            if (buried.Count > 0)
            {
                WriteLog($"{a.Player.Name} puts {string.Join(", ", buried.Select(c => c.Name))} from exile into {(buried.Count == 1 ? "its owner's graveyard" : "their owners' graveyards")}.");
                MoveTogether(buried, ZoneType.Graveyard);
            }
            foreach (var card in CardsFor(CostKind.Reveal)) WriteLog($"{a.Player.Name} {(card.Zone == ZoneType.Hand ? "reveals" : "beholds")} {card.Name}.");
            var returned = CardsFor(CostKind.ReturnToHand);
            if (a.Costs.Any(c => c.ReturnsSource)) returned.Add(a.Card);
            if (returned.Count > 0)
            {
                WriteLog($"{a.Player.Name} returns {string.Join(", ", returned.Select(c => c.Name))}.");
                MoveTogether(returned, ZoneType.Hand);
            }
            if (a.Costs.Any(c => c.PutsSourceOnBottom))
            {
                WriteLog($"{a.Player.Name} puts {a.Card.Name} on the bottom of its owner's library.");
                MoveCard(a.Card, ZoneType.Library, toBottom: true);
            }
            foreach (var given in a.Costs.Where(c => c.Gives != null).Select(c => c.Gives.Value)) ((IGameEffects)this).ChangeLife(given.Player.PlayerId, given.Life);
            var sacrificed = CardsFor(CostKind.Sacrifice);
            if (sacrificed.Count > 0) SacrificeCards(sacrificed);
            // However it was paid (701.67c).
            foreach (var _ in a.Costs.Where(c => c.IsWaterbend)) Trigger(new TriggerEvent(TriggerType.Bends) { PlayerId = a.Player.PlayerId, Element = "water" });
        }

        /// <summary>The player can tap permanents one by one, or pay right away and leave the tapping to the game.</summary>
        public IEnumerable<ChoiceRequest> Pay(int playerId, Cost cost, string question, CardInstance source, Outcome outcome)
        {
            var player = State.GetPlayer(playerId);
            if (IsKeptFromDiscarding(player, cost)) yield break;
            Announcement Find() => Announcement.ForPayment(State, player, source, cost, tapsForMana: true, taken: outcome.Chosen);
            if (!outcome.IsAgreed)
            {
                var (agreed, isAsked) = (new Outcome(), false);
                foreach (var request in AskToPay(Find, $"{source.Name}: {question}", Wording.DescribePayment(cost.Text), new ChoiceOption("Don't pay"), agreed))
                {
                    isAsked = true;
                    yield return request;
                }
                if (!agreed.IsSuccess)
                {
                    if (outcome.IsHeld && isAsked) WriteLog($"{player.Name} will not pay for {source.Name}.");
                    yield break;
                }
            }
            var payment = Find();
            if (player.HasLost || !payment.CanBePaid(tapsForMana: true)) yield break;

            foreach (var request in ChooseCostCards(payment, false, outcome)) yield return request;
            if (!outcome.IsSuccess) yield break;
            foreach (var request in TapForCost(player, payment)) yield return request;
            var mana = payment.FindPayment();
            outcome.IsSuccess = mana != null;
            if (mana == null) yield break;
            SpendMana(player, mana);
            if (outcome.IsHeld)
            {
                outcome.Held = payment;
                outcome.Chosen.AddRange(payment.CostCards.Select(c => c.CardId));
                WriteLog($"{player.Name} will {DescribeHeld(payment, question)} for {source.Name}.");
                yield break;
            }
            PayCosts(payment, outcome: outcome);
            WriteLog($"{player.Name} pays {(char.IsLetter(cost.Text[0]) ? "the cost" : cost.Text)} for {source.Name}.");
            if (State.IsMoveOpen) yield return null;
        }

        /// <summary>Who decides later knows what was chosen before, but not which card in a hand (101.4b).</summary>
        private string DescribeHeld(Announcement payment, string question)
        {
            var cards = payment.CostCards.Select(c => (c.Kind, Card: State.GetCard(c.CardId))).ToList();
            if (cards.Count > 0 && cards.All(c => c.Card.Zone != ZoneType.Hand && c.Kind == cards[0].Kind)) return $"{VerbOf(cards[0].Kind).ToLowerInvariant()} {string.Join(" and ", cards.Select(c => c.Card.Name))}";
            return question.Substring(0, 1).ToLowerInvariant() + question.Substring(1).Split('?')[0].Replace("your ", "their ");
        }

        public IEnumerable<ChoiceRequest> Pay(int playerId, IReadOnlyList<(string Text, Cost Cost)> ways, string note, string refusal, CardInstance source, Outcome outcome)
        {
            var possible = ways.Where(w => CouldPay(playerId, w.Cost, source, outcome.Chosen)).ToList();
            if (possible.Count == 0) yield break;
            var (question, cost) = ($"{possible[0].Text}?{note}", possible[0].Cost);
            if (ways.Count > 1)
            {
                var ask = new ChoiceRequest(ChoiceType.Mode, playerId, $"{source.Name}: choose one{note}.", possible.Select((w, i) => new ChoiceOption(w.Text, value: i + 1)).Append(new ChoiceOption(refusal)), source.InstanceId);
                yield return ask;
                if (ask.Value == 0)
                {
                    if (outcome.IsHeld) WriteLog($"{State.GetPlayer(playerId).Name} will not pay for {source.Name}.");
                    yield break;
                }
                (question, cost) = ($"{possible[ask.Value - 1].Text}?{note}", possible[ask.Value - 1].Cost);
                // Only mana needs another question, because it may have to be made first.
                outcome.IsAgreed = cost.Mana == null;
            }
            foreach (var request in Pay(playerId, cost, question, source, outcome)) yield return request;
        }

        void IGameEffects.PayTogether(IReadOnlyCollection<Outcome> payments)
        {
            var held = payments.Where(p => p.Held != null).ToList();
            foreach (var payment in held) NoteCosts(payment.Held, null, payment);
            List<CardInstance> TakeOut(IEnumerable<Outcome> from, CostKind kind)
            {
                var cards = new List<CardInstance>();
                foreach (var payment in from.Select(p => p.Held))
                {
                    cards.AddRange(payment.CostCards.Where(c => c.Kind == kind).Select(c => State.GetCard(c.CardId)));
                    payment.CostCards.RemoveAll(c => c.Kind == kind);
                }
                return cards;
            }
            // What leaves the battlefield leaves together, whoever controls it, and does not see the discards any more (603.10).
            var sacrificed = TakeOut(held, CostKind.Sacrifice);
            if (sacrificed.Count > 0) SacrificeCards(sacrificed);
            foreach (var paid in held.GroupBy(p => p.Held.Player).ToList())
            {
                var discarded = TakeOut(paid, CostKind.Discard);
                DoAs(paid.Key.PlayerId, () =>
                {
                    foreach (var payment in paid) PayNoted(payment.Held);
                    if (discarded.Count > 0) DiscardCards(paid.Key, discarded);
                });
            }
        }

        /// <summary>A spell or ability of an opponent asks for a card from the hand that it cannot make the player discard.</summary>
        private bool IsKeptFromDiscarding(PlayerState player, Cost cost) =>
            (cost.DiscardCount > 0 || cost.IsDiscardX || cost.DiscardsHand || cost.DiscardsSource) && State.IsKeptFrom(player, "discard");

        public bool CouldPay(int playerId, Cost cost, CardInstance source) => CouldPay(playerId, cost, source, null);

        private bool CouldPay(int playerId, Cost cost, CardInstance source, IReadOnlyCollection<int> taken)
        {
            var player = State.GetPlayer(playerId);
            if (IsKeptFromDiscarding(player, cost)) return false;
            return Announcement.ForPayment(State, player, source, cost, tapsForMana: true, taken: taken) is var payment && (payment.CanBePaid(tapsForMana: true) || payment.CanBePaid(tapsForMana: true, isByHand: true));
        }
    }
}

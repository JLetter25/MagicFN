using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Several sentences of the newest sets that only mean something together. See OracleParser.NewSetsMore.cs.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] MoreNewSetPassages =
        {
            new Rule(@"(?<exile>exile [^.]+)\. (?<back>Return (?:those cards|that card|it|them) to the battlefield [^.]+)\. If an? (?<what>[a-z]+) enters this way, it enters tapped\.", (p, m) =>
            {
                var exile = p.ParseSentence(m.Groups["exile"].Value);
                var back = exile == null ? null : p.ParseSentence(m.Groups["back"].Value);
                var what = back == null ? null : p.ParsePermanents(m.Groups["what"].Value);
                return what == null ? null : new Sequence(exile, EnterTapped.Create(back, what));
            }),
            // It costs what it always does. The exile is about the whole spell, whatever becomes of it.
            new Rule(@"You may cast (?<what>target [^.]*?cards?(?: with [^.]*?)? from your graveyard(?: with [^.]*?)?)\.(?<exile> If that spell would be put into (?:your|a) graveyard, exile it instead\.)? If you cast a spell this way, (?<then>[^.]+)\.", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["what"].Value);
                var then = cards == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Script(c => MoreNewSetScripts.CastAndThen(c, new CastNow(cards) { IsFree = false, ExilesAfterwards = m.Groups["exile"].Success }, then));
            }),
            // Whoever has the cards chooses what to reveal. X is worked out only once.
            new Rule(@"(?<who>Target (?:player|opponent)) reveals (?<n>#) cards from their hand(?:, where X is (?<x>[^.]+)\.|\.| and) you choose one of (?:them|those cards)\. That player (?<does>exiles it|discards that card)\.(?<rest>.*)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var count = m.Groups["x"].Success ? p.ParseExpression(m.Groups["x"].Value) : p.ParseNumber(m.Groups["n"].Value);
                if (who == null || count == null) return null;
                p._scope.Mention(CardSet.Selected);
                var choose = new Script(c => MoreNewSetScripts.ChooseOfRevealed(c, who, count, m.Groups["does"].Value.StartsWith("exiles", StringComparison.OrdinalIgnoreCase)));
                return p.Then(m, choose);
            }),
            new Rule(@"If an? (?<what>[a-z ]+? card) is exiled this way, you may cast it for as long as you control ~(?<any>, and you may spend mana as though it were mana of any (?:color|type) to cast that spell)?\.", (p, m) =>
                p._isSpell || !(p.ParsePileCards(m.Groups["what"].Value) is CardFilter what) ? null : new AllowPlaying(CardSet.Selected, Duration.Permanent)
                {
                    OnlySpells = true, AsLongAs = StillYours, Spells = what, Spends = FindManaUse(m.Groups["any"].Value)
                }),
            new Rule(@"That player may draw a card\. If they do, they can't attack this turn and you (?<then>[^.]+)\.", (p, m) =>
            {
                var who = p._scope.ThatPlayer;
                var stay = who == null ? null : p.ParseSentence("creatures that player controls can't attack this turn");
                var then = stay == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new OptionalMay("Draw a card? If you do, you can't attack this turn.", new IfYouDo(new DrawCards(who, 1), new Sequence(stay, then))) { Who = who };
            }),
            // The mana value of the card itself, in which X is 0. Creatures and artifacts can help to pay for it like for any waterbending.
            new Rule(@"(?<mills>Target opponent mills [a-z]+ cards)\. Exile up to one (?<what>[^.]+? card) from that player's graveyard\. For as long as you control ~, you may cast the exiled card during your turn by waterbending \{X\} rather than paying its mana cost, where X is its mana value\.", (p, m) =>
            {
                var mills = p.ParseSentence(m.Groups["mills"].Value);
                var (who, what) = (mills == null ? null : p.ParsePlayers("that player"), p.ParsePileCards(m.Groups["what"].Value));
                return who == null || what == null || p._isSpell ? null : new Sequence(mills, new Script(c => MoreNewSetScripts.ChooseFromGraveyardOf(c, who, what, "exile")), new ExilePermanent(CardSet.Selected) { SelectsCards = true },
                    new AllowPlaying(CardSet.Selected, Duration.Permanent)
                    {
                        OnlySpells = true, IsFree = true, Whenever = Condition.YourTurn, AsLongAs = StillYours, ExtraFor = card => new Cost { Mana = ManaCost.Parse($"{{{card.ManaValue}}}"), IsWaterbend = true }
                    });
            }),
            new Rule(@"Mill (?<n>[a-z]+) cards?\. You may put an? (?<what>[^.]+? card) from among them into your hand\. If you don't, (?<else>[^.]+)\.", (p, m) =>
            {
                var (count, what, otherwise) = (WordIn(m, "n"), p.ParsePileCards(m.Groups["what"].Value), p.ParseSentence(m.Groups["else"].Value));
                return count < 1 || what == null || otherwise == null ? null : new Sequence(new Mill(PlayerSet.You, count) { SelectsCards = true }, new Script(c => MoreNewSetScripts.TakeMilled(c, what, otherwise)));
            }),
            new Rule(@"Create a copy of ~\. You may cast the copy\.", (p, m) => new Script(MoreNewSetScripts.CastCopyOfItself)),
            // A card is exiled for one of its colors only. All of them are chosen before any of them moves.
            new Rule(@"(?<reveal>Reveal cards from the top of your library until you reveal X nonland cards, where X is the number of colors among permanents you control)\. For each of those colors, you may exile a card of that color from among the revealed cards\. Then shuffle\. You may cast the exiled cards this turn\.", (p, m) =>
                p.ParseSentence(m.Groups["reveal"].Value) is Effect reveal ? new Sequence(reveal, new Script(MoreNewSetScripts.ExileOneOfEachColor), new AllowPlaying(CardSet.Selected, Duration.EndOfTurn) { OnlySpells = true }) : null),
            new Rule(@"Create a legendary (?<color>white|blue|black|red|green) Aura Curse enchantment token named (?<name>[^.""]+?) attached to (?<who>target opponent|target player|that player)\. The token has enchant player and ""(?<quote>[^""]+)""", (p, m) =>
            {
                var token = Tokens.Curse(m.Groups["name"].Value.Replace("~", p._nameInTokens ?? p._name), ParseColor(m.Groups["color"].Value).Value, "Enchant player\n" + m.Groups["quote"].Value);
                var who = CardCharacteristics.Of(token, 0).Behavior.UnimplementedLines.Count > 0 ? null : p.ParsePlayers(m.Groups["who"].Value);
                return who == null ? null : new Script(c => MoreNewSetScripts.CreateCurse(c, token, who));
            }),
            // The card has its counters as it enters, and it has entered before the library is shuffled.
            new Rule(@"(?<search>Search your library and/or graveyard for an? [^.]+? card(?: with [^.]+?)? and put it onto the battlefield) with (?<n>#) additional (?<type>[^ ]+) counters? on it\. (?<then>.+) (?<shuffle>If you search your library this way, shuffle\.)", (p, m) =>
            {
                var search = p.ParseEffect($"{m.Groups["search"].Value}. {m.Groups["shuffle"].Value}");
                var count = search == null ? null : p.ParseNumber(m.Groups["n"].Value);
                var then = count == null ? null : p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(EnterWith.Create(search, m.Groups["type"].Value.ToLowerInvariant(), count), then);
            }),
            new Rule(@"Counter (?<what>target [^.]+)\. If a permanent spell is countered this way, exile it instead of putting it into its owner's graveyard\. You may cast that card without paying its mana cost for as long as it remains exiled\.", (p, m) =>
            {
                if (!(p.ParseSentence("Counter " + m.Groups["what"].Value) is CounterSpell counter)) return null;
                counter.ExilesOnlyPermanents = true;
                return new Sequence(counter, new AllowPlaying(new CardSet("that card", c => c.MovedCards.Where(o => o.From == ZoneType.Stack && o.To == ZoneType.Exile).Select(o => c.State.GetCard(o.Card.CardId))
                    .Where(o => o.Zone == ZoneType.Exile)), Duration.Permanent) { OnlySpells = true, IsFree = true });
            }),
            new Rule(@"If it's an? (?<if>[A-Z][a-z]+), put (?<n>#) (?<type>[a-z]+) counters on it\. If you do, remove \k<n> \k<type> counters from it at the beginning of the next end step\.", (p, m) =>
            {
                var (cards, condition, n, type) = (p.FindMeant("it"), p.ParseCondition($"it's {Wording.AddArticle(m.Groups["if"].Value)}"), WordIn(m, "n"), m.Groups["type"].Value.ToLowerInvariant());
                return cards == null || condition == null || n < 1 ? null : new Conditional(condition, new Script(c => MoreNewSetScripts.PutForNow(c, cards, type, n)));
            }),
            new Rule(@"(?<look>Look at the top [a-z]+ cards of your library)\. You may reveal an? (?<one>[^.]+? card) from among them and put it into your hand\. If (?<if>[^,.]+), you may instead reveal (?<n>two|three) [^.]+? cards from among them and put them into your hand\. " +
                @"Put the rest (?<rest>on the bottom of your library in a random order)\.", (p, m) =>
            {
                var (look, what, condition, more) = (p.ParseSentence(m.Groups["look"].Value), p.ParsePileCards(m.Groups["one"].Value), p.ParseCondition(m.Groups["if"].Value), WordIn(m, "n"));
                return look == null || what == null || condition == null ? null : new Sequence(look,
                    new TakeFromPile(ParsePlace("into your hand"), (what, new Amount("one or more", c => condition.IsMet(c) ? more : 1))) { IsOptional = true, Rest = ParsePlace(m.Groups["rest"].Value) });
            }),
            // Two permanents of one player are one search. Whoever controlled them as they were destroyed counts.
            new Rule(@"(?<destroy>Destroy all [^.]+)\. For each player who controlled a permanent destroyed this way, search your library for an? (?<one>[^.,]+? card) or an? (?<two>[^.,]+? card)\. Put those cards onto the battlefield(?<tapped> tapped)?, then shuffle\.", (p, m) =>
            {
                var (destroy, one, two) = (p.ParseSentence(m.Groups["destroy"].Value), p.ParsePileCards(m.Groups["one"].Value), p.ParsePileCards(m.Groups["two"].Value));
                if (destroy == null || one == null || two == null) return null;
                var any = new CardFilter($"{m.Groups["one"].Value} or {m.Groups["two"].Value}") { Where = (card, c) => one.Matches(card, c) || two.Matches(card, c) };
                var count = new Amount("the players who controlled them", c => c.MovedCards.Where(o => o.Card.Cause == MoveCause.Destroyed).Select(o => o.Card.ControllerId).Distinct().Count());
                return new Sequence(destroy, new SearchForAmount(any, count, ZoneType.Battlefield, m.Groups["tapped"].Success));
            }),
            new Rule(@"(?<search>You may search your library for an? [^.]+? card, reveal it, put it into your hand, then shuffle)\. If you don't put a card into your hand this way, (?<else>[^.]+)\.", (p, m) =>
                p.ParseSentence(m.Groups["search"].Value) is Effect search && p.ParseSentence(m.Groups["else"].Value) is Effect otherwise ? new Sequence(search,
                    new Conditional(new Condition("no card was put into your hand", c => !c.MovedCards.Any(o => o.From == ZoneType.Library && o.To == ZoneType.Hand)), otherwise)) : null),
            new Rule(@"Search your library and/or graveyard for an? (?<one>[^.,]+? card) or a card named (?<name>[A-Z][^.,]+), reveal it, and put it into your hand\. If you search your library this way, shuffle\.", (p, m) =>
            {
                var (one, name) = (p.ParsePileCards(m.Groups["one"].Value), m.Groups["name"].Value);
                if (one == null) return null;
                p._scope.Mention(CardSet.Selected);
                return new SearchLibraryAndGraveyard(new CardFilter($"{m.Groups["one"].Value} or a card named {name}") { Where = (card, c) => one.Matches(card, c) || card.IsNamed(name) }, ZoneType.Hand);
            }),
            new Rule(@"choose (?<who>target opponent) and (?<what>up to one target creature) they control\. They reveal their hand\. You may exile an? (?<held>[a-z ]*?card) from their hand or the chosen creature until ~ leaves the battlefield\.", (p, m) =>
            {
                if (p._isSpell || !(p.ParsePlayers(m.Groups["who"].Value) is PlayerSet who) || !(p.ParsePileCards(m.Groups["held"].Value) is CardFilter held)) return null;
                p._scope.ThatPlayer = who;
                return p.ParseCards(m.Groups["what"].Value + " that player controls") is CardSet chosen ? new Script(c => MoreNewSetScripts.ExileFromHandOrBoard(c, who, held, chosen)) : null;
            }),
            new Rule(@"target opponent may draw (?<n>[a-z]+) cards\. If they do, look at that player's hand and you may cast a spell from their hand without paying its mana cost\. If they don't, (?<else>[^.]+)\.", (p, m) =>
            {
                var (who, count, otherwise) = (p.ParsePlayers("target opponent"), WordIn(m, "n"), p.ParseSentence(m.Groups["else"].Value));
                if (who == null || count < 1 || otherwise == null) return null;
                var question = p.AskWhether(who, m.Groups["else"].Value);
                return new Script(c => MoreNewSetScripts.DrawAndLend(c, who, count, otherwise, question));
            }),
            // The opponent casts it while this resolves, whatever its types say about when that is possible, and it is copied before anything else happens.
            new Rule(@"target opponent whose turn it is may cast a spell from their hand without paying its mana cost\. If they do, you copy that spell(?:\. You| and you) may choose new targets for the copy\. If they don't, (?<else>[^.]+)\.", (p, m) =>
            {
                if (!(p.ParseSentence(m.Groups["else"].Value) is Effect otherwise)) return null;
                p._scope.Targets.Add(new TargetSpec("target opponent whose turn it is", null) { Players = Side.Opponent, PlayersWho = (player, c) => c.State.ActivePlayerId == player.PlayerId });
                var who = PlayerSet.Target(p._scope.Targets.Count - 1);
                return new Script(c => MoreNewSetScripts.LetCastAndCopy(c, who, otherwise));
            }),
            // It becomes that color only, but keeps hexproof from other colors that were chosen earlier in the turn.
            new Rule(@"until end of turn, (?<cards>[^.,]+?) becomes the color of your choice and gains (?<kind>hexproof|protection) from that color\.", (p, m) => p.On(m, cards => new Script(c =>
                MoreNewSetScripts.BecomeColorSafely(c, cards, m.Groups["kind"].Value.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? Keyword.ProtectionFrom : Keyword.HexproofFrom)))),
            new Rule(@"exile the top (?<n>[a-z]+) cards of your library\. Each opponent secretly chooses a number 0 or greater\. Then those numbers are revealed\. Choose an opponent with the highest number\. ~ deals that much damage to them, then they may cast a spell from among those cards without paying its mana cost\. " +
                @"You put a card from among them that wasn't cast this way into your hand\.", (p, m) => WordIn(m, "n") is var count && count > 0 ? new Script(c => MoreNewSetScripts.HighestBid(c, count)) : null),
            new Rule(@"each player may (?<token>create an? [^."",]+? token(?: named [A-Z][a-z]+)?)(?<with> with ""[^""]+"")\.? Each opponent who does can't attack you during their next turn\.", (p, m) =>
            {
                var takers = new PlayerSet("each player who does", c => c.Votes.Where(v => v.Choice == 1).Select(v => c.State.GetPlayer(v.PlayerId)).ToList());
                return p.ParsePredicate(takers, m.Groups["token"].Value + m.Groups["with"].Value) is Effect create ? new Script(c => MoreNewSetScripts.OfferForPeace(c, Wording.Capitalize(m.Groups["token"].Value), create)) : null;
            }),
            // As ~ is while this resolves, with everything that changes it. What changes later makes no difference.
            new Rule(@"choose (?<cards>up to one other target creature you control)\. Its base power and toughness become equal to ~'s power and toughness until end of turn\.", (p, m) => p._isSpell ? null : p.On(m, cards => new Act(c =>
            {
                var size = c.Remember(c.Source);
                c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c).ToList(), new Modification { SetPower = size.Power, SetToughness = size.Toughness }, Duration.EndOfTurn, c.ControllerId));
            }))),
            // An effect that ends together with the turn is still seen by the ability, so the Equipment comes off then.
            new Rule(@"Choose (?<host>target creature you control) and (?<what>target Equipment)\. Gain control of that Equipment until end of turn\. Attach it to the chosen creature\. When you lose control of that Equipment this turn, if it's attached to a creature you control, unattach it\.", (p, m) =>
            {
                var (host, equipment) = (p.ParseCards(m.Groups["host"].Value), p.ParseCards(m.Groups["what"].Value));
                if (host == null || equipment == null) return null;
                var unattach = new Act(c =>
                {
                    foreach (var card in CardSet.TriggerCard.Find(c).Where(o => o.AttachedToId is int id && c.State.GetCard(id) is var worn && worn.IsCreature && worn.ControllerId == c.ControllerId).ToList()) c.Game.Unattach(card.InstanceId);
                });
                return new Sequence(new GainControl(equipment, Duration.EndOfTurn), new AttachTo(equipment, host),
                    new SetUpTrigger("When you lose control of that Equipment this turn, if it's attached to a creature you control, unattach it.", new TriggerCondition(TriggerType.LosesControl), unattach) { Cards = equipment, IsOnlyThisTurn = true });
            }),
        };
    }
}

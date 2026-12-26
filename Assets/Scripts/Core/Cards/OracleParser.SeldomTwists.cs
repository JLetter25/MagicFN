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
    // Texts of seldom played cards in which players guess, flip coins, choose for each other, or share out what was found. What
    // several sentences say together is read as a whole here.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] TwistRewords = new[]
        {
            // Nothing happens without a planar deck.
            (@" and chaos ensues\b", ""),
            (@"\bif you control ([a-z]+) or more ([A-Z][a-z]+), create that many ([^.""]+ tokens)\.", "if you control $1 or more $2, create X $3, where X is the number of $2 you control."),
            (@"\b(create an? [^.""]*?Aura enchantment token named [A-Z][A-Za-z]+) attached to ([^.""]+)\. The token has enchant creature and (""[^""]+"")", "$1 with enchant creature and $3 attached to $2."),
            (@"\ban? ([a-z]+) card or an? ([A-Z][a-z]+) card\b", "a $1 or $2 card")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- One sentence

        private static readonly Rule[] SeldomTwists =
        {
            new Rule(@"add (?<twice>twice )?that much (?<mana>\{[WUBRGC]\})", (p, m) =>
                p._scope.ThatMuch is Amount many ? new AddMana((ManaType)Enum.Parse(typeof(ManaType), m.Groups["mana"].Value.Trim('{', '}').ToUpperInvariant())) { Times = m.Groups["twice"].Success ? many.Times(2) : many } : null),
            new Rule(@"as you cast spells from your hand this turn, they gain cascade", (p, m) =>
                new SetUpTrigger("Cascade.", new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, new CardFilter("spells")) { Player = Side.You, Fits = (e, _) => e.Item?.CastFrom == ZoneType.Hand },
                    new DigForSpell(Amount.ManaValueOf(CardSet.TriggerCard).Plus(-1), isDiscover: false)) { IsRepeated = true, IsOnlyThisTurn = true }),
            new Rule(@"(?<each>each [^.,""]+?) deals (?<n>\d+) damage to that (?:player|opponent)", (p, m) =>
            {
                var (from, who) = (p.ParsePermanents(Regex.Replace(m.Groups["each"].Value, "^each ", "", Options)), p._scope.ThatPlayer);
                return from == null || who == null ? null : new Act(c =>
                {
                    foreach (var player in who.Find(c))
                    {
                        foreach (var card in from.FindIn(ZoneType.Battlefield, c).ToList()) c.Game.DealDamage(card.InstanceId, GameTarget.Player(player.PlayerId), int.Parse(m.Groups["n"].Value));
                    }
                });
            }),
            new Rule(@"choose up to that many (?<what>target [^.,""]+)", (p, m) =>
            {
                if (p._scope.ThatMuch == null) return null;
                var before = p._scope.X;
                p._scope.X = p._scope.ThatMuch;
                var cards = p.ParseCards("up to X " + m.Groups["what"].Value);
                p._scope.X = before;
                if (cards == null) return null;
                p._scope.Those = p._scope.Chosen = cards;
                return new Nothing();
            }),
            new Rule(@"create (?<token>an? [^.""]*?Aura enchantment token named [A-Z][A-Za-z]+ with enchant creature and ""[^""]+"") attached to (?<host>.+)", (p, m) =>
            {
                var token = p.ParseTokenDefinition(Regex.Replace(Regex.Replace(m.Groups["token"].Value, "^an? ", "", Options), "with enchant creature and ", "with ", Options));
                var host = token == null ? null : p.ParseCards(m.Groups["host"].Value);
                return host == null ? null : new CreateRole(token(null), host);
            }),
            new Rule(@"destroy all tokens created with ~", (p, m) =>
            {
                var made = new CardSet("tokens created with it", c => c.State.Battlefield.Where(o => o.IsToken && o.CreatedBy is (int CardId, int ZoneChanges) by && by.CardId == c.Source.InstanceId && by.ZoneChanges == c.Remember(c.Source).ZoneChangeCount));
                return p._scope.Destroyed = new DestroyPermanent(made);
            }),
            new Rule(@"any number of target players other than that player each draw cards equal to (?<n>.+)", (p, m) =>
            {
                var (n, that) = (p.ParseExpression(m.Groups["n"].Value), p._scope.ThatPlayer);
                if (n == null || that == null) return null;
                var who = p.ParsePlayers("any number of target players");
                return who == null ? null : new DrawCards(new PlayerSet("each of them", c => who.Find(c).Except(that.Find(c))), n);
            })
        };

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] SeldomTwistPassages =
        {
            new Rule(@"Choose a number\. Flip a coin that many times or until you lose a flip, whichever comes first\. If you win all the flips, draw two cards for each flip\.", (p, m) => new Script(SeldomTwist.PressLuck)),
            new Rule(@"choose an opponent who controls more lands than you\. Search your library for a number of (?<what>[A-Z][a-z]+) cards equal to the difference, reveal those cards, put one of them onto the battlefield tapped and the rest into your hand, then shuffle\.", (p, m) =>
                p.ParsePileCards(m.Groups["what"].Value + " card") is CardFilter filter ? new Script(c => SeldomTwist.CatchUp(c, filter)) : null),
            new Rule(@"Choose any number of target creatures, planeswalkers, and/or players\. For each of them, exile the top card of your library, then ~ deals damage equal to that card's mana value to that permanent or player\. You may play the exiled cards until the end of your next turn\.", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                for (var i = 0; i < MaximumTargets; i++)
                {
                    p._scope.Targets.Add(new TargetSpec("target creature, planeswalker or player", new CardFilter("creature or planeswalker", "Creature", "Planeswalker")) { Players = Side.Any, IsOptional = true, IsDistinct = true });
                }
                return new Sequence(new Script(c => SeldomTwist.Erupt(c, start)), new AllowPlaying(CardSet.Selected, Duration.UntilEndOfYourNextTurn));
            }),
            new Rule(@"Choose (?<cards>up to [a-z]+ target [^.]+)\. For each of them, that creature's controller faces a villainous choice — (?<what>.+)", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["cards"].Value);
                if (cards == null) return null;
                p._scope.It = p._scope.That = CardSet.Selected;
                var choice = p.ParseEffect("Its controller faces a villainous choice — " + m.Groups["what"].Value);
                return choice == null ? null : new Script(c => SeldomTwist.ForEachCard(c, cards, choice));
            }),
            new Rule(@"copy that spell if it targets a permanent or player, and you may choose new targets for the copy\. If you don't copy a spell this way, (?<else>[^.]+)\.", (p, m) =>
                p._scope.IsAboutCastSpell && p.ParseSentence(m.Groups["else"].Value) is Effect otherwise ? new Script(c =>
                {
                    var spell = StackTargets.OfTrigger(c);
                    return (spell?.Targets.Any(t => !t.IsNone) == true ? new CopyOnStack(StackTargets.OfTrigger) { MayChooseTargets = true } : otherwise).Run(c);
                }) : null),
            new Rule(@"(?<first>create an? [^.""]+? token(?: with [a-z, ]+?)?), then copy that spell\. The copy targets that token\.", (p, m) =>
                p._scope.IsAboutCastSpell && p.ParseSentence(m.Groups["first"].Value) is Effect create ? new Script(c => SeldomTwist.CopyForToken(c, create)) : null),
            new Rule(@"defending player faces a villainous choice — That player sacrifices a creature of their choice, or you gain control of a creature of your choice that player controls until end of turn\. If you gain control of a creature this way, tap it, and it's attacking that player\.", (p, m) =>
                p.ParsePlayers("defending player") is PlayerSet who ? new ForEachPlayer(who, new Script(c => SeldomScripts.FaceChoice(c, new ModalChoice(PlayerSet.Deciding,
                    ("Sacrifice a creature", new Sacrifice(PlayerSet.Deciding, 1, CardFilter.Creature)), ("They gain control of one of your creatures, and it attacks you", new Script(SeldomTwist.Abduct))) { AllowsImpossible = true }))) : null),
            new Rule(@"Destroy all artifacts you don't control, then exile the top X cards of your library, where X is the number of artifacts that were put into graveyards from the battlefield this turn\. You may put a creature card exiled this way onto the battlefield\. It gains haste\. Return it to your hand at the beginning of the next end step\.", (p, m) =>
                new Script(SeldomTwist.Rampage)),
            new Rule(@"each opponent may search their library for up to (?<n>[a-z]+) (?<what>[a-z ]+? cards)\. They each put one of those cards onto the battlefield tapped under your control and the rest onto the battlefield tapped under their control\. Then each player who searched their library this way shuffles\.", (p, m) =>
                p.ParsePileCards(m.Groups["what"].Value) is CardFilter filter ? new Script(c => SeldomTwist.ShareLands(c, filter, ParseWord(m.Groups["n"].Value.ToLowerInvariant()))) : null),
            new Rule(@"Each player chooses an artifact, a creature, an enchantment, and a planeswalker from among the nonland permanents they control, then sacrifices the rest\. If (?<if>[^,]+), you choose the permanents for each player instead\.", (p, m) =>
                p.ParseCondition(m.Groups["if"].Value) is Condition yours ? new Script(c => SeldomTwist.KeepOneOfEach(c, yours.IsMet(c))) : null),
            new Rule(@"Each player shuffles all permanents they own into their library, then reveals that many cards from the top of their library\. Each player puts all artifact, creature, and land cards revealed this way onto the battlefield, then does the same for enchantment cards, then puts all cards revealed this way that weren't put onto the battlefield on the bottom of their library\.", (p, m) =>
                new Script(SeldomTwist.WarpWorld)),
            new Rule(@"Tap all untapped (?<what>[A-Z][a-z]+ creatures you control)\. Each [A-Z][a-z]+ tapped this way deals damage equal to its power to (?<to>target creature)\. That creature deals damage equal to its power divided as its controller chooses among any number of those [A-Z][a-z]+\.", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var to = filter == null ? null : p.ParseCards(m.Groups["to"].Value);
                return to == null ? null : new Script(c => SeldomTwist.Hunt(c, filter, to));
            }),
            new Rule(@"each opponent exiles a card from their hand and may play that card for as long as it remains exiled\. Each spell cast this way costs \{(?<n>\d+)\} more to cast\. Each land played this way enters tapped\.", (p, m) =>
                new Script(c => SeldomTwist.TaxHands(c, int.Parse(m.Groups["n"].Value)))),
            new Rule(@"(?<first>.+?, )?(?:then )?exile a card from your hand face down\. It becomes foretold\. Its foretell cost is its mana cost reduced by \{(?<n>\d+)\}\.", (p, m) =>
            {
                var first = m.Groups["first"].Success ? p.ParseSentence(m.Groups["first"].Value.TrimEnd(' ', ',')) : new Sequence();
                return first == null ? null : new Sequence(first, new Script(c => SeldomTwist.ForetellOne(c, int.Parse(m.Groups["n"].Value))));
            }),
            new Rule(@"choose a card in your hand\. That player guesses whether the card's mana value is greater than (?<n>\d+)\. If the player guessed wrong, you may cast the card without paying its mana cost\.", (p, m) =>
                p._scope.ThatPlayer is PlayerSet who ? new Script(c => SeldomTwist.GuessManaValue(c, who, int.Parse(m.Groups["n"].Value))) : null),
            new Rule(@"look at the top two cards of your library, put them back in any order, then choose land or nonland\. An opponent guesses whether the top card of your library is the chosen kind\. Reveal that card\. If they guessed right, remove ~ from combat\. Otherwise, you draw a card and ~ can't be blocked this turn\.", (p, m) => new Script(SeldomTwist.GuessTopCard)),
            new Rule(@"at end of combat, exile it and up to one creature that saddled it this turn, then return those cards to the battlefield under their owner's control\.", (p, m) =>
                new SetUpTrigger("Exile it and up to one creature that saddled it, then return them.", new TriggerCondition(TriggerType.EndOfCombat), new Script(SeldomTwist.RideAway)) { IsOnlyThisTurn = true }),
            new Rule(@"attach any number of target Equipment you control to target creature you control\. When one or more Equipment become attached to that creature this way, that creature (?<then>.+)", (p, m) =>
            {
                var gear = p.ParseCards("any number of target Equipment you control");
                var host = gear == null ? null : p.ParseCards("target creature you control");
                if (host == null) return null;
                var then = p.ParseWhenYouDo("That creature " + m.Groups["then"].Value, CardSet.Selected);
                return then == null ? null : new Script(c => SeldomTwist.Arm(c, gear, host, then));
            }),
            new Rule(@"(?:Reveal|Look at) the top (?<n>#) cards of your library\. An opponent separates those cards into two piles\. Put one pile into your hand and the other (?:into your graveyard|(?<bottom>on the bottom of your library in any order))\.", (p, m) =>
                ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is int n && n > 0 ? new SplitIntoPiles(n) { IsRestOnBottom = m.Groups["bottom"].Success } : null)
        };
    }
}

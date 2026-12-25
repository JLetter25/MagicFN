using System.Collections.Generic;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Cards that lie face down: morph, megamorph, disguise, manifest, cloak, and turning them face up.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] FaceDownRules =
        {
            new Rule("(?<how>manifest|cloak) the top(?: (?<n>#))? cards? of (?<whose>your|their|that player's) library", (p, m) =>
            {
                var isOwn = !m.Groups["whose"].Value.StartsWith("that", System.StringComparison.OrdinalIgnoreCase);
                if (!isOwn && p._scope.ThatPlayer == null) return null;
                var from = isOwn ? null : p._scope.ThatPlayer;
                Effect Take(Amount n) => p.Manifests(new Manifest(p._who, n) { IsCloak = IsCloak(m), From = from });
                return m.Groups["n"].Success ? p.With(m, Take) : Take(1);
            }),
            new Rule("manifest a number of cards from the top of your library equal to (?<what>.+)", (p, m) => p.WithExpression(m, n => p.Manifests(new Manifest(p._who, n)))),
            new Rule("(?<how>manifest|cloak) a card from your hand", (p, m) => !p.IsYou ? null : p.Manifests(new Manifest(p._who, 1) { IsCloak = IsCloak(m), IsFromHand = true })),
            new Rule("manifest dread(?: (?<n>#) times| (?<twice>twice))?", (p, m) =>
            {
                Effect Dread(Amount n) => p.Manifests(new Manifest(p._who, n) { IsDread = true });
                return m.Groups["n"].Success ? p.With(m, Dread) : Dread(m.Groups["twice"].Success ? 2 : 1);
            })
        };

        private static readonly Rule[] TurningRules =
        {
            new Rule("turn (?<cards>.+?) face (?<how>up|down)", (p, m) =>
            {
                var isUp = m.Groups["how"].Value.Equals("up", System.StringComparison.OrdinalIgnoreCase);
                var one = Regex.Match(m.Groups["cards"].Value, "^an? (?<what>.+)$", Options);
                if (!one.Success) return p.On(m, c => new TurnOverCards(c, isUp), allowGroups: true);
                var filter = p.ParsePermanents(one.Groups["what"].Value);
                if (filter == null) return null;
                // A choice among cards that are turned already would be no choice.
                if (isUp) filter.IsFaceDown = true;
                p._scope.Mention(CardSet.Selected);
                return new Sequence(new ChooseCards(PlayerSet.You, filter, ZoneType.Battlefield, 1), new TurnOverCards(CardSet.Selected, isUp));
            })
        };

        private static bool IsCloak(Match match) => match.Groups["how"].Value.Equals("cloak", System.StringComparison.OrdinalIgnoreCase);

        /// <summary>"That creature" and "those creatures" are the new face-down ones.</summary>
        private Effect Manifests(Manifest effect)
        {
            _scope.Mention(CardSet.Selected);
            _scope.Those = CardSet.Selected;
            return effect;
        }

        private List<TriggerCondition> ParseFaceUpEvent(string text)
        {
            var match = Regex.Match(text, "^(?<who>.+?) (?:is|are) turned face up$", Options);
            if (!match.Success) return null;
            var results = new List<TriggerCondition>();
            foreach (var part in Regex.Split(match.Groups["who"].Value, " or (?=another )", Options))
            {
                var (subject, cards) = ParseSubject(part);
                if (subject == TriggerSubject.Anything) return null;
                results.Add(new TriggerCondition(TriggerType.TurnedFaceUp, subject, cards));
            }
            var isOwn = results.TrueForAll(r => r.Subject == TriggerSubject.Source);
            _scope.Mention(isOwn ? CardSet.Source : CardSet.TriggerCard);
            // The X that was paid to turn it.
            if (isOwn) _scope.X = Amount.FromTrigger;
            return results;
        }

        /// <summary>"As ~ is turned face up, put five +1/+1 counters on it."</summary>
        private bool TryFaceDownLine(string line)
        {
            var match = _isSpell ? Match.Empty : Regex.Match(line, @"^As ~ is turned face up, put (?<n>[a-z]+) \+1/\+1 counters? on it\.$", Options);
            if (!match.Success || !(ParseWord(match.Groups["n"].Value.ToLowerInvariant()) is int count) || count <= 0) return false;
            _behavior.CountersWhenTurnedUp = count;
            return true;
        }
    }
}

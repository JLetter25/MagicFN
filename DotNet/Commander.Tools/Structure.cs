using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Tools
{
    /// <summary>
    /// Writes down everything that the engine has understood of a card, down to the values that its functions use. Two cards
    /// with the same structure do exactly the same thing in the game.
    /// </summary>
    internal sealed class Structure
    {
        private static readonly ConcurrentDictionary<Type, FieldInfo[]> Fields = new ConcurrentDictionary<Type, FieldInfo[]>();

        /// <summary>What only people read. An echo of the rules text would hide that a word of it was not understood.</summary>
        private static readonly HashSet<string> OnlyForPeople = new HashSet<string> { "Text", "_question", "ImplementedLines", "UnimplementedLines", "IsRegistered", "question", "text" };

        /// <summary>How many targets of one spell or ability are written down one by one.</summary>
        private const int MostTargets = 12;

        private readonly StringBuilder _result = new StringBuilder();
        private readonly HashSet<object> _open = new HashSet<object>(ReferenceEqualityComparer.Instance);
        private readonly bool _isForReading;
        private int _cards;

        private Structure(bool isForReading)
        {
            _isForReading = isForReading;
        }

        /// <param name="behavior">What to write down.</param>
        /// <param name="isForReading">With the descriptions of functions instead of the names that the compiler gave them.</param>
        public static string Of(CardBehavior behavior, bool isForReading = false)
        {
            var structure = new Structure(isForReading);
            structure.Write(behavior);
            return structure._result.ToString();
        }

        private void Write(object value)
        {
            switch (value)
            {
                case null: _result.Append("null"); return;
                case string text: _result.Append('"').Append(text).Append('"'); return;
                case Delegate function: WriteFunction(function); return;
                case CardDefinition card:
                    _result.Append($"[{card.Name}|{card.TypeLine}|{card.Power}/{card.Toughness}|{string.Concat(card.Colors)}|{card.ManaCost}|{card.OracleText}]");
                    // A token or an emblem has abilities of its own, which can go wrong as well.
                    if (_isForReading && card.OracleText.Length > 0 && _cards++ < 5) Write(CardCharacteristics.Of(card, 0).Behavior);
                    return;
                case ManaCost cost: _result.Append(cost); return;
                case Type type: _result.Append(type.Name); return;
                // Left over from reading the text. What was made of it is in the other fields.
                case System.Text.RegularExpressions.Match _: case OracleParser _: return;
            }
            var kind = value.GetType();
            if (kind.IsPrimitive || kind.IsEnum) { _result.Append(value); return; }
            if (_isForReading && (value is Amount || value is Condition || value is CardSet || value is PlayerSet)) { _result.Append('<').Append(value).Append('>'); return; }
            if (!kind.IsValueType && !_open.Add(value)) { _result.Append("(again)"); return; }
            if (value is IEnumerable list)
            {
                _result.Append('[');
                var items = list.Cast<object>().ToList();
                // "Any number of targets" has a specification for each of them, which are all alike.
                var most = value is IEnumerable<TargetSpec> ? MostTargets : items.Count;
                for (var i = 0; i < items.Count && i < most; i++)
                {
                    if (i > 0) _result.Append(", ");
                    Write(items[i]);
                }
                if (items.Count > most) _result.Append($" and {items.Count - most} more");
                _result.Append(']');
            }
            else WriteFields(value, kind);
            if (!kind.IsValueType) _open.Remove(value);
        }

        private void WriteFields(object value, Type kind)
        {
            _result.Append(kind.Name.Contains('<') ? "" : kind.Name.Split('`')[0]).Append('{');
            foreach (var field in Fields.GetOrAdd(kind, FindFields))
            {
                var content = field.GetValue(value);
                var name = field.Name.StartsWith('<') ? field.Name.Substring(1, field.Name.IndexOf('>') - 1) : field.Name;
                if (_isForReading && name == "Text" && value is CardFilter) { _result.Append('\'').Append(content).Append("' "); continue; }
                if (OnlyForPeople.Contains(name) || IsDefault(content, field.FieldType)) continue;
                _result.Append(name).Append('=');
                Write(content);
                _result.Append(' ');
            }
            _result.Append('}');
        }

        private void WriteFunction(Delegate function)
        {
            _result.Append(_isForReading ? "f" : function.Method.DeclaringType?.Name + "." + function.Method.Name);
            if (function.Target != null && Fields.GetOrAdd(function.Target.GetType(), FindFields).Length > 0) Write(function.Target);
        }

        private static bool IsDefault(object value, Type type)
        {
            if (value == null || (value is ICollection list && list.Count == 0)) return true;
            return type.IsValueType && Nullable.GetUnderlyingType(type) == null && value.Equals(Activator.CreateInstance(type));
        }

        private static FieldInfo[] FindFields(Type type)
        {
            var fields = new List<FieldInfo>();
            // The class "<>c" holds functions that capture nothing.
            if (type.Name == "<>c") return fields.ToArray();
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            {
                fields.AddRange(t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
            }
            return fields.ToArray();
        }
    }
}

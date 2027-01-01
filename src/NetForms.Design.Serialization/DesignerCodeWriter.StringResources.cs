using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetForms.Design.Serialization;

public sealed partial class DesignerCodeWriter
{
    private sealed partial class InitializeComponentBuilder
    {
        private string? ExplicitStringKey(string expression)
        {
            if (!expression.Contains("GetString", StringComparison.Ordinal) &&
                !expression.Contains("GetObject", StringComparison.Ordinal)) return null;
            var node = SyntaxFactory.ParseExpression(expression);
            if (node is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } suppress)
                node = suppress.Operand;
            while (node is ParenthesizedExpressionSyntax or CastExpressionSyntax)
                node = node is ParenthesizedExpressionSyntax p ? p.Expression : ((CastExpressionSyntax)node).Expression;
            return node is InvocationExpressionSyntax call ? ResourceStringKey(call) : null;
        }

        private string? ResourceStringKey(InvocationExpressionSyntax call)
        {
            if (call.Expression is not MemberAccessExpressionSyntax method
                || method.Name.Identifier.ValueText is not ("GetString" or "GetObject")
                || method.Expression.ToString() != ResourceLocal()
                || call.ArgumentList.Arguments is not [{ Expression: LiteralExpressionSyntax key }]) return null;
            return _model.ResourceStrings.ContainsKey(key.Token.ValueText) ? key.Token.ValueText : null;
        }

        /// <summary>
        /// ComboBox and ListBox use GetString for each item. Match unchanged text first, so
        /// moving a line also moves its translation. Reuse an edited line's key when possible.
        /// Never give a new line a discarded key still present in another culture.
        /// </summary>
        private string[]? StringItemExpressions(object owner, DesignerComponent? component,
            PropertyDescriptor pd, List<object?> elements)
        {
            if (component == null || pd.Name != "Items" || elements.Any(e => e is not string)
                || !_localized.TryGetValue(owner, out var target)) return null;
            var keys = new List<string>();
            foreach (var statement in _model.Statements.Where(s => s.Target == component && s.Member is "Items.Add" or "Items.AddRange"))
            {
                foreach (var call in SyntaxFactory.ParseStatement(statement.Source).DescendantNodes().OfType<InvocationExpressionSyntax>())
                    if (ResourceStringKey(call) is string key) keys.Add(key);
            }
            // Existing literal items in a mixed form stay literals.
            if (keys.Count == 0 && _model.LocalizationChange != true && _model.Statements.Any(s => s.Target == component &&
                s.Member is "Items.Add" or "Items.AddRange")) return null;

            var texts = elements.Cast<string>().ToArray();
            var matches = new string?[texts.Length];
            var remaining = new HashSet<string>(keys, StringComparer.Ordinal);
            var byText = keys.GroupBy(k => _model.ResourceStrings[k])
                .ToDictionary(g => g.Key, g => new Queue<string>(g), StringComparer.Ordinal);
            for (int i = 0; i < texts.Length; i++)
            {
                if (!byText.TryGetValue(texts[i], out var queue) || !queue.TryDequeue(out var key)) continue;
                matches[i] = key;
                remaining.Remove(key);
            }

            var result = new string[texts.Length];
            int counter = 0;
            for (int i = 0; i < texts.Length; i++)
            {
                if (matches[i] == null)
                {
                    if (i < keys.Count && remaining.Remove(keys[i])) matches[i] = keys[i];
                    else
                    {
                        string key;
                        do
                        {
                            key = target.Key("Items") + (counter == 0 ? "" : counter.ToString(CultureInfo.InvariantCulture));
                            counter++;
                        } while (_model.ResourceNames.Contains(key) || Resources.ContainsKey(key));
                        matches[i] = key;
                    }
                    Resources[matches[i]!] = texts[i];
                }
                result[i] = $"{ResourceLocal()}.GetString({Literal(matches[i]!)})" + (Classic ? "" : "!");
            }
            return result;
        }

        private string? ExtenderResource(IExtenderProvider provider, object instance, string name, string text)
        {
            if (_model.LocalizationChange == false || !_components.TryGetValue(provider, out var component)
                || !_components.TryGetValue(instance, out var receiver)) return null;
            if (_model.LocalizationChange == true && _localized.TryGetValue(instance, out var target))
            {
                string key = target.Key(name);
                Resources[key] = text;
                return $"{ResourceLocal()}.GetString({Literal(key)})";
            }
            if (_model.ResourceStrings.Count == 0) return null;
            foreach (var statement in _model.Statements.Where(s => s.Target == component && s.Member == "Set" + name))
            {
                if (SyntaxFactory.ParseStatement(statement.Source) is not ExpressionStatementSyntax
                    { Expression: InvocationExpressionSyntax call } || call.ArgumentList.Arguments.Count != 2) continue;
                var args = call.ArgumentList.Arguments;
                var id = args[0].Expression.ToString().Replace("this.", "", StringComparison.Ordinal);
                if (id != (receiver.IsRoot ? "this" : receiver.OriginalName)) continue;
                string expression = args[1].Expression.ToString();
                if (ExplicitStringKey(expression) is not string key) continue;
                if (_model.ResourceStrings[key] != text) Resources[key] = text;
                return expression;
            }
            return null;
        }
    }
}

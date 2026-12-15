using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kafe;

/// <summary>
/// A validated, parameter-rooted expression identifying the parameter associated with a diagnostic.
/// </summary>
public sealed record DiagnosticParameterPath
{
    private readonly ImmutableArray<Expression> segments;

    public DiagnosticParameterPath(LambdaExpression expression)
    {
        if (expression.Parameters.Count != 1)
        {
            throw new ArgumentException("A parameter path must have exactly one root parameter.", nameof(expression));
        }

        segments = Validate(expression);
        Expression = expression;
    }

    public LambdaExpression Expression { get; }

    public Type RootType => Expression.Parameters[0].Type;

    public string ToJsonPointer(JsonSerializerOptions? options = null)
    {
        options ??= JsonSerializerOptions.Default;
        var pointer = new StringBuilder();
        foreach (var segment in segments)
        {
            var value = segment switch
            {
                MemberExpression member => GetJsonMemberName(member, options),
                ConstantExpression { Value: int index } => index.ToString(CultureInfo.InvariantCulture),
                ConstantExpression { Value: string key } => key,
                _ => throw new InvalidOperationException("The validated parameter path contains an unknown segment.")
            };
            pointer.Append('/').Append(value.Replace("~", "~0").Replace("/", "~1"));
        }

        return pointer.ToString();
    }

    private static string GetJsonMemberName(MemberExpression member, JsonSerializerOptions options)
    {
        return member.Member.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name
            ?? options.PropertyNamingPolicy?.ConvertName(member.Member.Name)
            ?? member.Member.Name;
    }

    private static ImmutableArray<Expression> Validate(LambdaExpression expression)
    {
        var segments = ImmutableArray.CreateBuilder<Expression>();
        var current = expression.Body;
        while (true)
        {
            switch (current)
            {
                case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } conversion:
                    current = conversion.Operand;
                    continue;
                case MemberExpression { Expression: not null } member:
                    segments.Insert(0, member);
                    current = member.Expression;
                    continue;
                case BinaryExpression { NodeType: ExpressionType.ArrayIndex } arrayIndex:
                    segments.Insert(0, ValidateIndex(arrayIndex.Right));
                    current = arrayIndex.Left;
                    continue;
                case IndexExpression indexer:
                    if (indexer.Object is null || indexer.Arguments.Count != 1)
                    {
                        throw new ArgumentException(
                            "A parameter path indexer must be an instance indexer with exactly one argument.",
                            nameof(expression)
                        );
                    }

                    segments.Insert(0, ValidateIndex(indexer.Arguments[0]));
                    current = indexer.Object;
                    continue;
                case MethodCallExpression
                {
                    Method: { IsSpecialName: true, Name: "get_Item" },
                    Object: not null,
                } indexer:
                    if (indexer.Arguments.Count != 1)
                    {
                        throw new ArgumentException(
                            "A parameter path indexer must have exactly one argument.",
                            nameof(expression)
                        );
                    }

                    segments.Insert(0, ValidateIndex(indexer.Arguments[0]));
                    current = indexer.Object;
                    continue;
                case ParameterExpression parameter when parameter == expression.Parameters[0]:
                    return segments.ToImmutable();
                default:
                    throw new ArgumentException(
                        "A parameter path must consist only of the root parameter, member accesses, "
                        + "constant indices, and conversions.",
                        nameof(expression)
                    );
            }
        }
    }

    private static ConstantExpression ValidateIndex(Expression index)
    {
        if (index is ConstantExpression { Value: int and >= 0 or string } constant)
        {
            return constant;
        }

        throw new ArgumentException(
            "A parameter path index must be a non-negative integer or a string constant.",
            nameof(index)
        );
    }
}

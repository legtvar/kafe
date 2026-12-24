using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Expr = System.Linq.Expressions.Expression;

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

    public static DiagnosticParameterPath Create(Type rootType, params IEnumerable<string> segments)
    {
        var root = Expr.Parameter(rootType, "parameter");
        Expression body = root;
        foreach (var encodedSegment in segments)
        {
            var segment = encodedSegment.Replace("~1", "/").Replace("~0", "~");
            var member = FindMember(body.Type, segment);
            if (member is not null)
            {
                body = Expr.MakeMemberAccess(body, member);
                continue;
            }

            body = AppendIndex(body, segment);
        }

        return new DiagnosticParameterPath(Expr.Lambda(body, root));
    }

    public static DiagnosticParameterPath FromJsonPointer(Type rootType, string pointer)
    {
        if (string.IsNullOrEmpty(pointer) || pointer[0] != '/')
        {
            throw new ArgumentException("A diagnostic parameter pointer must start with '/'.", nameof(pointer));
        }

        return Create(
            rootType,
            pointer.Split('/', StringSplitOptions.RemoveEmptyEntries)
        );
    }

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

    private static MemberInfo? FindMember(Type type, string segment)
    {
        var properties = GetInstanceProperties(type).Where(p => p.GetIndexParameters().Length == 0).ToArray();
        var property = properties.FirstOrDefault(
                p => p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name == segment
            )
            ?? properties.FirstOrDefault(p => string.Equals(p.Name, segment, StringComparison.OrdinalIgnoreCase));
        if (property is not null)
        {
            return property;
        }

        var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public);
        return fields.FirstOrDefault(f => f.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name == segment)
            ?? fields.FirstOrDefault(f => string.Equals(f.Name, segment, StringComparison.OrdinalIgnoreCase));
    }

    private static Expression AppendIndex(Expression body, string segment)
    {
        if (body.Type.IsArray
            && int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out var arrayIndex))
        {
            return Expr.MakeBinary(ExpressionType.ArrayIndex, body, Expr.Constant(arrayIndex));
        }

        var indexers = GetInstanceProperties(body.Type)
            .Where(p => p.GetMethod is not null && p.GetIndexParameters().Length == 1)
            .ToArray();
        PropertyInfo? indexer = null;
        ConstantExpression? index = null;
        if (int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out var numericIndex))
        {
            indexer = indexers.FirstOrDefault(p => p.GetIndexParameters()[0].ParameterType == typeof(int));
            if (indexer is not null)
            {
                index = Expr.Constant(numericIndex);
            }
        }

        if (indexer is null)
        {
            indexer = indexers.FirstOrDefault(p => p.GetIndexParameters()[0].ParameterType == typeof(string));
            if (indexer is not null)
            {
                index = Expr.Constant(segment);
            }
        }

        if (indexer is null)
        {
            throw new ArgumentException(
                $"Type '{body.Type}' has no public member or supported indexer for path segment '{segment}'.",
                nameof(segment)
            );
        }

        return Expr.MakeIndex(body, indexer, [index!]);
    }

    private static IEnumerable<PropertyInfo> GetInstanceProperties(Type type)
    {
        if (!type.IsInterface)
        {
            return type.GetProperties(BindingFlags.Instance | BindingFlags.Public);
        }

        return type.GetProperties().Concat(type.GetInterfaces().SelectMany(i => i.GetProperties()));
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
                        + "constant or captured indices, and conversions.",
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

        var captured = index;
        while (captured is MemberExpression { Expression: not null } member)
        {
            captured = member.Expression;
        }

        if (captured is not ConstantExpression)
        {
            throw new ArgumentException(
                "A parameter path index must be a constant or a captured non-negative integer or string.",
                nameof(index)
            );
        }

        var value = Expr.Lambda(index).Compile().DynamicInvoke();
        return value switch
        {
            int and >= 0 => Expr.Constant(value, typeof(int)),
            string => Expr.Constant(value, typeof(string)),
            _ => throw new ArgumentException(
                "A parameter path index must be a constant or a captured non-negative integer or string.",
                nameof(index)
            )
        };
    }
}

using System;
using System.Linq.Expressions;

namespace Kafe;

/// <summary>
/// A validated, parameter-rooted expression identifying the parameter associated with a diagnostic.
/// </summary>
public sealed record DiagnosticParameterPath
{
    public DiagnosticParameterPath(LambdaExpression expression)
    {
        if (expression.Parameters.Count != 1)
        {
            throw new ArgumentException("A parameter path must have exactly one root parameter.", nameof(expression));
        }

        Validate(expression);
        Expression = expression;
    }

    public LambdaExpression Expression { get; }

    public Type RootType => Expression.Parameters[0].Type;

    private static void Validate(LambdaExpression expression)
    {
        var current = expression.Body;
        while (true)
        {
            switch (current)
            {
                case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } conversion:
                    current = conversion.Operand;
                    continue;
                case MemberExpression { Expression: not null } member:
                    current = member.Expression;
                    continue;
                case BinaryExpression { NodeType: ExpressionType.ArrayIndex } arrayIndex:
                    ValidateIndex(arrayIndex.Right);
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

                    ValidateIndex(indexer.Arguments[0]);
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

                    ValidateIndex(indexer.Arguments[0]);
                    current = indexer.Object;
                    continue;
                case ParameterExpression parameter when parameter == expression.Parameters[0]:
                    return;
                default:
                    throw new ArgumentException(
                        "A parameter path must consist only of the root parameter, member accesses, "
                        + "constant indices, and conversions.",
                        nameof(expression)
                    );
            }
        }
    }

    private static void ValidateIndex(Expression index)
    {
        if (index is ConstantExpression { Value: int and >= 0 or string })
        {
            return;
        }

        throw new ArgumentException(
            "A parameter path index must be a non-negative integer or a string constant.",
            nameof(index)
        );
    }
}

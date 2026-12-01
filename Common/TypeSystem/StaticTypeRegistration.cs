using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization;

namespace Kafe;

public static class StaticTypeRegistration
{
    public static void Register(Type modType, ModContext context)
    {
        var typesClass = modType.GetNestedType("Types", BindingFlags.Public | BindingFlags.NonPublic);
        if (typesClass is null)
        {
            return;
        }

        var types = typesClass.GetNestedTypes()
            .SelectMany(categoryClass => categoryClass
                .GetProperties(BindingFlags.Public | BindingFlags.Static)
                .Where(p => p.PropertyType == typeof(KafeType))
                .Select(p => (categoryClass.Name, KafeType: (KafeType)p.GetValue(null)!)))
            .ToArray();
        foreach (var (categoryName, kafeType) in types)
        {
            context.Register(kafeType, categoryName);
        }
    }

    private static void Register(this ModContext context, KafeType kafeType, string categoryName)
    {
        var payloadType = kafeType.DotnetType
            ?? throw new InvalidOperationException($"Static KAFE type '{kafeType}' has no runtime payload type.");
        if (kafeType.Mod != context.Name)
        {
            throw new InvalidOperationException(
                $"Static KAFE type '{kafeType}' belongs to mod '{kafeType.Mod}', not '{context.Name}'."
            );
        }
        if (!payloadType.IsDefined(typeof(StaticKafeTypeAttribute), inherit: false))
        {
            throw new InvalidOperationException($"'{payloadType}' is not marked as a static KAFE type.");
        }

        var converter = payloadType.GetCustomAttribute<JsonConverterAttribute>() is { ConverterType: { } converterType }
            ? (System.Text.Json.Serialization.JsonConverter)Activator.CreateInstance(converterType)!
            : null;
        switch (categoryName)
        {
            case "Scalar":
                if (!payloadType.IsAssignableTo(typeof(IScalar)))
                {
                    throw new InvalidOperationException($"'{payloadType}' does not implement IScalar.");
                }
                context.AddScalar(payloadType, new ScalarRegistrationOptions
                {
                    Moniker = kafeType.Moniker,
                    Converter = converter,
                    DefaultRequirementTypes = payloadType.GetCustomAttributes<DefaultRequirementAttribute>()
                        .Select(a => a.RequirementType).ToArray()
                });
                break;
            case "Shard":
                if (!payloadType.IsAssignableTo(typeof(IShardPayload)))
                {
                    throw new InvalidOperationException($"'{payloadType}' does not implement IShardPayload.");
                }
                context.AddShardPayload(payloadType, new ShardPayloadRegistrationOptions
                {
                    Moniker = kafeType.Moniker,
                    Converter = converter,
                    AnalyzerTypes = payloadType.GetCustomAttributes<ShardAnalyzerAttribute>()
                        .Select(a => a.AnalyzerType).ToArray()
                });
                break;
            case "ShardLink":
                if (!payloadType.IsAssignableTo(typeof(IShardLinkPayload)))
                {
                    throw new InvalidOperationException($"'{payloadType}' does not implement IShardLinkPayload.");
                }
                context.AddShardLinkPayload(payloadType, new ShardLinkRegistrationOptions
                {
                    Moniker = kafeType.Moniker,
                    Converter = converter
                });
                break;
            case "Requirement":
                if (!payloadType.IsAssignableTo(typeof(IRequirement)))
                {
                    throw new InvalidOperationException($"'{payloadType}' does not implement IRequirement.");
                }
                context.AddRequirement(payloadType, new RequirementRegistrationOptions
                {
                    Moniker = kafeType.Moniker,
                    Converter = converter,
                    HandlerTypes = payloadType.GetCustomAttributes<RequirementHandlerAttribute>()
                        .Select(a => a.HandlerType).ToArray()
                });
                break;
            case "Diagnostic":
                if (!payloadType.IsAssignableTo(typeof(IDiagnosticPayload)))
                {
                    throw new InvalidOperationException($"'{payloadType}' does not implement IDiagnosticPayload.");
                }
                context.AddDiagnosticPayload(payloadType, new DiagnosticPayloadRegistrationOptions
                {
                    Moniker = kafeType.Moniker,
                    Converter = converter
                });
                break;
            case "Entity":
                if (!payloadType.IsAssignableTo(typeof(IEntity)))
                {
                    throw new InvalidOperationException($"'{payloadType}' does not implement IEntity.");
                }
                context.AddEntity(payloadType, new EntityRegistrationOptions
                {
                    Moniker = kafeType.Moniker,
                    Converter = converter
                });
                break;
            default:
                throw new InvalidOperationException($"Unknown static KAFE type category '{categoryName}'.");
        }
    }
}

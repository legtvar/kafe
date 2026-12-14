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
        var metadataHosts = modType.Assembly.GetTypes()
            .Select(t => (MetadataType: t, Attribute: t.GetCustomAttribute<StaticKafeTypeAttribute>()))
            .Where(t => t.Attribute?.Type is not null)
            .ToDictionary(t => t.Attribute!.Type!, t => t.MetadataType);
        foreach (var (categoryName, kafeType) in types)
        {
            context.Register(kafeType, categoryName, metadataHosts);
        }
    }

    private static void Register(
        this ModContext context,
        KafeType kafeType,
        string categoryName,
        IReadOnlyDictionary<Type, Type> metadataHosts)
    {
        var payloadType = kafeType.DotnetType
            ?? throw new InvalidOperationException($"Static KAFE type '{kafeType}' has no runtime payload type.");
        if (kafeType.Mod != context.Name)
        {
            throw new InvalidOperationException(
                $"Static KAFE type '{kafeType}' belongs to mod '{kafeType.Mod}', not '{context.Name}'."
            );
        }
        Type metadataType;
        if (payloadType.IsDefined(typeof(StaticKafeTypeAttribute), inherit: false))
        {
            metadataType = payloadType;
        }
        else if (!metadataHosts.TryGetValue(payloadType, out metadataType!))
        {
            throw new InvalidOperationException($"'{payloadType}' is not marked as a static KAFE type.");
        }

        var converter = metadataType.GetCustomAttribute<JsonConverterAttribute>() is { ConverterType: { } converterType }
            ? (System.Text.Json.Serialization.JsonConverter)Activator.CreateInstance(converterType)!
            : null;
        switch (categoryName)
        {
            case "Scalar":
                if (!metadataType.IsAssignableTo(typeof(IScalar)))
                {
                    throw new InvalidOperationException($"'{metadataType}' does not implement IScalar.");
                }
                var scalarOptions = CreateRegistrationOptions<ScalarRegistrationOptions>(
                    metadataType,
                    kafeType,
                    converter);
                scalarOptions.DefaultRequirementTypes = metadataType
                    .GetCustomAttributes<DefaultRequirementAttribute>()
                    .Select(a => a.RequirementType).ToArray();
                context.AddScalar(payloadType, scalarOptions);
                break;
            case "Shard":
                if (!metadataType.IsAssignableTo(typeof(IShardPayload)))
                {
                    throw new InvalidOperationException($"'{metadataType}' does not implement IShardPayload.");
                }
                var shardOptions = CreateRegistrationOptions<ShardPayloadRegistrationOptions>(
                    metadataType,
                    kafeType,
                    converter);
                shardOptions.AnalyzerTypes = metadataType.GetCustomAttributes<ShardAnalyzerAttribute>()
                    .Select(a => a.AnalyzerType).ToArray();
                context.AddShardPayload(payloadType, shardOptions);
                break;
            case "ShardLink":
                if (!metadataType.IsAssignableTo(typeof(IShardLinkPayload)))
                {
                    throw new InvalidOperationException($"'{metadataType}' does not implement IShardLinkPayload.");
                }
                context.AddShardLinkPayload(
                    payloadType,
                    CreateRegistrationOptions<ShardLinkRegistrationOptions>(metadataType, kafeType, converter));
                break;
            case "Requirement":
                if (!metadataType.IsAssignableTo(typeof(IRequirement)))
                {
                    throw new InvalidOperationException($"'{metadataType}' does not implement IRequirement.");
                }
                var requirementOptions = CreateRegistrationOptions<RequirementRegistrationOptions>(
                    metadataType,
                    kafeType,
                    converter);
                requirementOptions.HandlerTypes = metadataType.GetCustomAttributes<RequirementHandlerAttribute>()
                    .Select(a => a.HandlerType).ToArray();
                context.AddRequirement(payloadType, requirementOptions);
                break;
            case "Diagnostic":
                if (!metadataType.IsAssignableTo(typeof(IDiagnosticPayload)))
                {
                    throw new InvalidOperationException($"'{metadataType}' does not implement IDiagnosticPayload.");
                }
                context.AddDiagnosticPayload(
                    payloadType,
                    CreateRegistrationOptions<DiagnosticPayloadRegistrationOptions>(metadataType, kafeType, converter));
                break;
            case "Entity":
                if (!metadataType.IsAssignableTo(typeof(IEntity)))
                {
                    throw new InvalidOperationException($"'{metadataType}' does not implement IEntity.");
                }
                context.AddEntity(
                    payloadType,
                    CreateRegistrationOptions<EntityRegistrationOptions>(metadataType, kafeType, converter));
                break;
            default:
                throw new InvalidOperationException($"Unknown static KAFE type category '{categoryName}'.");
        }
    }

    private static TOptions CreateRegistrationOptions<TOptions>(
        Type metadataType,
        KafeType kafeType,
        System.Text.Json.Serialization.JsonConverter? converter)
        where TOptions : KafeTypeRegistrationOptions, new()
    {
        var options = new TOptions
        {
            Moniker = kafeType.Moniker,
            Converter = converter
        };
        ModContextExtensions.PopulateRegistrationOptions(metadataType, options);
        return options;
    }
}

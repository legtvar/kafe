using System;

namespace Kafe;

public static class KafeTypeRegistryExtensions
{
    extension(KafeTypeRegistry registry)
    {
        public KafeType RequireType(Type type)
        {
            if (!registry.TryGetType(type, out var kafeType))
            {
                throw new ArgumentException(
                    $"Type '{type}' has no mapped KAFE type. Make sure it is registered.",
                    nameof(type)
                );
            }

            return kafeType;
        }

        public KafeType RequireType<T>()
        {
            return registry.RequireType(typeof(T));
        }

        public KafeTypeMetadata RequireMetadata(KafeType type)
        {
            if (!registry.TryGetMetadata(type, out var metadata))
            {
                var elementType = type.IsArray ? type.GetElementType() : type;
                throw new ArgumentException(
                    $"KAFE type '{elementType}' is not registered, yet it is required.",
                    nameof(type)
                );
            }

            return metadata;
        }

        public TMetadata RequireMetadata<TMetadata>(KafeType type)
            where TMetadata : KafeTypeMetadata
        {
            var metadata = registry.RequireMetadata(type);
            if (metadata is not TMetadata typedMetadata)
            {
                throw new ArgumentException(
                    $"KAFE type '{type}' has metadata of type '{metadata.GetType()}', "
                    + $"not the required '{typeof(TMetadata)}'.",
                    nameof(type)
                );
            }

            return typedMetadata;
        }

        public DiagnosticDescriptor RequireDiagnosticDescriptor(Type payloadType)
        {
            return registry.RequireDiagnosticDescriptor(registry.RequireType(payloadType));
        }

        public DiagnosticDescriptor RequireDiagnosticDescriptor(KafeType kafeType)
        {
            var metadata = registry.RequireMetadata<DiagnosticTypeMetadata>(kafeType);
            var descriptor = DiagnosticDescriptor.FromPayloadType(metadata.DotnetType);
            return descriptor with
            {
                Moniker = kafeType.Moniker,
                Title = metadata.Title ?? descriptor.Title,
                Description = metadata.Description,
                MessageFormat = metadata.MessageFormat,
                Severity = metadata.Severity
            };
        }
    }
}

using System;
using System.Collections.Immutable;
using System.Reflection;

namespace Kafe;

public static class ModContextExtensions
{
    extension(ModContext ctx)
    {
        public KafeType AddScalar<T>(ScalarRegistrationOptions? options = null)
            where T : IKafeTypeMetadata
        {
            options ??= new ScalarRegistrationOptions();
            PopulateRegistrationOptions<T>(options);
            return ctx.AddTypeRaw(
                type: typeof(T),
                category: IScalar.TypeCategory,
                options: options,
                extension: new ScalarTypeMetadata
                {
                    DefaultRequirements = [..options.DefaultRequirements],
                    DefaultRequirementTypes = [..options.DefaultRequirementTypes]
                }
            );
        }

        public KafeType AddScalar(Type type, ScalarRegistrationOptions? options = null)
        {
            options ??= new ScalarRegistrationOptions();

            if (type.IsAssignableTo(typeof(IScalar)))
            {
                PopulateRegistrationOptions(type, options);
            }

            return ctx.AddTypeRaw(
                type: type,
                category: IScalar.TypeCategory,
                options: options,
                extension: new ScalarTypeMetadata
                {
                    DefaultRequirements = [..options.DefaultRequirements],
                    DefaultRequirementTypes = [..options.DefaultRequirementTypes]
                }
            );
        }

        public KafeType AddRequirement<T>(RequirementRegistrationOptions? options = null)
            where T : IRequirement
        {
            options ??= new RequirementRegistrationOptions();
            PopulateRegistrationOptions<T>(options);
            return ctx.AddTypeRaw(
                type: typeof(T),
                category: IRequirement.TypeCategory,
                options: options,
                extension: new RequirementTypeMetadata
                {
                    HandlerTypes = [..options.HandlerTypes]
                }
            );
        }

        public KafeType AddRequirement(Type type, RequirementRegistrationOptions? options = null)
        {
            options ??= new RequirementRegistrationOptions();
            PopulateRegistrationOptions(type, options);
            return ctx.AddTypeRaw(
                type: type,
                category: IRequirement.TypeCategory,
                options: options,
                extension: new RequirementTypeMetadata
                {
                    HandlerTypes = [..options.HandlerTypes]
                }
            );
        }

        public KafeType AddDiagnosticPayload<T>(DiagnosticPayloadRegistrationOptions? options = null)
            where T : IDiagnosticPayload
        {
            options ??= new DiagnosticPayloadRegistrationOptions();
            PopulateRegistrationOptions<T>(options);
            return ctx.AddTypeRaw(
                type: typeof(T),
                category: IDiagnosticPayload.TypeCategory,
                options: options,
                extension: CreateDiagnosticMetadata(
                    ApplyDiagnosticRegistrationOptions(DiagnosticDescriptor.FromPayloadType<T>(), options))
            );
        }

        public KafeType AddDiagnosticPayload(Type type, DiagnosticPayloadRegistrationOptions? options = null)
        {
            options ??= new DiagnosticPayloadRegistrationOptions();
            PopulateRegistrationOptions(type, options);
            return ctx.AddTypeRaw(
                type: type,
                category: IDiagnosticPayload.TypeCategory,
                options: options,
                extension: CreateDiagnosticMetadata(
                    ApplyDiagnosticRegistrationOptions(DiagnosticDescriptor.FromPayloadType(type), options))
            );
        }

        public KafeType AddShardPayload<T>(ShardPayloadRegistrationOptions? options = null)
            where T : IShardPayload
        {
            options ??= new ShardPayloadRegistrationOptions();
            PopulateRegistrationOptions<T>(options);
            return ctx.AddTypeRaw(
                type: typeof(T),
                category: IShardPayload.TypeCategory,
                options: options,
                extension: new ShardPayloadTypeMetadata
                {
                    AnalyzerTypes = [..options.AnalyzerTypes]
                }
            );
        }

        public KafeType AddShardPayload(Type type, ShardPayloadRegistrationOptions? options = null)
        {
            options ??= new ShardPayloadRegistrationOptions();
            PopulateRegistrationOptions(type, options);
            return ctx.AddTypeRaw(
                type: type,
                category: IShardPayload.TypeCategory,
                options: options,
                extension: new ShardPayloadTypeMetadata
                {
                    AnalyzerTypes = [..options.AnalyzerTypes]
                }
            );
        }

        public KafeType AddEntity<T>(EntityRegistrationOptions? options = null)
            where T : IEntity
        {
            options ??= new EntityRegistrationOptions();
            PopulateRegistrationOptions<T>(options);
            return ctx.AddTypeRaw(
                type: typeof(T),
                category: IEntity.TypeCategory,
                options: options,
                extension: null
            );
        }

        public KafeType AddEntity(Type type, EntityRegistrationOptions? options = null)
        {
            options ??= new EntityRegistrationOptions();
            PopulateRegistrationOptions(type, options);
            return ctx.AddTypeRaw(
                type: type,
                category: IEntity.TypeCategory,
                options: options,
                extension: null
            );
        }

        public KafeType AddShardLinkPayload<T>(ShardLinkRegistrationOptions? options = null)
            where T : IShardLinkPayload
        {
            options ??= new ShardLinkRegistrationOptions();
            PopulateRegistrationOptions<T>(options);
            return ctx.AddTypeRaw(
                type: typeof(T),
                category: IShardLinkPayload.TypeCategory,
                options: options,
                extension: null
            );
        }

        public KafeType AddShardLinkPayload(Type type, ShardLinkRegistrationOptions? options = null)
        {
            options ??= new ShardLinkRegistrationOptions();
            PopulateRegistrationOptions(type, options);
            return ctx.AddTypeRaw(
                type: type,
                category: IShardLinkPayload.TypeCategory,
                options: options,
                extension: null
            );
        }

        private KafeType AddTypeRaw(
            Type type,
            string category,
            KafeTypeRegistrationOptions options,
            KafeTypeMetadata? extension
        )
        {
            var typeName = options.Moniker;
            if (string.IsNullOrWhiteSpace(typeName))
            {
                typeName = Naming.ToDashCase(type.Name);
            }

            var kafeType = new KafeType(
                Mod: ctx.Name,
                Category: category,
                Moniker: typeName
            );

            var metadata = (extension ?? new KafeTypeMetadata()) with
            {
                DotnetType = type,
                DotnetTypeAliases = options.Aliases is ImmutableHashSet<Type>.Builder builder
                    ? builder.ToImmutable()
                    : options.Aliases.ToImmutableHashSet(),
                Title = options.Title,
                Converter = options.Converter
            };
            ctx.TypeRegistry.Register(kafeType, metadata);
            return kafeType;
        }
    }

    private static DiagnosticTypeMetadata CreateDiagnosticMetadata(DiagnosticDescriptor descriptor)
    {
        return new DiagnosticTypeMetadata
        {
            Description = descriptor.Description,
            MessageFormat = descriptor.MessageFormat,
            Severity = descriptor.Severity
        };
    }

    private static DiagnosticDescriptor ApplyDiagnosticRegistrationOptions(
        DiagnosticDescriptor descriptor,
        DiagnosticPayloadRegistrationOptions options
    )
    {
        return descriptor with
        {
            Moniker = options.Moniker ?? descriptor.Moniker,
            Title = options.Title ?? descriptor.Title,
            Description = options.Description ?? descriptor.Description,
            MessageFormat = options.MessageFormat ?? descriptor.MessageFormat
        };
    }

    private static void PopulateRegistrationOptions(Type type, KafeTypeRegistrationOptions options)
    {
        if (!type.IsAssignableTo(typeof(IKafeTypeMetadata)))
        {
            throw new ArgumentException(
                "Cannot populate KafeType metadata from a type that does not implement "
                + $"'{nameof(IKafeTypeMetadata)}'.",
                nameof(type)
            );
        }

        typeof(ModContextExtensions).GetMethod(
            name: nameof(PopulateRegistrationOptions),
            genericParameterCount: 1,
            bindingAttr: BindingFlags.NonPublic | BindingFlags.Static,
            types: [typeof(KafeTypeRegistrationOptions)]
        )!.MakeGenericMethod(type).Invoke(null, [options]);
    }

    private static void PopulateRegistrationOptions<T>(KafeTypeRegistrationOptions options)
        where T : IKafeTypeMetadata
    {
        options.Moniker ??= T.Moniker;
        options.Title ??= T.Title;
    }
}

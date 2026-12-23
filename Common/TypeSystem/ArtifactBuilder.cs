using System;
using System.Collections.Immutable;

namespace Kafe;

public sealed record ArtifactBuilder
{
    private readonly KafeObjectFactory kof;

    public ArtifactBuilder(KafeObjectFactory kof)
    {
        this.kof = kof;
        Id = Hrib.Empty;
        PropertiesBuilder = ImmutableDictionary.CreateBuilder<string, KafeObject>();
    }

    public Hrib Id { get; set; }

    public LocalizedString Name { get; set; } = LocalizedString.Empty;

    public ImmutableDictionary<string, KafeObject>.Builder PropertiesBuilder { get; }

    public DateTimeOffset? AddedOn { get; set; }

    public ArtifactBuilder SetProperty(string propertyName, object? value)
    {
        if (value is null)
        {
            return this;
        }

        PropertiesBuilder[propertyName] = kof.Wrap(value);
        return this;
    }
}

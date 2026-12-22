using Xunit;
using Xunit.Sdk;

namespace Kafe.Tests;

public sealed class TricklingApiFixture(IMessageSink diagnosticSink)
    : ApiFixture(diagnosticSink, "trickling")
{
}

[CollectionDefinition(Const.Collections.TricklingApi, DisableParallelization = true)]
public sealed class TricklingApiCollection : ICollectionFixture<TricklingApiFixture>
{
}

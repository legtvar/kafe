using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JasperFx.Events.Daemon;
using JasperFx.Events.Projections;
using Kafe.Data.Projections;
using Kafe.Legacy;
using Marten;
using Marten.Events.Daemon.Coordination;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using IProjectionCoordinator = Marten.Events.Daemon.Coordination.IProjectionCoordinator;

namespace Kafe.Benchmarks;

public static class ProjectionComparisonHost
{
    public const string Entity = "entity";
    public const string Trickling = "trickling";
    private static readonly TimeSpan RebuildTimeout = TimeSpan.FromHours(1);
    private static string? apiDirectory;

    private static string ApiDirectory => apiDirectory ??= FindApiDirectory();
    private static string TempDirectory { get; } = Path.Combine(Path.GetTempPath(), "kafe-projection-comparison");

    public static string ConnectionString(string model, string? database = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("KAFE_BENCH_CONNECTION")
                ?? "Host=localhost;Port=55433;Username=postgres;Password=postgres;Include Error Detail=true")
        {
            Database = database ?? (model == Entity ? "kafe_projection_entity" : "kafe_projection_trickling")
        };
        return builder.ConnectionString;
    }

    public static async Task<IHost> StartHostAsync(string model)
    {
        Directory.CreateDirectory(TempDirectory);
        var host = Api.Program.CreateHostBuilder([])
            .UseEnvironment(Environments.Development)
            .UseContentRoot(ApiDirectory)
            .ConfigureAppConfiguration(configuration =>
            {
                configuration.AddJsonFile(Path.Combine(ApiDirectory, "appsettings.json"), optional: true);
                configuration.AddJsonFile(Path.Combine(ApiDirectory, "appsettings.local.json"), optional: true);
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:KAFE"] = ConnectionString(model),
                    ["ConnectionStrings:postgres"] = ConnectionString(model, "postgres"),
                    ["Storage:AllowSeedData"] = "false",
                    ["Storage:SecretsDirectory"] = Path.Combine(TempDirectory, "secrets"),
                    ["Storage:TempDirectory"] = Path.Combine(TempDirectory, "temp"),
                    ["Storage:ArchiveDirectory"] = Path.Combine(TempDirectory, "archive"),
                    ["Storage:GeneratedDirectory"] = Path.Combine(TempDirectory, "generated"),
                    ["VideoConversion:IsDry"] = "true",
                    ["Kestrel:Endpoints:Http:Url"] = "http://127.0.0.1:0",
                    ["Kestrel:Endpoints:Https:Url"] = "https://127.0.0.1:0"
                });
            })
            .ConfigureWebHost(web => web.UseUrls("http://127.0.0.1:0"))
            .ConfigureServices(services =>
            {
                var corrector = services.Where(descriptor =>
                    descriptor.ImplementationType == typeof(Corrector)
                    || descriptor.ImplementationFactory?.Method.ReturnType == typeof(Corrector)).ToArray();
                foreach (var descriptor in corrector)
                {
                    services.Remove(descriptor);
                }

                if (model == Trickling)
                {
                    services.ConfigureMarten(PermissionProjectionRegistration.UseTricklingProjection);
                }

                var daemons = services.Where(descriptor =>
                    descriptor.ServiceType == typeof(IHostedService)
                    && (descriptor.ImplementationType?.Namespace
                        ?? descriptor.ImplementationFactory?.Method.ReturnType.Namespace
                        ?? descriptor.ImplementationInstance?.GetType().Namespace)
                        ?.StartsWith("Kafe.", StringComparison.Ordinal) == true).ToArray();
                foreach (var daemon in daemons)
                {
                    services.Remove(daemon);
                }
            })
            .Build();
        await host.StartAsync();
        await host.Services.GetRequiredService<IProjectionCoordinator>().PauseAsync();
        return host;
    }

    public static async Task PrepareDatabaseAsync(string model)
    {
        using var host = await StartHostAsync(model);
        await RebuildDependentProjectionsAsync(host);

        // Corrections must see current documents. In particular, playlist and universal shard documents
        // are projection outputs, not event payloads that can be upcast on demand.
        var corrector = ActivatorUtilities.CreateInstance<Corrector>(host.Services);
        await corrector.Populate(host.Services.GetRequiredService<IDocumentStore>(), CancellationToken.None);
        await RebuildDependentProjectionsAsync(host);
    }

    public static async Task RebuildPermissionProjectionAsync(IHost host, string model)
    {
        var store = host.Services.GetRequiredService<IDocumentStore>();
        var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ProjectionComparison");
        using var daemon = await store.BuildProjectionDaemonAsync(logger: logger);
        if (model == Entity)
        {
            await daemon.RebuildProjectionAsync<EntityPermissionEventProjection>(RebuildTimeout, CancellationToken.None);
        }
        else
        {
            await daemon.RebuildProjectionAsync<TricklingPermissionEventProjection>(RebuildTimeout, CancellationToken.None);
        }
    }

    private static async Task RebuildDependentProjectionsAsync(IHost host)
    {
        var store = host.Services.GetRequiredService<IDocumentStore>();
        var names = ((DocumentStore)store).Options.Projections.All
            .Where(projection => projection.Lifecycle != ProjectionLifecycle.Live
                && projection.Name != typeof(EntityPermissionEventProjection).FullName
                && projection.Name != typeof(TricklingPermissionEventProjection).FullName)
            .Select(projection => projection.Name)
            .Distinct()
            .Order()
            .ToArray();
        var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ProjectionPreparation");
        using var daemon = await store.BuildProjectionDaemonAsync(logger: logger);
        foreach (var name in names)
        {
            await daemon.RebuildProjectionAsync(name, RebuildTimeout, CancellationToken.None);
        }
    }

    private static string FindApiDirectory()
    {
        var configured = Environment.GetEnvironmentVariable("KAFE_BENCH_REPOSITORY");
        if (configured is not null)
        {
            return Path.Combine(configured, "Api");
        }
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Api", "Kafe.Api.csproj")))
            {
                return Path.Combine(directory.FullName, "Api");
            }
        }
        throw new DirectoryNotFoundException(
            "Cannot locate the repository. Set KAFE_BENCH_REPOSITORY to its absolute path.");
    }
}

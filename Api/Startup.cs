using System.Security.Claims;
using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Media;
using Kafe.Legacy;
using Kafe.Mate;
using Kafe.Api.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Rewrite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Kafe.Api.Services;
using Asp.Versioning;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.Linq;
using System;
using System.IO;
using System.Collections.Immutable;
using System.Collections.Generic;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Kafe.Api.Options;
using Kafe.Data.Options;
using Kafe.Api.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Logging;
using Kafe.Data.Services;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using Serilog;
using OpenTelemetry.Resources;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Npgsql;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Kafe.Api.Middleware;
using Microsoft.AspNetCore.Localization;
using Kafe.Media.Services;
using Microsoft.AspNetCore.StaticFiles;
using Kafe.Api.Swagger;
using Microsoft.OpenApi;

namespace Kafe.Api;

public partial class Startup
{
    public IConfiguration Configuration { get; }
    public ApiOptions ApiOptions { get; }
    public IHostEnvironment Environment { get; }

    public Startup(IConfiguration configuration, IHostEnvironment environment)
    {
        Configuration = configuration;
        ApiOptions = Configuration.Get<ApiOptions>()!;
        Environment = environment;
    }

    public void ConfigureServices(IServiceCollection services)
    {
        IdentityModelEventSource.ShowPII = Environment.IsDevelopment();

        var otlpEndpoint = Configuration.GetValue<string>("Otlp:Endpoint") ?? "http://localhost:4317";
        var otlpName = Configuration.GetValue<string>("Otlp:Name") ?? "Kafe";
        Log.Logger.Information("OTLP: Endpoint={OtlpEndpoint}, Name={Name}", otlpEndpoint, otlpName);

        services.AddSerilog((sp, lc) => lc
            .ReadFrom.Configuration(Configuration)
            .ReadFrom.Services(sp)
            .Enrich.FromLogContext()
            .WriteTo.Console(Program.LogTemplate)
            .WriteTo.OpenTelemetry(options =>
                {
                    options.Endpoint = $"{otlpEndpoint}/v1/logs";
                    options.Protocol = Serilog.Sinks.OpenTelemetry.OtlpProtocol.Grpc;
                    options.ResourceAttributes = new Dictionary<string, object>
                    {
                        ["service.name"] = otlpName
                    };
                }
            )
        );
        services.AddSingleton<SmtpLogger>();

        services.AddHttpContextAccessor();

        services.AddAuthentication(o =>
                {
                    o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                    o.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                }
            )
            .AddCookie(
                CookieAuthenticationDefaults.AuthenticationScheme,
                o =>
                {
                    o.Events.OnRedirectToAccessDenied = c =>
                    {
                        c.Response.StatusCode = 403;
                        return Task.CompletedTask;
                    };
                    o.Events.OnRedirectToLogin = c =>
                    {
                        c.Response.StatusCode = 401;
                        return Task.CompletedTask;
                    };
                    o.AccessDeniedPath = "/error?title=403&detail='Access Denied'";
                }
            )
            .AddOpenIdConnect(
                OpenIdConnectDefaults.AuthenticationScheme,
                o =>
                {
                    o.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                    o.SignOutScheme = CookieAuthenticationDefaults.AuthenticationScheme;

                    var oidcConfig = Configuration.GetRequiredSection("Oidc").Get<OidcOptions>()
                        ?? throw new ArgumentException("OIDC is not configured well.");

                    o.Authority = oidcConfig.Authority;
                    o.ClientId = oidcConfig.ClientId;
                    o.ClientSecret = oidcConfig.ClientSecret;
                    o.RequireHttpsMetadata = oidcConfig.RequireHttpsMetadata;
                    o.ResponseType = OpenIdConnectResponseType.Code;
                    o.Scope.Add("openid");
                    o.Scope.Add("profile");
                    o.Scope.Add("email");
                    o.CallbackPath = new PathString("/signin-oidc");
                    o.SignedOutCallbackPath = new PathString("/signout-oidc");
                    o.SignedOutRedirectUri = ApiOptions.GetFrontEndRedirect("/");
                    o.RemoteSignOutPath = new PathString("/force-oidc-signout");
                    o.UsePkce = true;
                    // o.Prompt = "login";
                    // o.GetClaimsFromUserInfoEndpoint = true;
                    o.SaveTokens = true;

                    o.Events.OnRemoteFailure += c =>
                    {
                        var clientHost = Uri.TryCreate(c.Properties?.RedirectUri, UriKind.Absolute, out var redirect)
                            ? redirect.GetComponents(UriComponents.SchemeAndServer, UriFormat.Unescaped)
                            : null;
                        c.Response.Redirect(
                            $"{clientHost}/error?title=External Login Failed&detail={c.Failure?.Message}"
                        );
                        c.HandleResponse();
                        return Task.CompletedTask;
                    };

                    o.Events.OnTokenValidated += async c =>
                    {
                        if (c.Principal is null)
                        {
                            return;
                        }

                        var result = await c.HttpContext.RequestServices.GetRequiredService<AccountService>()
                            .AssociateExternalAccount(c.Principal);
                        if (result.HasError)
                        {
                            c.Fail(result.AsException());
                            return;
                        }

                        c.Principal = UserProvider.GetClaimsPrincipal(
                            account: result.Value,
                            authenticationScheme: c.Scheme.Name,
                            existing: c.Principal
                        );
                    };

                    o.Events.OnRedirectToIdentityProviderForSignOut += c =>
                    {
                        // Don't redirect to the ID provider if the  cookie was not provided by them.
                        if (c.HttpContext.User.Identity?.AuthenticationType
                            != OpenIdConnectDefaults.AuthenticationScheme)
                        {
                            c.Response.Redirect(c.HttpContext.GetFrontEndRedirect("/"));
                            c.HandleResponse();
                        }

                        return Task.CompletedTask;
                    };

                    Log.Logger.Information("OIDC: Authority={OidcAuthority}", oidcConfig.Authority);
                }
            );

        services.AddAuthorization(o =>
            {
                o.AddPolicy(EndpointPolicy.Read, b => b.AddRequirements(new PermissionRequirement(Permission.Read)));
                o.AddPolicy(EndpointPolicy.Write, b => b.AddRequirements(new PermissionRequirement(Permission.Write)));
                o.AddPolicy(
                    EndpointPolicy.Append,
                    b => b.AddRequirements(new PermissionRequirement(Permission.Append))
                );
                o.AddPolicy(
                    EndpointPolicy.Inspect,
                    b => b.AddRequirements(new PermissionRequirement(Permission.Inspect))
                );
                o.AddPolicy(
                    EndpointPolicy.ReadInspect,
                    b => b.AddRequirements(new PermissionRequirement(Permission.Read | Permission.Inspect))
                );
                o.AddPolicy(
                    EndpointPolicy.Review,
                    b => b.AddRequirements(new PermissionRequirement(Permission.Review))
                );
                o.AddPolicy(
                    EndpointPolicy.Administer,
                    b => b.AddRequirements(new PermissionRequirement(Permission.Administer))
                );
            }
        );

        ConfigureDataProtection(services);

        services.AddEndpointsApiExplorer();

        services.AddApiVersioning(o =>
            {
                o.ReportApiVersions = true;
                o.DefaultApiVersion = new ApiVersion(1);
            }
        );
        services.AddTransient<ISchemaGenerator, SeededSchemaGenerator>();
        services.AddSingleton<SeededSchemaOptions>();
        services.AddSwaggerGen();
        services.AddTransient<IConfigureOptions<SwaggerGenOptions>, ConfigureSwaggerOptions>();

        services.AddCors(o =>
            {
                o.AddDefaultPolicy(p =>
                    {
                        p.AllowAnyHeader();
                        p.AllowAnyMethod();
                        p.AllowCredentials();
                        p.SetIsOriginAllowedToAllowWildcardSubdomains();
                        p.SetIsOriginAllowed(s => GetLocalhostRegex().IsMatch(s));
                        p.WithOrigins(ApiOptions.AllowedOrigins.ToArray());
                    }
                );
            }
        );

        services.Configure<ForwardedHeadersOptions>(o =>
            {
                o.ForwardedHeaders = ForwardedHeaders.All;

                // Accept proxies at all local IPv4 addresses
                o.KnownNetworks.Add(
                    new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("192.168.0.0"), 16)
                );
                o.KnownNetworks.Add(
                    new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("172.16.0.0"), 12)
                );
                o.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(IPAddress.Parse("10.0.0.0"), 8));
            }
        );

        services.AddProblemDetails();

        // services.AddHttpLogging(o =>
        // {
        // });

        var pigeonsEndpoint = Configuration.GetValue<string>("Pigeons:Endpoint") ?? "http://localhost:8042";
        Log.Logger.Information("Pigeons: Endpoint={PigeonsEndpoint}", pigeonsEndpoint);
        services.AddHttpClient("Pigeons", client => { client.BaseAddress = new Uri(pigeonsEndpoint); });

        services.AddHttpClient();

        RegisterKafe(services);

        var otel = services.AddOpenTelemetry();
        otel.ConfigureResource(r => r
            .AddTelemetrySdk()
            .AddService(serviceName: otlpName)
        );
        otel.WithMetrics(m => m
            .AddRuntimeInstrumentation()
            .AddAspNetCoreInstrumentation()
            .AddMeter("Microsoft.AspNetCore.Hosting")
            .AddMeter("Microsoft.AspNetCore.Server.Kestrel")
            .AddOtlpExporter(o => { o.Endpoint = new Uri(otlpEndpoint); })
        );
        otel.WithTracing(t => t
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddSource(otlpName)
            .AddNpgsql()
            .AddOtlpExporter(o => { o.Endpoint = new Uri(otlpEndpoint); })
        );

        services.AddControllers();
        services.AddTransient<IConfigureOptions<MvcOptions>, ConfigureMvcOptions>();
        services.AddTransient<IConfigureOptions<JsonOptions>, ConfigureJsonOptions>();
        services.AddTransient<IConfigureOptions<ApiBehaviorOptions>, ConfigureApiBehaviorOptions>();

        services.AddExceptionHandler<KafeProblemDetailsExceptionHandler>();
        services.RemoveAll<IProblemDetailsWriter>();
        services.AddSingleton<IProblemDetailsWriter, KafeProblemDetailsWriter>();
        services.AddSingleton<IProblemDetailsService, KafeProblemDetailsService>();
        services.AddSingleton<ClacksMiddleware>();
    }

    public void Configure(IApplicationBuilder app)
    {
        PopulateMimeTypes(
            app.ApplicationServices.GetRequiredService<FileExtensionMimeMap>(),
            new FileExtensionContentTypeProvider()
        );

        app.UseMiddleware<ClacksMiddleware>();
        app.UseSecurityHeaders(ApiSecurityHeaders.Create());

        app.UseForwardedHeaders();

        app.UseHttpsRedirection();

        var apiOptions = app.ApplicationServices.GetRequiredService<IOptions<ApiOptions>>();
        app.UseRewriter(
            new RewriteOptions()
                .AddRewrite($"^{apiOptions.Value.AccountConfirmPath.Trim('/')}/(.*)$", "api/v1/tmp-account/$1", true)
        );

        app.UseRequestLocalization(o =>
            {
                var dataOptions = app.ApplicationServices.GetRequiredService<IOptions<DataOptions>>();
                o.AddSupportedCultures([.. dataOptions.Value.Languages]);
                o.DefaultRequestCulture = new RequestCulture(Const.InvariantCulture);
            }
        );

        app.UseRouting();

        app.UseExceptionHandler();

        // NB: Status code pages have to *after* routing so that an endpoints can opt out of them
        app.UseStatusCodePages();

        app.UseSerilogRequestLogging();

        // NB: Default files, static files, and Swagger UI are "preferred" over endpoints.
        app.UseDefaultFiles();
        app.UseStaticFiles();

        app.UseSwagger(o => o.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1);
        app.UseSwaggerUI();

        app.UseCors();

        app.UseAuthentication();
        app.Use(async (ctx, next) =>
            {
                var emailClaim = ctx.User.FindFirst(ClaimTypes.Email);
                if (emailClaim is null || string.IsNullOrEmpty(emailClaim.Value))
                {
                    await next();
                    return;
                }

                await ctx.RequestServices.GetRequiredService<UserProvider>().RefreshAccount();
                await next();
            }
        );

        app.UseAuthorization();

        app.UseEndpoints(e =>
            {
                e.MapControllers();
                e.MapSwagger();
            }
        );
    }

    private void RegisterKafe(IServiceCollection services)
    {
        services.AddKafe(
            Configuration,
            Environment,
            o =>
            {
                o.AddMod<CommonMod>();
                o.AddMod<DataMod>();
                o.AddMod<MediaMod>();
                o.AddMod<MateMod>();
                o.AddMod<LegacyMod>();
                o.AddMod<ApiMod>();

                services.AddOptions<StorageOptions>().Configure(o =>
                {
                    // NB: These settings below are legacy. Ideally, we would want just a flat structure but need to
                    //     make sure that it won't break our backups if we change it.
                    o.ShardDirectories[MediaMod.Types.Shard.Image] = "images";
                    o.ShardDirectories[MediaMod.Types.Shard.Media] = "videos";
                    o.ShardDirectories[MediaMod.Types.Shard.Subtitles] = "subtitles";
                    o.ShardDirectories[MateMod.Types.Shard.Blend] = "blends";
                    o.ShardDirectories[CommonMod.Types.Shard.Blob] = "blobs";
                });
            }
        );

        services.AddScoped<UserProvider>();

        services.AddScoped<IAuthorizationHandler, PermissionHandler>();

        services.AddSingleton<KafeProblemDetailsFactory>();
        services.AddSingleton<ProblemDetailsFactory>(sp => sp.GetRequiredService<KafeProblemDetailsFactory>());
        services.AddSingleton<IClientErrorFactory, KafeProblemDetailsClientErrorFactory>();

        services.AddOptions<ApiOptions>()
            .Bind(Configuration)
            .ValidateDataAnnotations()
            .ValidateOnStart()
            .Configure(o => { o.FrontEndUrl ??= o.BaseUrl; });
        services.AddOptions<EmailOptions>()
            .BindConfiguration("Email")
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<DataOptions>()
            .Bind(Configuration)
            .ValidateDataAnnotations()
            .ValidateOnStart()
            .Configure(o =>
                {
                    o.Languages = o.Languages.Select(l => l.ToLower()).ToList();

                    if (!o.Languages.Contains(Const.InvariantCultureCode))
                    {
                        o.Languages.Add(Const.InvariantCultureCode);
                    }

                    var twoLetterCodes = CultureInfo.GetCultures(CultureTypes.AllCultures)
                        .Select(c => c.TwoLetterISOLanguageName)
                        .ToImmutableHashSet();

                    var nonCultures = o.Languages.Except(twoLetterCodes).ToImmutableArray();
                    if (nonCultures.Length > 0)
                    {
                        throw new NotSupportedException(
                            "These languages are not valid two-letter ISO language codes: "
                            + string.Join(", ", nonCultures) + "."
                        );
                    }
                }
            );

        var emailServiceType = Configuration.GetSection("Email").Get<EmailOptions>()?.ServiceType
            ?? EmailOptions.EmailServiceType.Default;
        switch (emailServiceType)
        {
            case EmailOptions.EmailServiceType.Debug:
                services.AddSingleton<IEmailService, DebugEmailService>();
                break;
            case EmailOptions.EmailServiceType.Relayed:
                services.AddSingleton<IEmailService, RelayedEmailService>();
                break;
            case EmailOptions.EmailServiceType.Redirected:
                services.AddSingleton<DefaultEmailService>();
                services.AddSingleton<IEmailService, RedirectedEmailService>();
                break;
            default:
                services.AddSingleton<IEmailService, DefaultEmailService>();
                break;
        }
    }

    private void ConfigureDataProtection(IServiceCollection services)
    {
        var secretsDirPath = Configuration.GetRequiredSection("Storage").Get<StorageOptions>()?.SecretsDirectory;
        if (secretsDirPath is null)
        {
            throw new ArgumentException($"The {nameof(StorageOptions.SecretsDirectory)} is not set.");
        }

        var exeDir = new DirectoryInfo(Path.GetDirectoryName(typeof(Startup).Assembly.Location)!);
        if (!exeDir.Exists)
        {
            throw new InvalidOperationException("Could not find the executable's directory.");
        }

        var secretsFullPath = Path.Combine(exeDir.FullName, secretsDirPath);

        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(secretsFullPath));
    }

    private void PopulateMimeTypes(FileExtensionMimeMap map, FileExtensionContentTypeProvider provider)
    {
        foreach (var entry in provider.Mappings)
        {
            map.Add(entry.Key, entry.Value);
        }

        map.Add(Const.MatroskaFileExtension, Const.MatroskaMimeType);
        map.Add(".webm", "video/webm");
        map.Add(Const.MovFileExtension, Const.MovMimeType);
        map.Add(".srt", "application/x-subrip");
        map.Add(".vtt", "text/vtt");
    }

    [GeneratedRegex(@"^https?:\/\/localhost(?::\d+)?$")]
    private static partial Regex GetLocalhostRegex();
}

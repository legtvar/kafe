using Kafe;
using Kafe.Core;
using Kafe.Data;
using Kafe.Data.Options;
using Kafe.Data.Services;
using Kafe.Pigeons;
using Kafe.Pigeons.Endpoints;
using Kafe.Pigeons.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddKafe(builder.Configuration, builder.Environment, options => options.AddMod<CoreMod>());
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSingleton<PigeonsService>();
builder.Services.AddSingleton<StorageService>();
builder.Services.AddSingleton<IFindShardFile, LocalFindShardFile>();
builder.Services.AddOptions<StorageOptions>()
    .BindConfiguration("Storage")
    .ValidateDataAnnotations();
builder.WebHost.UseKestrel();

var app = builder.Build();

// Map endpoints
app.MapPigeonsEndpoint();

app.Logger.LogInformation(
    "Temp directory: {TempDirectory}",
    app.Configuration.GetValue<string>("Storage:TempDirectory")
);

app.Run();

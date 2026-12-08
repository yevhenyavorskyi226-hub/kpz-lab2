using Kpz.Lab2;
using Kpz.Lab2.Ado;
using Kpz.Lab2.Data;
using Kpz.Lab2.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddUserSecrets<Program>(optional: true);

var connectionString = builder.Configuration.GetConnectionString("KpzDb")
    ?? throw new InvalidOperationException("Connection string KpzDb is missing.");

// Фабрика контекстів: кожна операція створює короткоживучий DbContext,
// а для демо конкурентності можна відкрити два незалежні контексти.
builder.Services.AddDbContextFactory<KpzDbContext>(options => options
    .UseSqlServer(connectionString)
    .UseSeeding((context, _) => SeedData.Seed(context))
    .UseAsyncSeeding((context, _, ct) => SeedData.SeedAsync(context, ct)));

builder.Services.AddSingleton(new AdoClientRepository(connectionString));
builder.Services.AddSingleton(new AdoReportQueries(connectionString));
builder.Services.AddSingleton(sp => new AdoRequestCompletion(
    connectionString, sp.GetRequiredService<ILogger<AdoRequestCompletion>>()));
builder.Services.AddSingleton<EfCrudService>();
builder.Services.AddSingleton<EfRequestService>();
builder.Services.AddSingleton<EfQueries>();
builder.Services.AddSingleton(sp => ActivatorUtilities.CreateInstance<Demos>(sp, connectionString));

using var host = builder.Build();

// Ctrl+C скасовує поточну операцію через CancellationToken.
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var factory = host.Services.GetRequiredService<IDbContextFactory<KpzDbContext>>();
await using (var db = await factory.CreateDbContextAsync(cts.Token))
{
    await db.Database.MigrateAsync(cts.Token);
}

// Розділ демо — перший аргумент без "-" (dotnet run -- ado-tx); без аргументу — усі розділи.
var section = args.FirstOrDefault(a => !a.StartsWith('-'))?.ToLowerInvariant() ?? "all";

try
{
    await host.Services.GetRequiredService<Demos>().RunAsync(section, cts.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine("Операцію скасовано.");
}

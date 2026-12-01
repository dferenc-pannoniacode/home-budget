using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace HomeBudget.Budget;

internal static class BudgetServices
{
    public static void AddBudget(this WebApplicationBuilder builder)
    {
        var dataPath = Path.GetFullPath(builder.Configuration["Budget:DataPath"] ?? "data",
            builder.Environment.ContentRootPath);
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataPath, "budget.sqlite3"),
            ForeignKeys = true,
            DefaultTimeout = 10
        }.ToString();

        builder.Services.AddDataProtection().SetApplicationName("HomeBudget")
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataPath, "keys")));
        builder.Services.AddDbContextFactory<BudgetDb>(options => options.UseSqlite(connectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<BudgetClock>();
        builder.Services.AddSingleton(services => new BudgetStore(
            services.GetRequiredService<IDbContextFactory<BudgetDb>>(),
            services.GetRequiredService<BudgetClock>()));
        builder.Services.AddSingleton(new BudgetStorage(dataPath));
        builder.Services.AddHostedService<BookingWorker>();
    }
}

internal sealed class BudgetStorage(string dataPath)
{
    public async Task InitializeAsync(IDbContextFactory<BudgetDb> factory, CancellationToken ct)
    {
        Directory.CreateDirectory(dataPath);
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Database.MigrateAsync(ct);
    }
}

internal sealed class BookingWorker(
    BudgetStorage storage,
    IDbContextFactory<BudgetDb> factory,
    BudgetStore store,
    ILogger<BookingWorker> logger) : BackgroundService
{
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await storage.InitializeAsync(factory, cancellationToken);
        await store.BookDueAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await store.BookDueAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Automatsko knjiženje nije uspjelo. Slijedi novi pokušaj.");
            }
        }
    }
}

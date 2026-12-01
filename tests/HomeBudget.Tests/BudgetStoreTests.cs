using HomeBudget.Budget;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HomeBudget.Tests;

public sealed class BudgetStoreTests : IAsyncLifetime
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("home-budget-tests-");
    private readonly FrozenTimeProvider time = new();
    private readonly TestDbFactory factory;
    private readonly BudgetStore store;

    public BudgetStoreTests()
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory.FullName, "budget.sqlite3"),
            ForeignKeys = true,
            DefaultTimeout = 10,
            Pooling = false
        }.ToString();
        factory = new TestDbFactory(new DbContextOptionsBuilder<BudgetDb>()
            .UseSqlite(connectionString).UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options);
        store = new BudgetStore(factory, new BudgetClock(time));
    }

    public Task InitializeAsync() => new BudgetStorage(directory.FullName).InitializeAsync(factory, default);

    public Task DisposeAsync()
    {
        foreach (var file in directory.EnumerateFiles())
            file.Delete();
        directory.Delete();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task JanuaryBalanceAndCategoryTotalsDoNotCarryOverToFebruary()
    {
        time.SetDate(2026, 2, 1);
        var categories = await store.GetCategoriesAsync();
        Assert.Equal(11, categories.Count);
        var salary = Assert.Single(categories, c => c is { Kind: EntryKind.Income, Name: "Plaća" });

        await store.SaveEntryAsync(null, new(EntryKind.Income, 100_000, "Siječanjska plaća", salary.Id, null),
            new(2026, 1, 15));
        await store.SaveEntryAsync(null, new(EntryKind.Expense, 50_000, "Namirnice", null, "  Kućna   kupnja  "),
            new(2026, 1, 17));
        await store.SaveEntryAsync(null, new(EntryKind.Expense, 30_000, "Druga kupnja", null, "kućna kupnja"),
            new(2026, 1, 19));

        var january = await store.GetReportAsync(new(2026, 1, 20));
        Assert.Equal(new DateOnly(2026, 1, 1), january.Month);
        Assert.Equal(100_000, january.IncomeCents);
        Assert.Equal(80_000, january.ExpenseCents);
        Assert.Equal(20_000, january.BalanceCents);
        Assert.Equal(new CategoryTotal("Plaća", 100_000), Assert.Single(january.IncomeCategories));
        Assert.Equal(new CategoryTotal("Kućna kupnja", 80_000), Assert.Single(january.ExpenseCategories));
        Assert.Equal(3, january.Entries.Count);
        Assert.All(january.Entries, entry => Assert.Null(entry.ScheduledFor));
        Assert.Single(await store.GetCategoriesAsync(), c => c.Name == "Kućna kupnja");

        var february = await store.GetReportAsync(new(2026, 2, 1));
        Assert.Equal(0, february.IncomeCents);
        Assert.Equal(0, february.ExpenseCents);
        Assert.Equal(0, february.BalanceCents);
        Assert.Empty(february.Entries);
    }

    [Fact]
    public async Task ManualEditMovesEntryToNewMonthAndDeletionUpdatesThatReport()
    {
        time.SetDate(2026, 2, 3);
        var food = await CategoryAsync(EntryKind.Expense, "Hrana");
        var gifts = await CategoryAsync(EntryKind.Income, "Pokloni");
        await store.SaveEntryAsync(null, new(EntryKind.Expense, 1_000, "Stari opis", food, null),
            new(2026, 1, 31));
        var entry = Assert.Single((await store.GetReportAsync(new(2026, 1, 31))).Entries);

        var editedDate = new DateOnly(2026, 2, 2);
        await store.SaveEntryAsync(entry.Id, new(EntryKind.Income, 2_500, "Ispravljeni opis", gifts, null),
            editedDate);

        var saved = Assert.IsType<EntryRow>(await store.GetEntryAsync(entry.Id));
        Assert.Equal(new EntryRow(entry.Id, EntryKind.Income, 2_500, "Ispravljeni opis",
            gifts, "Pokloni", editedDate, null), saved);
        Assert.Empty((await store.GetReportAsync(new(2026, 1, 1))).Entries);
        Assert.Equal(2_500, (await store.GetReportAsync(editedDate)).BalanceCents);

        await store.DeleteEntryAsync(entry.Id);
        Assert.Null(await store.GetEntryAsync(entry.Id));
        var february = await store.GetReportAsync(editedDate);
        Assert.Empty(february.Entries);
        Assert.Equal(0, february.BalanceCents);
    }

    [Theory]
    [InlineData(2026, 28)]
    [InlineData(2028, 29)]
    public async Task PlanForDay31BooksOnLastFebruaryDayAndReturnsToDay31(int year, int lastDay)
    {
        time.SetDate(year, 1, 30);
        var income = new EntryInput(EntryKind.Income, 12_345, "Ponavljajući prihod", null, "Mjesečni prihod");
        await store.SavePlanAsync(null, income, new(year, 1, 31));
        var plan = Assert.Single(await store.GetPlansAsync());
        Assert.Equal(new DateOnly(year, 1, 31), plan.NextDue);
        Assert.Empty((await store.GetReportAsync(new(year, 1, 1))).Entries);

        time.SetDate(year, 2, lastDay - 1);
        Assert.Empty((await store.GetReportAsync(new(year, 2, 1))).Entries);
        Assert.Equal(new DateOnly(year, 2, lastDay), Assert.Single(await store.GetPlansAsync()).NextDue);

        time.SetDate(year, 2, lastDay);
        var february = Assert.Single((await store.GetReportAsync(new(year, 2, 1))).Entries);
        Assert.Equal(new DateOnly(year, 2, lastDay), february.BookedOn);
        Assert.Equal(february.BookedOn, february.ScheduledFor);
        Assert.Equal(12_345, february.AmountCents);
        Assert.Equal(new DateOnly(year, 3, 31), Assert.Single(await store.GetPlansAsync()).NextDue);

        time.SetDate(year, 3, 31);
        Assert.Equal(new DateOnly(year, 3, 31),
            Assert.Single((await store.GetReportAsync(new(year, 3, 1))).Entries).BookedOn);
    }

    [Fact]
    public async Task WorkerStartupBooksMissedOccurrencesIntoTheirOriginalMonths()
    {
        time.SetDate(2026, 1, 1);
        await store.SavePlanAsync(null, new(EntryKind.Expense, 6_000, "Internet", null, "Računi"),
            new(2026, 1, 31));
        time.SetDate(2026, 4, 17);
        var reopenedStore = new BudgetStore(factory, new BudgetClock(time));
        using var worker = new BookingWorker(new BudgetStorage(directory.FullName), factory, reopenedStore,
            NullLogger<BookingWorker>.Instance);
        await worker.StartAsync(default);
        await worker.StopAsync(default);

        // Check before requesting any report, which can run catch-up as well.
        await using var db = factory.CreateDbContext();
        var storedDates = await db.Entries.OrderBy(e => e.BookedOn).Select(e => e.BookedOn).ToArrayAsync();
        Assert.Equal(new DateOnly[] { new(2026, 1, 31), new(2026, 2, 28), new(2026, 3, 31) }, storedDates);
        Assert.Equal(-6_000, (await reopenedStore.GetReportAsync(new(2026, 3, 1))).BalanceCents);
        Assert.Empty((await reopenedStore.GetReportAsync(new(2026, 4, 1))).Entries);
        Assert.Equal(new DateOnly(2026, 4, 30), Assert.Single(await reopenedStore.GetPlansAsync()).NextDue);
    }

    [Fact]
    public async Task ConcurrentBookingCreatesOneOccurrenceAndDeletedOccurrenceStaysDeleted()
    {
        time.SetDate(2026, 1, 1);
        await store.SavePlanAsync(null, new(EntryKind.Expense, 17_950, "Pretplata", null, "Usluge"),
            new(2026, 1, 15));
        time.SetDate(2026, 1, 15);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            await start.Task;
            await store.BookDueAsync();
        })).ToArray();
        start.SetResult();
        await Task.WhenAll(attempts);

        var january = new DateOnly(2026, 1, 1);
        var booked = Assert.Single((await store.GetReportAsync(january)).Entries);
        await store.DeleteEntryAsync(booked.Id);

        time.SetDate(2026, 2, 15);
        var reopened = new BudgetStore(factory, new BudgetClock(time));
        await reopened.BookDueAsync();
        await reopened.BookDueAsync();
        Assert.Empty((await reopened.GetReportAsync(january)).Entries);
        var february = (await reopened.GetReportAsync(new(2026, 2, 1))).Entries;
        Assert.Equal(new DateOnly(2026, 2, 15), Assert.Single(february).ScheduledFor);

        await using var db = factory.CreateDbContext();
        Assert.Equal(2, await db.Executions.CountAsync());
    }

    [Fact]
    public async Task EditingAndStoppingPlanPreservesOccurrencesDueBeforeEachChange()
    {
        time.SetDate(2026, 1, 1);
        var original = new EntryInput(EntryKind.Expense, 5_000, "Stari plan", null, "Pretplate");
        await store.SavePlanAsync(null, original, new(2026, 1, 15));
        var plan = Assert.Single(await store.GetPlansAsync());

        time.SetDate(2026, 2, 15);
        var updated = new EntryInput(EntryKind.Income, 8_000, "Novi plan", null, "Povrati");
        await store.SavePlanAsync(plan.Id, updated, new(2026, 3, 20));
        var savedPlan = Assert.IsType<PlanRow>(await store.GetPlanAsync(plan.Id));
        Assert.Equal(new DateOnly(2026, 3, 20), savedPlan.NextDue);
        Assert.Equal(20, savedPlan.DayOfMonth);

        time.SetDate(2026, 3, 20);
        await store.StopPlanAsync(plan.Id);
        time.SetDate(2026, 4, 20);
        Assert.False(Assert.IsType<PlanRow>(await store.GetPlanAsync(plan.Id)).Active);

        foreach (var month in new[] { 1, 2 })
        {
            var old = Assert.Single((await store.GetReportAsync(new(2026, month, 1))).Entries);
            Assert.Equal(EntryKind.Expense, old.Kind);
            Assert.Equal(5_000, old.AmountCents);
            Assert.Equal("Stari plan", old.Description);
            Assert.Equal(new DateOnly(2026, month, 15), old.BookedOn);
        }
        var march = Assert.Single((await store.GetReportAsync(new(2026, 3, 1))).Entries);
        Assert.Equal(EntryKind.Income, march.Kind);
        Assert.Equal(8_000, march.AmountCents);
        Assert.Equal("Novi plan", march.Description);
        Assert.Equal(new DateOnly(2026, 3, 20), march.BookedOn);
        Assert.Empty((await store.GetReportAsync(new(2026, 4, 1))).Entries);
    }

    [Fact]
    public async Task BookingUsesMidnightInZagreb()
    {
        time.UtcNow = new(2026, 6, 30, 21, 59, 0, TimeSpan.Zero);
        await store.SavePlanAsync(null, new(EntryKind.Income, 3_000, "Ljetni prihod", null, "Povrati"),
            new(2026, 7, 1));
        await store.BookDueAsync();
        var july = new DateOnly(2026, 7, 1);
        Assert.Empty((await store.GetReportAsync(july)).Entries);

        time.UtcNow = time.UtcNow.AddMinutes(1);
        await store.BookDueAsync();
        Assert.Equal(july, Assert.Single((await store.GetReportAsync(july)).Entries).BookedOn);
    }

    private async Task<int> CategoryAsync(EntryKind kind, string name) =>
        Assert.Single(await store.GetCategoriesAsync(), c => c.Kind == kind && c.Name == name).Id;

    private sealed class TestDbFactory(DbContextOptions<BudgetDb> options) : IDbContextFactory<BudgetDb>
    {
        public BudgetDb CreateDbContext() => new(options);
    }

    private sealed class FrozenTimeProvider : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; }

        public override DateTimeOffset GetUtcNow() => UtcNow;

        public void SetDate(int year, int month, int day) =>
            UtcNow = new DateTimeOffset(year, month, day, 12, 0, 0, TimeSpan.Zero);
    }
}

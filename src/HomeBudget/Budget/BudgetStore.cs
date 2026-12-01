using Microsoft.EntityFrameworkCore;
using System.Text;

namespace HomeBudget.Budget;

public sealed class BudgetStore
{
    private static readonly DateOnly EarliestDate = new(1900, 1, 1);
    private static readonly DateOnly LatestDate = new(9998, 12, 31);
    private readonly IDbContextFactory<BudgetDb> dbFactory;
    private readonly BudgetClock clock;

    internal BudgetStore(IDbContextFactory<BudgetDb> dbFactory, BudgetClock clock)
    {
        this.dbFactory = dbFactory;
        this.clock = clock;
    }

    public async Task<MonthReport> GetReportAsync(DateOnly month, CancellationToken ct = default)
    {
        month = MonthOf(month);
        ValidateDate(month);
        await BookDueAsync(ct);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var next = month.AddMonths(1);
        var entries = await EntryRows(db.Entries
                .Where(e => e.BookedOn >= month && e.BookedOn < next)
                .OrderByDescending(e => e.BookedOn).ThenByDescending(e => e.Id))
            .ToListAsync(ct);

        CategoryTotal[] Group(EntryKind kind) => entries
            .Where(e => e.Kind == kind)
            .GroupBy(e => e.Category)
            .Select(g => new CategoryTotal(g.Key, g.Sum(e => e.AmountCents)))
            .OrderByDescending(c => c.AmountCents).ThenBy(c => c.Name)
            .ToArray();

        var income = Group(EntryKind.Income);
        var expense = Group(EntryKind.Expense);
        return new MonthReport(month, income.Sum(c => c.AmountCents), expense.Sum(c => c.AmountCents),
            entries, income, expense);
    }

    public async Task<IReadOnlyList<PlanRow>> GetPlansAsync(CancellationToken ct = default)
    {
        await BookDueAsync(ct);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await PlanRows(db.Plans.OrderByDescending(p => p.Active).ThenBy(p => p.NextDue)
            .ThenBy(p => p.Id)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CategoryOption>> GetCategoriesAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Categories.OrderBy(c => c.Id)
            .Select(c => new CategoryOption(c.Id, c.Kind, c.Name)).ToListAsync(ct);
    }

    public async Task<EntryRow?> GetEntryAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await EntryRows(db.Entries.Where(e => e.Id == id)).SingleOrDefaultAsync(ct);
    }

    public async Task<PlanRow?> GetPlanAsync(int id, CancellationToken ct = default)
    {
        await BookDueAsync(ct);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await PlanRows(db.Plans.Where(p => p.Id == id)).SingleOrDefaultAsync(ct);
    }

    public async Task SaveEntryAsync(int? id, EntryInput input, DateOnly date, CancellationToken ct = default)
    {
        ValidateDate(date);
        var description = ValidateInput(input);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (date > clock.Today)
            throw new BudgetValidationException("Za budući datum dodaj mjesečni plan.");

        var category = await ResolveCategoryAsync(db, input, ct);
        if (id is null)
        {
            db.Entries.Add(new BudgetEntry
            {
                AmountCents = input.AmountCents, Description = description, Category = category, BookedOn = date
            });
        }
        else
        {
            var entry = await db.Entries.AsTracking().SingleOrDefaultAsync(e => e.Id == id, ct)
                ?? throw new BudgetValidationException("Transakcija više nije dostupna.");
            entry.AmountCents = input.AmountCents;
            entry.Description = description;
            entry.Category = category;
            entry.BookedOn = date;
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task DeleteEntryAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var deleted = await db.Entries.Where(e => e.Id == id).ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw new BudgetValidationException("Transakcija više nije dostupna.");
    }

    public async Task SavePlanAsync(int? id, EntryInput input, DateOnly? date, CancellationToken ct = default)
    {
        var description = ValidateInput(input);
        if (date is { } selectedDate)
            ValidateDate(selectedDate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var today = clock.Today;
        var category = await ResolveCategoryAsync(db, input, ct);

        if (id is null)
        {
            var first = date ?? throw new BudgetValidationException("Odaberi datum prvog knjiženja.");
            var plan = new MonthlyPlan
            {
                AmountCents = input.AmountCents, Description = description, Category = category,
                DayOfMonth = first.Day, NextDue = first
            };
            db.Plans.Add(plan);
            BookPlan(db, plan, today);
        }
        else
        {
            var plan = await FindActivePlanAsync(db, id.Value, ct);
            BookPlan(db, plan, today);
            if (date is { } newDate)
            {
                if (newDate <= today)
                    throw new BudgetValidationException("Novi datum sljedećeg knjiženja mora biti u budućnosti.");
                if (MonthOf(newDate) <= plan.LastBookedMonth)
                    throw new BudgetValidationException("Za ovaj mjesec stavka je već knjižena. Odaberi kasniji mjesec.");
                plan.DayOfMonth = newDate.Day;
                plan.NextDue = newDate;
            }
            plan.AmountCents = input.AmountCents;
            plan.Description = description;
            plan.Category = category;
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task StopPlanAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var plan = await FindActivePlanAsync(db, id, ct);
        BookPlan(db, plan, clock.Today);
        plan.Active = false;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task BookDueAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var today = clock.Today;
        var due = db.Plans.Where(p => p.Active && p.NextDue <= today);
        if (!await due.AnyAsync(ct))
            return;

        // SQLite begins a write transaction here, so all readers of the cursor
        // that will advance it see the result of the previous writer.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var plans = await due.AsTracking().Include(p => p.Category).ToListAsync(ct);
        foreach (var plan in plans)
            BookPlan(db, plan, today);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static void BookPlan(BudgetDb db, MonthlyPlan plan, DateOnly today)
    {
        while (plan.NextDue <= today)
        {
            var due = plan.NextDue;
            var month = MonthOf(due);
            db.Executions.Add(new PlanExecution { Plan = plan, Month = month, BookedOn = due });
            db.Entries.Add(new BudgetEntry
            {
                AmountCents = plan.AmountCents, Description = plan.Description, Category = plan.Category,
                BookedOn = due, ScheduledFor = due
            });
            plan.LastBookedMonth = month;
            var nextMonth = month.AddMonths(1);
            var days = DateTime.DaysInMonth(nextMonth.Year, nextMonth.Month);
            plan.NextDue = nextMonth.AddDays(Math.Min(plan.DayOfMonth, days) - 1);
        }
    }

    private static async Task<MonthlyPlan> FindActivePlanAsync(BudgetDb db, int id, CancellationToken ct) =>
        await db.Plans.AsTracking().Include(p => p.Category)
            .SingleOrDefaultAsync(p => p.Id == id && p.Active, ct)
        ?? throw new BudgetValidationException("Aktivni plan više nije dostupan.");

    private static async Task<Category> ResolveCategoryAsync(BudgetDb db, EntryInput input, CancellationToken ct)
    {
        var categories = db.Categories.AsTracking().Where(c => c.Kind == input.Kind);
        if (input.NewCategoryName is not { } rawName)
            return await categories.SingleOrDefaultAsync(c => c.Id == input.CategoryId, ct)
                ?? throw new BudgetValidationException("Odaberi kategoriju za odabranu vrstu stavke.");

        var name = string.Join(' ', rawName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name.Length is < 1 or > 48)
            throw new BudgetValidationException("Unesi naziv kategorije do 48 znakova.");
        var key = name.Normalize(NormalizationForm.FormC).ToUpperInvariant();
        return await categories.SingleOrDefaultAsync(c => c.NameKey == key, ct)
            ?? db.Categories.Add(new Category { Kind = input.Kind, Name = name, NameKey = key }).Entity;
    }

    private static string ValidateInput(EntryInput input)
    {
        if (!Enum.IsDefined(input.Kind))
            throw new BudgetValidationException("Odaberi prihod ili rashod.");
        if (input.AmountCents is < 1 or > 99_999_999_999)
            throw new BudgetValidationException("Unesi pozitivan iznos do 999.999.999,99 €.");
        var description = input.Description.Trim();
        return description.Length is >= 1 and <= 160
            ? description
            : throw new BudgetValidationException("Unesi opis do 160 znakova.");
    }

    private static void ValidateDate(DateOnly date)
    {
        if (date < EarliestDate || date > LatestDate)
            throw new BudgetValidationException("Unesi datum između 1900. i 9998. godine.");
    }

    private static DateOnly MonthOf(DateOnly date) => new(date.Year, date.Month, 1);

    private static IQueryable<EntryRow> EntryRows(IQueryable<BudgetEntry> entries) => entries.Select(e =>
        new EntryRow(e.Id, e.Category.Kind, e.AmountCents, e.Description, e.CategoryId,
            e.Category.Name, e.BookedOn, e.ScheduledFor));

    private static IQueryable<PlanRow> PlanRows(IQueryable<MonthlyPlan> plans) => plans.Select(p =>
        new PlanRow(p.Id, p.Category.Kind, p.AmountCents, p.Description, p.CategoryId,
            p.Category.Name, p.DayOfMonth, p.NextDue, p.Active));
}

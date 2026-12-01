using Microsoft.EntityFrameworkCore;

namespace HomeBudget.Budget;

internal sealed class BudgetDb(DbContextOptions<BudgetDb> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<BudgetEntry> Entries => Set<BudgetEntry>();
    public DbSet<MonthlyPlan> Plans => Set<MonthlyPlan>();
    public DbSet<PlanExecution> Executions => Set<PlanExecution>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Category>().HasIndex(c => new { c.Kind, c.NameKey }).IsUnique();
        model.Entity<BudgetEntry>().HasIndex(e => new { e.BookedOn, e.Id });
        model.Entity<MonthlyPlan>().HasIndex(p => new { p.Active, p.NextDue });
        model.Entity<PlanExecution>().HasKey(e => new { e.PlanId, e.Month });
        model.Entity<Category>().HasData(
            DefaultCategories(1, EntryKind.Income, "Plaća", "Honorar", "Pokloni", "Ostali prihodi")
                .Concat(DefaultCategories(5, EntryKind.Expense, "Hrana", "Stanovanje", "Režije",
                    "Prijevoz", "Zdravlje", "Slobodno vrijeme", "Ostali rashodi")));
    }

    private static IEnumerable<Category> DefaultCategories(int firstId, EntryKind kind, params string[] names) =>
        names.Select((name, index) => new Category
        {
            Id = firstId + index,
            Kind = kind,
            Name = name,
            NameKey = name.ToUpperInvariant()
        });
}

internal sealed class Category
{
    public int Id { get; set; }
    public EntryKind Kind { get; set; }
    public required string Name { get; set; }
    public required string NameKey { get; set; }
}

internal sealed class BudgetEntry
{
    public int Id { get; set; }
    public long AmountCents { get; set; }
    public required string Description { get; set; }
    public int CategoryId { get; set; }
    public required Category Category { get; set; }
    public DateOnly BookedOn { get; set; }
    public DateOnly? ScheduledFor { get; set; }
}

internal sealed class MonthlyPlan
{
    public int Id { get; set; }
    public long AmountCents { get; set; }
    public required string Description { get; set; }
    public int CategoryId { get; set; }
    public required Category Category { get; set; }
    public int DayOfMonth { get; set; }
    public DateOnly NextDue { get; set; }
    public DateOnly? LastBookedMonth { get; set; }
    public bool Active { get; set; } = true;
}

internal sealed class PlanExecution
{
    public int PlanId { get; set; }
    public required MonthlyPlan Plan { get; set; }
    public DateOnly Month { get; set; }
    public DateOnly BookedOn { get; set; }
}

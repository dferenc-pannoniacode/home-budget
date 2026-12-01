namespace HomeBudget.Budget;

public enum EntryKind { Income, Expense }

public sealed record CategoryOption(int Id, EntryKind Kind, string Name);

public sealed record EntryRow(
    int Id, EntryKind Kind, long AmountCents, string Description, int CategoryId,
    string Category, DateOnly BookedOn, DateOnly? ScheduledFor);

public sealed record PlanRow(
    int Id, EntryKind Kind, long AmountCents, string Description, int CategoryId,
    string Category, int DayOfMonth, DateOnly NextDue, bool Active);

public sealed record CategoryTotal(string Name, long AmountCents);

public sealed record MonthReport(
    DateOnly Month, long IncomeCents, long ExpenseCents, IReadOnlyList<EntryRow> Entries,
    IReadOnlyList<CategoryTotal> IncomeCategories, IReadOnlyList<CategoryTotal> ExpenseCategories)
{
    public long BalanceCents => IncomeCents - ExpenseCents;
}

public sealed record EntryInput(
    EntryKind Kind, long AmountCents, string Description, int? CategoryId, string? NewCategoryName);

public sealed class BudgetValidationException(string message) : Exception(message);

public sealed class BudgetClock(TimeProvider timeProvider)
{
    private static readonly TimeZoneInfo Zagreb = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zagreb");

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), Zagreb).DateTime);
}

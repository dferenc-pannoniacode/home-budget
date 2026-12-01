using System.Globalization;
using HomeBudget.Budget;

namespace HomeBudget.Components.Shared;

internal static class BudgetText
{
    private static readonly CultureInfo Croatian = CultureInfo.GetCultureInfo("hr-HR");

    public static string Money(long cents) => (cents / 100m).ToString("N2", Croatian) + "\u00A0€";
    public static string InputAmount(long cents) => (cents / 100m).ToString("0.00", Croatian);
    public static string Month(DateOnly date) => Croatian.TextInfo.ToTitleCase(date.ToString("MMMM", Croatian)) + $" {date.Year}.";
    public static string Day(DateOnly date) => date.ToString("d. M. yyyy.", Croatian);
    public static string IsoDay(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string MonthKey(DateOnly date) => date.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    public static string ReportUrl(DateOnly date) => $"/izvjestaj?mjesec={MonthKey(date)}";
    public static string KindClass(EntryKind kind) => kind == EntryKind.Income ? "income" : "expense";
    public static string SignedAmount(EntryKind kind, long cents) => (kind == EntryKind.Income ? "+" : "−") + Money(cents);
}

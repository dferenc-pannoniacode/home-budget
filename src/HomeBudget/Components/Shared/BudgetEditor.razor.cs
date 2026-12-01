using System.Globalization;
using System.Text.RegularExpressions;
using HomeBudget.Budget;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace HomeBudget.Components.Shared;

public partial class BudgetEditor
{
    private const int NewCategory = -1;
    private static readonly DateOnly FirstAllowedDate = new(1900, 1, 1);
    private static readonly DateOnly LastAllowedDate = new(9998, 12, 31);

    [Parameter] public bool Planned { get; set; }
    [Parameter] public string? Kind { get; set; }
    [Parameter] public int? Id { get; set; }

    private sealed class EditorModel
    {
        public EntryKind Kind { get; set; }
        public string Amount { get; set; } = "";
        public string Description { get; set; } = "";
        public int? CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public DateOnly? Date { get; set; }
    }

    private EditorModel? model;
    private IReadOnlyList<CategoryOption> categories = [];
    private DateOnly? priorDate;
    private DateOnly? nextDue;
    private DateOnly? scheduledFor;
    private string? error;
    private bool saving;
    private bool missing;
    private bool confirmAction;

    private string Heading => (missing, Planned, Id, Kind) switch
    {
        (true, true, _, _) => "Plan nije pronađen",
        (true, false, _, _) => "Transakcija nije pronađena",
        (_, true, not null, _) => "Uredi mjesečni plan",
        (_, false, not null, _) => "Uredi transakciju",
        (_, true, _, "prihod") => "Planiraj prihod",
        (_, true, _, _) => "Planiraj rashod",
        (_, false, _, "prihod") => "Dodaj prihod",
        _ => "Dodaj rashod"
    };

    private string BackUrl => Planned ? "/planovi" : priorDate is { } date ? BudgetText.ReportUrl(date) : "/";
    private string RemoveLabel => Planned ? "Zaustavi plan" : "Obriši transakciju";
    private string DateLabel => Planned ? (Id is null ? "Datum prvog knjiženja" : "Novi datum sljedećeg knjiženja") : "Datum knjiženja";
    private string MinDate => BudgetText.IsoDay(Planned && Id is not null ? Clock.Today.AddDays(1) : FirstAllowedDate);
    private string MaxDate => BudgetText.IsoDay(Planned ? LastAllowedDate : Clock.Today);

    protected override async Task OnParametersSetAsync()
    {
        model = null;
        missing = false;
        confirmAction = false;
        priorDate = null;
        nextDue = null;
        scheduledFor = null;
        error = null;

        EditorModel loaded;
        if (Id is { } id && Planned)
        {
            if (await Store.GetPlanAsync(id) is not { Active: true } plan)
            {
                missing = true;
                return;
            }

            nextDue = plan.NextDue;
            loaded = new EditorModel
            {
                Amount = BudgetText.InputAmount(plan.AmountCents), CategoryId = plan.CategoryId,
                Description = plan.Description, Kind = plan.Kind
            };
        }
        else if (Id is { } entryId)
        {
            if (await Store.GetEntryAsync(entryId) is not { } entry)
            {
                missing = true;
                return;
            }

            priorDate = entry.BookedOn;
            scheduledFor = entry.ScheduledFor;
            loaded = new EditorModel
            {
                Amount = BudgetText.InputAmount(entry.AmountCents), CategoryId = entry.CategoryId,
                Description = entry.Description, Kind = entry.Kind, Date = entry.BookedOn
            };
        }
        else if (Kind is "prihod" or "rashod")
        {
            loaded = new EditorModel
            {
                Kind = Kind == "prihod" ? EntryKind.Income : EntryKind.Expense,
                Date = Clock.Today
            };
        }
        else
        {
            missing = true;
            return;
        }

        categories = await Store.GetCategoriesAsync();
        model = loaded;
    }

    private void ChangeKind()
    {
        if (model is not null)
        {
            model.CategoryId = null;
            model.CategoryName = null;
        }
    }

    private async Task SaveAsync(EditContext context)
    {
        if (saving || confirmAction || model is not { } input)
        {
            return;
        }

        saving = true;
        error = null;
        try
        {
            if (!await context.ValidateAsync())
            {
                error = "Provjeri datum knjiženja.";
                return;
            }

            var amount = input.Amount.Trim().Replace(',', '.');
            if (!Regex.IsMatch(amount, @"\A[0-9]{1,9}(\.[0-9]{1,2})?\z")
                || !decimal.TryParse(amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var euros)
                || euros <= 0)
            {
                error = "Unesi iznos veći od nule, s najviše dvije decimale.";
                return;
            }

            var newCategory = input.CategoryId == NewCategory;
            var values = new EntryInput(input.Kind, (long)(euros * 100), input.Description,
                newCategory ? null : input.CategoryId, newCategory ? input.CategoryName : null);

            if (Planned)
            {
                await Store.SavePlanAsync(Id, values, input.Date);
                Navigation.NavigateTo("/planovi", forceLoad: true);
            }
            else if (input.Date is { } date)
            {
                await Store.SaveEntryAsync(Id, values, date);
                var todaysMonth = BudgetText.MonthKey(Clock.Today);
                var newCurrentEntry = Id is null && BudgetText.MonthKey(date) == todaysMonth;
                Navigation.NavigateTo(newCurrentEntry ? "/" : BudgetText.ReportUrl(date), forceLoad: true);
            }
            else
            {
                error = "Unesi datum knjiženja.";
            }
        }
        catch (BudgetValidationException exception)
        {
            error = exception.Message;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Saving the budget item failed");
            error = "Spremanje nije uspjelo. Pokušaj ponovno.";
        }
        finally
        {
            saving = false;
        }
    }

    private async Task RemoveAsync()
    {
        if (saving || !confirmAction || Id is not { } id)
        {
            return;
        }

        saving = true;
        error = null;
        try
        {
            if (Planned)
            {
                await Store.StopPlanAsync(id);
            }
            else
            {
                await Store.DeleteEntryAsync(id);
            }

            Navigation.NavigateTo(BackUrl, forceLoad: true);
        }
        catch (BudgetValidationException exception)
        {
            error = exception.Message;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Removing the budget item failed");
            error = "Promjena nije spremljena. Pokušaj ponovno.";
        }
        finally
        {
            saving = false;
        }
    }
}

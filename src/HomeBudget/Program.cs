using HomeBudget.Budget;
using HomeBudget.Components;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.AddBudget();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/greska", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();
app.MapStaticAssets();
app.MapGet("/zdravlje", () => Results.Text("OK"));
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

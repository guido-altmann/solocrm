namespace SoloCrm.E2ETests;

/// <summary>Recurring UI steps, expressed with roles and labels only (no MudBlazor CSS classes, ADR-019).</summary>
public static class Ui
{
    public static ILocator MainContent(this IPage page) => page.GetByRole(AriaRole.Main);

    public static ILocator ModalDialog(this IPage page) => page.GetByRole(AriaRole.Dialog);

    /// <summary>
    /// Picks an entry from a select or autocomplete popover, which MudBlazor renders outside the field (and outside a dialog).
    /// Matches by text: rich item templates (e.g. the organization type next to the name) are not part of the accessible name.
    /// </summary>
    public static Task ChooseOptionAsync(this IPage page, string text) =>
        page.GetByRole(AriaRole.Option).Filter(new() { HasText = text }).ClickAsync();

    public static async Task SelectAsync(this IPage page, ILocator scope, string label, string option)
    {
        await scope.GetByLabel(label, new() { Exact = true }).ClickAsync();
        await page.ChooseOptionAsync(option);
    }

    public static async Task CreateContactAsync(this IPage page, string firstName, string lastName)
    {
        await page.GotoInteractiveAsync("contacts");
        await page.MainContent().GetByRole(AriaRole.Button, new() { Name = "Neuer Kontakt" }).ClickAsync();
        var dialog = page.ModalDialog();
        await dialog.GetByLabel("Vorname").FillAsync(firstName);
        await dialog.GetByLabel("Nachname").FillAsync(lastName);
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Speichern" }).ClickAsync();
        await Assertions.Expect(page.GetByText("Kontakt angelegt.")).ToBeVisibleAsync();
        await Assertions.Expect(dialog).ToHaveCountAsync(0);
    }
}

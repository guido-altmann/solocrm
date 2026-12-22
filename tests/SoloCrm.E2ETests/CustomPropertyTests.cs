namespace SoloCrm.E2ETests;

public sealed class CustomPropertyTests(E2EApp app) : E2ETest(app)
{
    [Fact]
    public async Task DefineSelectField_SetOnContact_FiltersContactList()
    {
        await Page.GotoInteractiveAsync("settings/fields");
        var section = Page.Locator("[data-section='properties-contact']");
        await section.GetByRole(AriaRole.Button, new() { Name = "Feld hinzufügen" }).ClickAsync();
        var dialog = Page.ModalDialog();
        await dialog.GetByLabel("Bezeichnung").FillAsync("Kundenstatus");
        await Page.SelectAsync(dialog, "Typ", "Auswahlliste");
        // A select list starts with one empty option; the second row appears after a circuit round trip.
        var options = dialog.GetByRole(AriaRole.Textbox, new() { Name = "Option" });
        await options.Nth(0).FillAsync("Bestandskunde");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Option hinzufügen" }).ClickAsync();
        await Assertions.Expect(options).ToHaveCountAsync(2);
        await options.Nth(1).FillAsync("Interessent");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Speichern" }).ClickAsync();
        await Assertions.Expect(section.GetByText("Kundenstatus", new() { Exact = true })).ToBeVisibleAsync();

        await Page.CreateContactAsync("Lotte", "Brennecke");
        await Page.CreateContactAsync("Jonas", "Harkort");
        await Page.MainContent().GetByRole(AriaRole.Link, new() { Name = "Lotte Brennecke" }).ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Kundenstatus bearbeiten" }).ClickAsync();
        await Page.ChooseOptionAsync("Bestandskunde");
        await Assertions.Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Kundenstatus bearbeiten" }))
            .ToContainTextAsync("Bestandskunde");

        await Page.GotoInteractiveAsync("contacts");
        var filter = Page.GetByTestId("property-filter");
        await Page.SelectAsync(filter, "Feld", "Kundenstatus");
        await Page.SelectAsync(filter, "Bedingung", "Bestandskunde");

        await Assertions.Expect(Page.MainContent().GetByRole(AriaRole.Link, new() { Name = "Lotte Brennecke" })).ToBeVisibleAsync();
        await Assertions.Expect(Page.MainContent().GetByRole(AriaRole.Link, new() { Name = "Jonas Harkort" })).ToHaveCountAsync(0);
    }
}

namespace SoloCrm.E2ETests;

public sealed class OrganizationTests(E2EApp app) : E2ETest(app)
{
    [Fact]
    public async Task CreateOrganization_AssignedToNewContact_ShowsOnBothDetailPages()
    {
        await Page.GotoInteractiveAsync("organizations");
        await Page.MainContent().GetByRole(AriaRole.Button, new() { Name = "Neue Organisation" }).ClickAsync();
        var dialog = Page.ModalDialog();
        await dialog.GetByLabel("Name").FillAsync("Brightwater Analytics");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Speichern" }).ClickAsync();
        await Assertions.Expect(Page.GetByText("Organisation angelegt.")).ToBeVisibleAsync();

        await Page.GotoInteractiveAsync("contacts");
        await Page.MainContent().GetByRole(AriaRole.Button, new() { Name = "Neuer Kontakt" }).ClickAsync();
        dialog = Page.ModalDialog();
        await dialog.GetByLabel("Vorname").FillAsync("Ida");
        await dialog.GetByLabel("Nachname").FillAsync("Lindqvist");
        await dialog.GetByLabel("Organisation").FillAsync("Brightwater");
        await Page.ChooseOptionAsync("Brightwater Analytics");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Speichern" }).ClickAsync();
        await Assertions.Expect(Page.GetByText("Kontakt angelegt.")).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Link, new() { Name = "Ida Lindqvist" }).ClickAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Ida Lindqvist" })).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Link, new() { Name = "Brightwater Analytics" }).ClickAsync();

        await Assertions.Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Brightwater Analytics" })).ToBeVisibleAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Ida Lindqvist" })).ToBeVisibleAsync();
    }
}

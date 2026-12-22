namespace SoloCrm.E2ETests;

public sealed class ApiKeyTests(E2EApp app) : E2ETest(app)
{
    [Fact]
    public async Task CreateApiKey_ShownOnceAndCopied_AuthenticatesApi()
    {
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"], new() { Origin = App.BaseUrl });
        await Page.GotoInteractiveAsync("settings/api");
        await Page.GetByLabel("Neuer API-Key").FillAsync("n8n-e2e");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Erzeugen" }).ClickAsync();

        var dialog = Page.ModalDialog();
        var key = await dialog.GetByRole(AriaRole.Textbox, new() { Name = "API-Key" }).InputValueAsync();
        key.Should().NotBeNullOrWhiteSpace();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "In die Zwischenablage kopieren" }).ClickAsync();
        await Assertions.Expect(Page.GetByText("In die Zwischenablage kopiert.")).ToBeVisibleAsync();
        (await Page.EvaluateAsync<string>("() => navigator.clipboard.readText()")).Should().Be(key);
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Fertig" }).ClickAsync();

        // Only a masked form stays on the page, also after a reload.
        await Assertions.Expect(Page.GetByRole(AriaRole.Cell, new() { Name = "n8n-e2e", Exact = true })).ToBeVisibleAsync();
        await Assertions.Expect(Page.GetByText(key)).ToHaveCountAsync(0);
        await Page.GotoInteractiveAsync("settings/api");
        await Assertions.Expect(Page.GetByRole(AriaRole.Cell, new() { Name = "n8n-e2e", Exact = true })).ToBeVisibleAsync();
        (await Page.ContentAsync()).Should().NotContain(key);

        var response = await Page.APIRequest.GetAsync("api/v1/contacts", new()
        {
            Headers = new Dictionary<string, string> { ["X-Api-Key"] = key },
        });
        response.Status.Should().Be(200);
    }
}

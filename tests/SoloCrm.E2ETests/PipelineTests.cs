namespace SoloCrm.E2ETests;

public sealed class PipelineTests(E2EApp app) : E2ETest(app)
{
    [Fact]
    public async Task CreateOpportunity_DraggedToNextStage_StaysThereAfterReload()
    {
        await Page.GotoInteractiveAsync("pipeline");
        await Page.MainContent().GetByRole(AriaRole.Button, new() { Name = "Neue Anfrage" }).ClickAsync();
        var dialog = Page.ModalDialog();
        await dialog.GetByLabel("Titel").FillAsync("Plattformmigration Kassensystem");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Speichern" }).ClickAsync();
        await Assertions.Expect(Page.GetByText("Anfrage angelegt.")).ToBeVisibleAsync();

        var card = Card(Stage("Neu"));
        await Assertions.Expect(card).ToBeVisibleAsync();
        await card.DragToAsync(Stage("Beworben"));

        await Assertions.Expect(Card(Stage("Beworben"))).ToBeVisibleAsync();
        await Page.GotoInteractiveAsync("pipeline");
        await Assertions.Expect(Card(Stage("Beworben"))).ToBeVisibleAsync();
        await Assertions.Expect(Card(Stage("Neu"))).ToHaveCountAsync(0);
    }

    private ILocator Stage(string name) => Page.GetByRole(AriaRole.Region, new() { Name = name, Exact = true });

    private static ILocator Card(ILocator stage) =>
        stage.GetByTestId("pipeline-card").Filter(new() { HasText = "Plattformmigration Kassensystem" });
}

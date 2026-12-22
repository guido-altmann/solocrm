namespace SoloCrm.E2ETests;

public sealed class CalendarFeedTests(E2EApp app) : E2ETest(app)
{
    [Fact]
    public async Task SetUpCalendarFeed_LinkDownloadsIcsWithDueTask()
    {
        await Page.GotoInteractiveAsync("");
        await Page.MainContent().GetByRole(AriaRole.Button, new() { Name = "Neue Aufgabe" }).ClickAsync();
        var dialog = Page.ModalDialog();
        await dialog.GetByLabel("Aufgabe").FillAsync("Angebot an Hafenkontor nachfassen");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Morgen" }).ClickAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Speichern" }).ClickAsync();
        await Assertions.Expect(Page.GetByText("Aufgabe angelegt.")).ToBeVisibleAsync();

        await Page.GotoInteractiveAsync("settings/integrations");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Feed einrichten" }).ClickAsync();
        dialog = Page.ModalDialog();
        var feedUrl = await dialog.GetByRole(AriaRole.Textbox, new() { Name = "Feed-Link" }).InputValueAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Fertig" }).ClickAsync();

        // A calendar is not rendered by the browser: opening the link starts a download.
        var downloadTask = Page.WaitForDownloadAsync();
        await Page.EvaluateAsync("url => { window.location.href = url; }", feedUrl);
        var download = await downloadTask;
        var path = await download.PathAsync();
        var ics = await File.ReadAllTextAsync(path, Ct);

        ics.Should().StartWith("BEGIN:VCALENDAR").And.Contain("SUMMARY:Angebot an Hafenkontor nachfassen");
    }
}

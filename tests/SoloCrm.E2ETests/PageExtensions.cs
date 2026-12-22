namespace SoloCrm.E2ETests;

public static class PageExtensions
{
    /// <summary>
    /// Navigates and waits until the circuit has rendered interactively (MainLayout sets data-interactive).
    /// Prerendered pages ignore clicks before that point.
    /// </summary>
    public static async Task GotoInteractiveAsync(this IPage page, string url)
    {
        await page.GotoAsync(url);
        await page.WaitForInteractiveAsync();
    }

    public static Task WaitForInteractiveAsync(this IPage page) =>
        page.Locator("[data-interactive='true']").WaitForAsync();
}

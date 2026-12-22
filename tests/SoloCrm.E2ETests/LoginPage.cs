namespace SoloCrm.E2ETests;

/// <summary>The static-rendered login form (no circuit, no data-interactive).</summary>
public static class LoginPage
{
    public static async Task SignInWithPasswordAsync(IPage page, string email, string password)
    {
        await page.GotoAsync("Account/Login");
        await page.GetByLabel("E-Mail").FillAsync(email);
        await page.GetByLabel("Passwort").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Anmelden", Exact = true }).ClickAsync();
    }
}

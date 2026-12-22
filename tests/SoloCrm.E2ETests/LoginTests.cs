using System.Text.RegularExpressions;

namespace SoloCrm.E2ETests;

public sealed partial class LoginTests(E2EApp app) : E2ETest(app, signedIn: false)
{
    [Fact]
    public async Task Login_WithPassword_RedirectsToTodayAndLogsOut()
    {
        await Page.GotoAsync("");
        await Assertions.Expect(Page).ToHaveURLAsync(LoginUrl());

        await LoginPage.SignInWithPasswordAsync(Page, CrmWebApplicationFactory.AdminEmail, CrmWebApplicationFactory.AdminPassword);
        await Page.WaitForInteractiveAsync();
        await Assertions.Expect(Page).ToHaveURLAsync(App.BaseUrl + "/");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Benutzermenü" }).ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Abmelden" }).ClickAsync();

        // Logout returns to the current page, which sends the now anonymous user to the login form.
        await Assertions.Expect(Page).ToHaveURLAsync(LoginUrl());
        await Page.GotoAsync("contacts");
        await Assertions.Expect(Page).ToHaveURLAsync(LoginUrl());
    }

    [GeneratedRegex("/Account/Login")]
    private static partial Regex LoginUrl();
}

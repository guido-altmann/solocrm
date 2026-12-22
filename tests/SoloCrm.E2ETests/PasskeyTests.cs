namespace SoloCrm.E2ETests;

// Own user and own client address: adding a passkey renews the security stamp (which would sign the shared admin out),
// and the three sign-in POSTs here would otherwise share the login rate limit with the rest of the run.
public sealed class PasskeyTests(E2EApp app) : E2ETest(app, signedIn: false, clientIp: "192.0.2.10")
{
    private const string Email = "passkey@example.test";
    private const string Password = "Passkey-Passw0rd!";

    [Fact]
    public async Task Login_WithRegisteredPasskey_SignsInWithoutPassword()
    {
        await App.CreateUserAsync(Email, Password);
        await AddVirtualAuthenticatorAsync();
        await LoginPage.SignInWithPasswordAsync(Page, Email, Password);
        await Page.WaitForInteractiveAsync();

        await Page.GotoAsync("Account/Manage/Passkeys");
        // Changing a sign-in factor asks for the password again first.
        await Page.GetByLabel("Passwort").FillAsync(Password);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Bestätigen" }).ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Passkey hinzufügen" }).ClickAsync();
        await Page.GetByLabel("Name").FillAsync("Virtueller Authenticator");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Speichern" }).ClickAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Cell, new() { Name = "Virtueller Authenticator" })).ToBeVisibleAsync();

        await Context.ClearCookiesAsync();
        // The login page offers passkeys via autofill (conditional mediation, SOL-37); the virtual authenticator
        // answers right away, so the page signs in without a click on „Mit Passkey anmelden“.
        await Page.GotoAsync("Account/Login");

        await Page.WaitForInteractiveAsync();
        await Assertions.Expect(Page).ToHaveURLAsync(App.BaseUrl + "/");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Benutzermenü" }).ClickAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Menu)).ToContainTextAsync(Email);
    }

    // Chromium's virtual authenticator answers WebAuthn like a platform authenticator with user verification.
    private async Task AddVirtualAuthenticatorAsync()
    {
        var cdp = await Context.NewCDPSessionAsync(Page);
        await cdp.SendAsync("WebAuthn.enable");
        await cdp.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new Dictionary<string, object>
            {
                ["protocol"] = "ctap2",
                ["transport"] = "internal",
                ["hasResidentKey"] = true,
                ["hasUserVerification"] = true,
                ["isUserVerified"] = true,
                ["automaticPresenceSimulation"] = true,
            },
        });
    }
}

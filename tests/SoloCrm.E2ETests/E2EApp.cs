using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using SoloCrm.Infrastructure.Identity;

[assembly: AssemblyFixture(typeof(SoloCrm.E2ETests.E2EApp))]
// One app, one browser and one signed-in session for the whole run; parallel tests would only add flakiness.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace SoloCrm.E2ETests;

/// <summary>
/// Hosts the app on real Kestrel against a Testcontainers database, launches headless Chromium
/// and signs the admin in once, so the login rate limit (5 per minute) is never hit (ADR-019).
/// </summary>
public sealed class E2EApp : IAsyncLifetime
{
    private readonly PostgresFixture _postgres = new();
    private CrmWebApplicationFactory? _factory;
    private IPlaywright? _playwright;

    public string BaseUrl { get; private set; } = "";

    public IBrowser Browser { get; private set; } = null!;

    public IServiceProvider Services => _factory!.Services;

    /// <summary>Cookies of the signed-in admin, captured once per run.</summary>
    public string AdminStorageState { get; private set; } = "";

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await _postgres.InitializeAsync();
        var connectionString = await CrmWebApplicationFactory.CreateDatabaseAsync(_postgres, ct);

        _factory = new CrmWebApplicationFactory(
            connectionString, CrmWebApplicationFactory.AdminEmail, CrmWebApplicationFactory.AdminPassword);
        _factory.UseKestrel(0);
        _factory.StartServer();
        var address = _factory.Services.GetRequiredService<IServer>().Features
            .GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        // WebAuthn rejects IP addresses as relying party; localhost is a valid domain and a secure context.
        BaseUrl = new UriBuilder(address) { Host = "localhost" }.Uri.GetLeftPart(UriPartial.Authority);

        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync(new() { Headless = true });

        AdminStorageState = await SignInAdminAsync();
    }

    /// <param name="signedIn">Starts with the admin's cookies.</param>
    /// <param name="clientIp">
    /// Poses as another client via X-Forwarded-For (loopback is a trusted proxy), which gets its own login rate limit budget.
    /// </param>
    public Task<IBrowserContext> NewContextAsync(bool signedIn, string? clientIp = null) => Browser.NewContextAsync(new()
    {
        BaseURL = BaseUrl,
        Locale = "de-DE",
        TimezoneId = "Europe/Berlin",
        StorageState = signedIn ? AdminStorageState : null,
        ExtraHTTPHeaders = clientIp is null ? null : new Dictionary<string, string> { ["X-Forwarded-For"] = clientIp },
    });

    /// <summary>Adds a confirmed user, for tests that change sign-in factors and would sign the shared admin out.</summary>
    public async Task CreateUserAsync(string email, string password)
    {
        await using var scope = Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var result = await users.CreateAsync(new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true }, password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }

    private async Task<string> SignInAdminAsync()
    {
        await using var context = await NewContextAsync(signedIn: false);
        var page = await context.NewPageAsync();
        await LoginPage.SignInWithPasswordAsync(page, CrmWebApplicationFactory.AdminEmail, CrmWebApplicationFactory.AdminPassword);
        await page.WaitForInteractiveAsync();
        return await context.StorageStateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (Browser is not null)
        {
            await Browser.DisposeAsync();
        }

        _playwright?.Dispose();

        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        await _postgres.DisposeAsync();
    }
}

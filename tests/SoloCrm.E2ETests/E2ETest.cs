namespace SoloCrm.E2ETests;

/// <summary>
/// Base class for browser tests: a fresh context per test, signed in unless a test opts out,
/// with a Playwright trace that is kept only when the test fails (ADR-019).
/// </summary>
[Trait("Category", "Integration")]
[Trait("Category", "E2E")]
public abstract class E2ETest(E2EApp app, bool signedIn = true, string? clientIp = null) : IAsyncLifetime
{
    protected E2EApp App { get; } = app;

    protected IBrowserContext Context { get; private set; } = null!;

    protected IPage Page { get; private set; } = null!;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    public virtual async ValueTask InitializeAsync()
    {
        Context = await App.NewContextAsync(signedIn, clientIp);
        await Context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true, Sources = false });
        Page = await Context.NewPageAsync();
    }

    public virtual async ValueTask DisposeAsync()
    {
        var failed = TestContext.Current.TestState?.Result is TestResult.Failed;
        await Context.Tracing.StopAsync(failed ? new() { Path = TracePath() } : null);
        await Context.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    private static string TracePath()
    {
        var test = TestContext.Current.Test?.TestDisplayName ?? Guid.NewGuid().ToString("N");
        var name = string.Concat(test.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        return Path.Combine(ResultsDirectory(), "playwright", $"{name}.zip");
    }

    // TestResults/ at the repository root, where CI collects test artifacts.
    private static string ResultsDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SoloCrm.sln")))
            {
                return Path.Combine(dir.FullName, "TestResults");
            }
        }

        return Path.Combine(AppContext.BaseDirectory, "TestResults");
    }
}

using System.Text.RegularExpressions;

namespace SoloCrm.E2ETests;

public sealed partial class ContactTests(E2EApp app) : E2ETest(app)
{
    [Fact]
    public async Task CreateContact_FoundViaGlobalSearch_OpensDetailPage()
    {
        await Page.CreateContactAsync("Margarete", "Quellmann");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Suchen (Strg+K)" }).ClickAsync();
        await Page.GetByRole(AriaRole.Combobox, new() { Name = "Suchen oder Befehl eingeben" }).FillAsync("Quellmann");
        await Page.GetByRole(AriaRole.Option, new() { Name = "Margarete Quellmann" }).ClickAsync();

        await Assertions.Expect(Page).ToHaveURLAsync(ContactUrl());
        await Assertions.Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Margarete Quellmann" })).ToBeVisibleAsync();
    }

    [GeneratedRegex("/contacts/[0-9a-f-]{36}$")]
    private static partial Regex ContactUrl();
}

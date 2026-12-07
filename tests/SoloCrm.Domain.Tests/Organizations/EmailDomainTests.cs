using SoloCrm.Domain.Organizations;

namespace SoloCrm.Domain.Tests.Organizations;

public sealed class EmailDomainTests
{
    [Theory]
    [InlineData("anna@acme.de", "acme.de")]
    [InlineData(" Anna@ACME-Consulting.de ", "acme-consulting.de")]
    [InlineData("anna@www.acme.de", "acme.de")]
    [InlineData("anna@mail.acme.co.uk", "mail.acme.co.uk")]
    public void TryGetCompanyDomain_CompanyAddress_ReturnsDomain(string email, string expected)
    {
        EmailDomain.TryGetCompanyDomain(email, out var domain).Should().BeTrue();
        domain.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("anna")]
    [InlineData("anna@")]
    [InlineData("@acme.de")]
    [InlineData("anna@localhost")]
    [InlineData("anna@192.168.1.1")]
    [InlineData("anna@acme.de/path")]
    public void TryGetCompanyDomain_InvalidAddress_ReturnsFalse(string? email)
    {
        EmailDomain.TryGetCompanyDomain(email, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("anna@gmail.com")]
    [InlineData("anna@GMX.de")]
    [InlineData("anna@web.de")]
    [InlineData("anna@t-online.de")]
    [InlineData("anna@outlook.com")]
    public void TryGetCompanyDomain_FreeMailAddress_ReturnsFalse(string email)
    {
        EmailDomain.TryGetCompanyDomain(email, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("https://acme.de", "acme.de")]
    [InlineData("https://www.acme.de/impressum", "acme.de")]
    [InlineData("http://acme.de:8080", "acme.de")]
    [InlineData(null, null)]
    [InlineData("not a url", null)]
    public void HostOfWebsite_Website_ReturnsHostWithoutWww(string? website, string? expected)
    {
        EmailDomain.HostOfWebsite(website).Should().Be(expected);
    }

    [Theory]
    [InlineData("acme.de", "Acme")]
    [InlineData("acme-consulting.de", "Acme Consulting")]
    [InlineData("mail.acme.de", "Acme")]
    [InlineData("acme.co.uk", "Acme")]
    [InlineData("xn--mller-kva.de", "Müller")]
    [InlineData("42.de", "42")]
    public void DeriveOrganizationName_Domain_ReturnsReadableName(string domain, string expected)
    {
        EmailDomain.DeriveOrganizationName(domain).Should().Be(expected);
    }

    [Theory]
    [InlineData("acme.de", "acme.de", true)]
    [InlineData("mail.acme.de", "acme.de", true)]
    [InlineData("acme.de", "mail.acme.de", false)]
    [InlineData("notacme.de", "acme.de", false)]
    [InlineData("acme.de", null, false)]
    public void BelongsTo_DomainAndWebsiteHost_MatchesSameDomainOrSubdomain(string domain, string? websiteHost, bool expected)
    {
        EmailDomain.BelongsTo(domain, websiteHost).Should().Be(expected);
    }

    [Theory]
    [InlineData("acme.de", "acme.de")]
    [InlineData("mail.acme.de", "acme.de")]
    [InlineData("de.acme.co.uk", "acme.co.uk")]
    [InlineData("acme.co.uk", "acme.co.uk")]
    public void RegistrableDomain_Domain_DropsSubdomains(string domain, string expected)
    {
        EmailDomain.RegistrableDomain(domain).Should().Be(expected);
    }

    [Fact]
    public void WebsiteOf_Subdomain_UsesRegistrableDomain()
    {
        EmailDomain.WebsiteOf("de.acme.com").Should().Be("https://acme.com");
    }

    [Fact]
    public void DeriveOrganizationName_LabelWithoutWords_FallsBackToTheDomainWithinTheMaximumLength()
    {
        var domain = string.Join('.', Enumerable.Repeat(new string('a', 60), 4)) + ".---.de";

        var name = EmailDomain.DeriveOrganizationName(domain);

        name.Should().Be("---.de");
        name.Length.Should().BeLessThanOrEqualTo(Organization.NameMaxLength);
    }

    [Fact]
    public void WebsiteOf_Domain_IsNormalizedWebsite()
    {
        var website = EmailDomain.WebsiteOf("acme.de");

        Website.TryNormalize(website, out var normalized).Should().BeTrue();
        normalized.Should().Be(website);
    }
}

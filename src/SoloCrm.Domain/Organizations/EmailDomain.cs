using System.Globalization;

namespace SoloCrm.Domain.Organizations;

/// <summary>
/// Derives the organization of a contact from the domain of its e-mail address (SOL-47): free-mail domains are ignored,
/// existing organizations are found by the host of their website, and a new one gets a name derived from the domain.
/// </summary>
public static class EmailDomain
{
    /// <summary>
    /// Mail providers for private addresses. Their domain says nothing about an employer. Maintained by hand; a missing
    /// entry only means the dialog offers an organization the user unticks.
    /// </summary>
    private static readonly HashSet<string> FreeMailDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "aol.com", "aol.de", "arcor.de", "bluewin.ch", "email.de", "freenet.de", "gmail.com", "gmx.at", "gmx.ch",
        "gmx.com", "gmx.de", "gmx.net", "googlemail.com", "hotmail.com", "hotmail.de", "icloud.com", "kabelmail.de",
        "live.com", "live.de", "mac.com", "mail.de", "mail.ru", "mailbox.org", "me.com", "msn.com", "online.de",
        "outlook.com", "outlook.de", "pm.me", "posteo.de", "posteo.net", "proton.me", "protonmail.com", "t-online.de",
        "tuta.io", "tutanota.com", "tutanota.de", "vodafone.de", "web.de", "yahoo.com", "yahoo.de", "yandex.com",
        "yandex.ru", "ymail.com", "1und1.de",
    };

    /// <summary>Two-part public suffixes, so that the name of „acme.co.uk“ is „Acme“ and not „Co“.</summary>
    private static readonly HashSet<string> TwoPartSuffixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "ac.at", "co.at", "or.at", "ac.uk", "co.uk", "org.uk", "com.au", "net.au", "org.au", "co.nz", "com.br", "co.jp",
        "co.za", "com.tr",
    };

    /// <summary>The domain of <paramref name="email"/> in lower case, if it is a company domain.</summary>
    /// <returns><c>false</c> for a missing or malformed address and for free-mail domains.</returns>
    public static bool TryGetCompanyDomain(string? email, out string domain)
    {
        domain = "";
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        var at = email.LastIndexOf('@');
        if (at <= 0 || at == email.Length - 1)
        {
            return false;
        }

        var host = HostOf(email[(at + 1)..].Trim());
        if (host is null || FreeMailDomains.Contains(host))
        {
            return false;
        }

        domain = host;
        return true;
    }

    /// <summary>The host of a normalized website without <c>www.</c>, e.g. „example.com“; <c>null</c> if there is none.</summary>
    public static string? HostOfWebsite(string? website) =>
        Uri.TryCreate(website, UriKind.Absolute, out var uri) && uri.HostNameType == UriHostNameType.Dns
            ? WithoutWww(uri.IdnHost.ToLowerInvariant())
            : null;

    /// <summary>
    /// Whether the e-mail <paramref name="domain"/> belongs to a website with this host: the same domain or a subdomain
    /// of it („mail.acme.de“ belongs to „acme.de“).
    /// </summary>
    public static bool BelongsTo(string domain, string? websiteHost) =>
        !string.IsNullOrEmpty(websiteHost)
        && (domain.Equals(websiteHost, StringComparison.OrdinalIgnoreCase)
            || domain.EndsWith("." + websiteHost, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The domain without subdomains: the label before the public suffix plus the suffix („mail.acme.de“ → „acme.de“,
    /// „de.acme.co.uk“ → „acme.co.uk“). A new organization gets it as website, so that later addresses of the root
    /// domain and of other subdomains match too.
    /// </summary>
    public static string RegistrableDomain(string domain)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);

        var labels = domain.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var suffixLength = SuffixLength(labels);
        return labels.Length > suffixLength ? string.Join('.', labels[^(suffixLength + 1)..]) : domain;
    }

    /// <summary>The website of a new organization: <c>https://</c> plus the registrable domain.</summary>
    public static string WebsiteOf(string domain) => $"https://{RegistrableDomain(domain)}";

    /// <summary>
    /// A readable name from the domain: the label before the public suffix, hyphens as spaces, every word capitalized
    /// („acme-consulting.de“ → „Acme Consulting“). The enrichment later suggests the official name.
    /// </summary>
    public static string DeriveOrganizationName(string domain)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);

        var registrable = RegistrableDomain(domain);
        var label = ToUnicode(registrable.Split('.')[0]);

        var words = label.Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => char.ToUpper(w[0], CultureInfo.InvariantCulture) + w[1..]);
        var name = string.Join(' ', words);
        if (name.Length == 0)
        {
            name = registrable;
        }

        return name.Length > Organization.NameMaxLength ? name[..Organization.NameMaxLength] : name;
    }

    private static int SuffixLength(string[] labels) =>
        labels.Length >= 3 && TwoPartSuffixes.Contains(string.Join('.', labels[^2..])) ? 2 : 1;

    private static string? HostOf(string domain)
    {
        if (domain.Length == 0 || domain.Contains('/', StringComparison.Ordinal) || domain.Contains(':', StringComparison.Ordinal))
        {
            return null;
        }

        return Uri.TryCreate("https://" + domain, UriKind.Absolute, out var uri)
            && uri.HostNameType == UriHostNameType.Dns
            && uri.Host.Contains('.', StringComparison.Ordinal)
            && string.IsNullOrEmpty(uri.UserInfo)
            ? WithoutWww(uri.IdnHost.ToLowerInvariant())
            : null;
    }

    private static string WithoutWww(string host) =>
        host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;

    private static string ToUnicode(string label)
    {
        try
        {
            return new IdnMapping().GetUnicode(label);
        }
        catch (ArgumentException)
        {
            return label;
        }
    }
}

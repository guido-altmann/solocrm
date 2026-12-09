using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Domain.Tests.CustomProperties;

public sealed class SystemPropertiesTests
{
    [Fact]
    public void All_KeysAndLabels_AreValidAndUniquePerEntityType()
    {
        foreach (var group in SystemProperties.All.GroupBy(p => p.EntityType))
        {
            group.Select(p => p.Key).Should().OnlyHaveUniqueItems();
            group.Select(p => p.Label.ToUpperInvariant()).Should().OnlyHaveUniqueItems();
        }

        SystemProperties.All.Should().OnlyContain(p => PropertyKey.IsValid(p.Key));
        SystemProperties.All.Should().OnlyContain(p => p.Label == PropertyDefinition.NormalizeLabel(p.Label));
    }

    [Fact]
    public void All_HubSpotRecordId_ExistsForContactsAndOrganizations()
    {
        SystemProperties.All.Where(p => p.Key == SystemProperties.HubSpotRecordIdKey)
            .Select(p => p.EntityType)
            .Should().BeEquivalentTo([PropertyEntityType.Contact, PropertyEntityType.Organization]);
    }
}

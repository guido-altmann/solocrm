using SoloCrm.Domain.Contacts;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Domain.Opportunities;
using SoloCrm.Domain.Organizations;

namespace SoloCrm.Domain.Tests.CustomProperties;

public sealed class CustomPropertyValuesTests
{
    [Fact]
    public void SetCustomProperty_ValueAndBlank_SetsNormalizedValueAndRemovesIt()
    {
        var contact = Contact.Create("Ada", "Lovelace");
        var before = contact.CustomProperties;

        contact.SetCustomProperty(SystemProperties.ContactHubSpotRecordId, PropertyValue.Of(" 4711 "));

        contact.CustomProperties.Should().Equal(
            new Dictionary<string, PropertyValue> { ["HubSpotRecordId"] = PropertyValue.Of("4711") });
        contact.CustomProperties.Should().NotBeSameAs(before);

        contact.SetCustomProperty(SystemProperties.ContactHubSpotRecordId, PropertyValue.Of(" "));

        contact.CustomProperties.Should().BeEmpty();
    }

    [Fact]
    public void SetCustomProperty_Null_RemovesValue()
    {
        var organization = Organization.Create("Contoso");
        organization.SetCustomProperty(SystemProperties.VatId, PropertyValue.Of("DE123"));

        organization.SetCustomProperty(SystemProperties.VatId, null);

        organization.CustomProperties.Should().BeEmpty();
    }

    [Fact]
    public void SetCustomProperty_Definition_StoresTypedValue()
    {
        var opportunity = Opportunity.Create(
            "Migration", Stage.Create("Neu", 1, StageStatus.Open), new DateOnly(2026, 12, 1));
        var definition = PropertyDefinition.Create(
            PropertyEntityType.Opportunity, "budget", "Budget", PropertyType.Number, null, 0);

        opportunity.SetCustomProperty(definition, PropertyValue.Of(12_000.00m));

        opportunity.CustomProperties["budget"].Should().Be(PropertyValue.Of(12_000m));
    }

    [Fact]
    public void SetCustomProperty_PropertyOfOtherEntityType_Throws()
    {
        var contact = Contact.Create("Ada", "Lovelace");

        var act = () => contact.SetCustomProperty(SystemProperties.VatId, PropertyValue.Of("DE123"));

        act.Should().Throw<ArgumentException>();
        contact.CustomProperties.Should().BeEmpty();
    }

    [Fact]
    public void SetCustomProperty_InvalidValue_ThrowsAndKeepsValues()
    {
        var organization = Organization.Create("Contoso");
        organization.SetCustomProperty(SystemProperties.LegalForm, PropertyValue.Of("GmbH"));

        var act = () => organization.SetCustomProperty(SystemProperties.LegalForm, PropertyValue.Of(5m));

        act.Should().Throw<ArgumentException>();
        organization.CustomProperties.Should().Equal(
            new Dictionary<string, PropertyValue> { ["LegalForm"] = PropertyValue.Of("GmbH") });
    }
}

using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Domain.Tests.CustomProperties;

public sealed class PropertyDefinitionTests
{
    [Fact]
    public void Create_ValidInput_SetsAllFields()
    {
        var definition = PropertyDefinition.Create(
            PropertyEntityType.Organization, "kundenstatus", " Kundenstatus ", PropertyType.Select, ["A", "B"], 3);

        definition.Id.Should().NotBeEmpty();
        definition.EntityType.Should().Be(PropertyEntityType.Organization);
        definition.Key.Should().Be("kundenstatus");
        definition.Label.Should().Be("Kundenstatus");
        definition.Type.Should().Be(PropertyType.Select);
        definition.Options.Should().Equal("A", "B");
        definition.SortOrder.Should().Be(3);
        definition.IsSystem.Should().BeFalse();
        definition.Format.Should().Be(PropertyFormat.Create(PropertyType.Select, ["A", "B"]));
    }

    [Theory]
    [InlineData("1abc")]
    [InlineData("mit leer")]
    public void Create_InvalidKey_Throws(string key)
    {
        var act = () => PropertyDefinition.Create(PropertyEntityType.Contact, key, "Label", PropertyType.Text, null, 0);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(" ")]
    [InlineData(null)]
    public void Create_BlankLabel_Throws(string? label)
    {
        var act = () => PropertyDefinition.Create(PropertyEntityType.Contact, "key", label!, PropertyType.Text, null, 0);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_TooLongLabel_Throws()
    {
        var act = () => PropertyDefinition.Create(
            PropertyEntityType.Contact, "key", new string('x', 101), PropertyType.Text, null, 0);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_UnknownEntityType_Throws()
    {
        var act = () => PropertyDefinition.Create((PropertyEntityType)99, "key", "Label", PropertyType.Text, null, 0);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void CreateSystem_SystemProperty_IsMarkedAsSystem()
    {
        var definition = PropertyDefinition.CreateSystem(SystemProperties.ManagingDirectors, 4);

        definition.IsSystem.Should().BeTrue();
        definition.Key.Should().Be("ManagingDirectors");
        definition.Label.Should().Be("Geschäftsführung");
        definition.Type.Should().Be(PropertyType.LongText);
        definition.SortOrder.Should().Be(4);
    }

    [Fact]
    public void RenameAndMoveTo_NewValues_ChangeLabelAndOrder()
    {
        var definition = PropertyDefinition.Create(PropertyEntityType.Contact, "key", "Alt", PropertyType.Text, null, 0);

        definition.Rename(" Neu ");
        definition.MoveTo(7);

        definition.Label.Should().Be("Neu");
        definition.SortOrder.Should().Be(7);
        definition.Key.Should().Be("key");
    }

    [Fact]
    public void ChangeOptions_SelectProperty_ReplacesOptionsAndFormat()
    {
        var definition = PropertyDefinition.Create(PropertyEntityType.Contact, "key", "Status", PropertyType.Select, ["A"], 0);
        _ = definition.Format;

        definition.ChangeOptions(["A", " C "]);

        definition.Options.Should().Equal("A", "C");
        definition.Format.Options.Should().Equal("A", "C");
    }

    [Fact]
    public void ChangeOptions_TextProperty_Throws()
    {
        var definition = PropertyDefinition.Create(PropertyEntityType.Contact, "key", "Text", PropertyType.Text, null, 0);

        var act = () => definition.ChangeOptions(["A"]);

        act.Should().Throw<InvalidOperationException>();
    }
}

using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Domain.Tests.CustomProperties;

public sealed class PropertyKeyTests
{
    [Theory]
    [InlineData("Branche", "branche")]
    [InlineData("Größe (MA)", "groesseMa")]
    [InlineData("Ähnliche Übung", "aehnlicheUebung")]
    [InlineData("Straße", "strasse")]
    [InlineData("Café Crème", "cafeCreme")]
    [InlineData("  USt-IdNr. ", "ustIdnr")]
    [InlineData("2. Ansprechpartner", "field2Ansprechpartner")]
    [InlineData("€ %", "field")]
    public void FromLabel_Label_ReturnsCamelCaseKey(string label, string expected)
    {
        var key = PropertyKey.FromLabel(label, []);

        key.Should().Be(expected);
        PropertyKey.IsValid(key).Should().BeTrue();
    }

    [Fact]
    public void FromLabel_KeyTakenRegardlessOfCase_AppendsSuffix()
    {
        PropertyKey.FromLabel("Branche", ["Branche", "branche2"]).Should().Be("branche3");
    }

    [Fact]
    public void FromLabel_LongLabel_TruncatesToMaxLengthIncludingSuffix()
    {
        var label = new string('a', 60);

        PropertyKey.FromLabel(label, []).Should().HaveLength(PropertyKey.MaxLength);
        PropertyKey.FromLabel(label, [new string('a', 50)]).Should().Be(new string('a', 49) + "2");
    }

    [Theory]
    [InlineData("branche", true)]
    [InlineData("HubSpotRecordId", true)]
    [InlineData("a1", true)]
    [InlineData("1a", false)]
    [InlineData("mit-strich", false)]
    [InlineData("größe", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValid_Key_ChecksPattern(string? key, bool expected)
    {
        PropertyKey.IsValid(key).Should().Be(expected);
    }

    [Fact]
    public void IsValid_KeyOfMaxLength_IsValidButOneMoreIsNot()
    {
        PropertyKey.IsValid(new string('a', 50)).Should().BeTrue();
        PropertyKey.IsValid(new string('a', 51)).Should().BeFalse();
    }
}

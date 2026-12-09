using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Domain.Tests.CustomProperties;

public sealed class PropertyValueTests
{
    [Fact]
    public void Of_Date_IsIsoText()
    {
        PropertyValue.Of(new DateOnly(2026, 1, 5)).Should().Be(PropertyValue.Of("2026-01-05"));
    }

    [Fact]
    public void Equals_SameContent_IsTrue()
    {
        PropertyValue.Of("a").Should().Be(PropertyValue.Of("a"));
        PropertyValue.Of(1.5m).Should().Be(PropertyValue.Of(1.50m));
        PropertyValue.True.Should().Be(PropertyValue.True);
        PropertyValue.Of("1").Should().NotBe(PropertyValue.Of(1m));
    }

    [Fact]
    public void ToInvariantString_EachShape_IsCultureIndependent()
    {
        PropertyValue.Of(1234.5m).ToInvariantString().Should().Be("1234.5");
        PropertyValue.Of("Text").ToInvariantString().Should().Be("Text");
        PropertyValue.True.ToInvariantString().Should().Be("true");
    }
}

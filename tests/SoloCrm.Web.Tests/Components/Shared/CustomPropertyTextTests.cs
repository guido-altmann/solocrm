using SoloCrm.Domain.CustomProperties;
using SoloCrm.Web.Components.Shared;

namespace SoloCrm.Web.Tests.Components.Shared;

public sealed class CustomPropertyTextTests
{
    [Theory]
    [InlineData(1234567.5, "1.234.567,5")]
    [InlineData(0.25, "0,25")]
    [InlineData(-3, "-3")]
    public void Display_Number_UsesGermanSeparators(decimal number, string expected)
    {
        CustomPropertyText.Display(PropertyType.Number, PropertyValue.Of(number)).Should().Be(expected);
    }

    [Fact]
    public void Display_DateAndCheckbox_AreReadable()
    {
        CustomPropertyText.Display(PropertyType.Date, PropertyValue.Of(new DateOnly(2027, 1, 4))).Should().Be("04.01.2027");
        CustomPropertyText.Display(PropertyType.Boolean, PropertyValue.True).Should().Be("Ja");
    }

    [Fact]
    public void AsDate_TextThatIsNoDate_ReturnsNull()
    {
        CustomPropertyText.AsDate(PropertyValue.Of("demnächst")).Should().BeNull();
        CustomPropertyText.AsDate(PropertyValue.Of("2027-01-04")).Should().Be(new DateOnly(2027, 1, 4));
    }
}

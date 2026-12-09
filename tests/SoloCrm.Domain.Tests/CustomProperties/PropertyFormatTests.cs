using SoloCrm.Domain.CustomProperties;

namespace SoloCrm.Domain.Tests.CustomProperties;

public sealed class PropertyFormatTests
{
    private static readonly PropertyFormat Select = PropertyFormat.Create(PropertyType.Select, ["Gold", "Silber"]);

    public static TheoryData<PropertyType, PropertyValue, PropertyValue> ValidValues => new()
    {
        { PropertyType.Text, PropertyValue.Of("  IT-Beratung "), PropertyValue.Of("IT-Beratung") },
        { PropertyType.LongText, PropertyValue.Of(" Anna\r\nBert\r\n"), PropertyValue.Of("Anna\nBert") },
        { PropertyType.Number, PropertyValue.Of(1.50m), PropertyValue.Of(1.5m) },
        { PropertyType.Number, PropertyValue.Of(-999_999_999_999.9999m), PropertyValue.Of(-999_999_999_999.9999m) },
        { PropertyType.Date, PropertyValue.Of(" 2026-12-09 "), PropertyValue.Of(new DateOnly(2026, 12, 9)) },
        { PropertyType.Boolean, PropertyValue.True, PropertyValue.True },
        { PropertyType.Url, PropertyValue.Of(" https://example.com/a?b=1 "), PropertyValue.Of("https://example.com/a?b=1") },
        { PropertyType.Url, PropertyValue.Of("http://intranet.local"), PropertyValue.Of("http://intranet.local") },
    };

    [Theory]
    [MemberData(nameof(ValidValues))]
    public void TryNormalize_ValidValue_ReturnsNormalizedValue(PropertyType type, PropertyValue input, PropertyValue expected)
    {
        PropertyFormat.Create(type).TryNormalize(input, out var normalized, out _).Should().BeTrue();

        normalized.Should().Be(expected);
    }

    [Fact]
    public void TryNormalize_NumberWithTrailingZeros_DropsThemFromTheText()
    {
        PropertyFormat.Create(PropertyType.Number).TryNormalize(PropertyValue.Of(2.500m), out var normalized, out _);

        normalized!.ToInvariantString().Should().Be("2.5");
    }

    [Fact]
    public void TryNormalize_OptionInOtherCase_ReturnsOptionSpelling()
    {
        Select.TryNormalize(PropertyValue.Of(" silber "), out var normalized, out _).Should().BeTrue();

        normalized.Should().Be(PropertyValue.Of("Silber"));
    }

    [Theory]
    [InlineData(PropertyType.Text)]
    [InlineData(PropertyType.LongText)]
    [InlineData(PropertyType.Date)]
    [InlineData(PropertyType.Url)]
    public void TryNormalize_BlankText_ReturnsNoValue(PropertyType type)
    {
        PropertyFormat.Create(type).TryNormalize(PropertyValue.Of("  "), out var normalized, out _).Should().BeTrue();

        normalized.Should().BeNull();
    }

    [Fact]
    public void TryNormalize_BlankTextForSelect_ReturnsNoValue()
    {
        Select.TryNormalize(PropertyValue.Of(""), out var normalized, out _).Should().BeTrue();

        normalized.Should().BeNull();
    }

    public static TheoryData<PropertyType, PropertyValue, PropertyValueError> InvalidValues => new()
    {
        { PropertyType.Text, PropertyValue.Of(new string('x', 501)), PropertyValueError.TooLong },
        { PropertyType.Text, PropertyValue.Of(5m), PropertyValueError.WrongType },
        { PropertyType.LongText, PropertyValue.Of(new string('x', 10_001)), PropertyValueError.TooLong },
        { PropertyType.Number, PropertyValue.Of("5"), PropertyValueError.WrongType },
        { PropertyType.Number, PropertyValue.Of(""), PropertyValueError.WrongType },
        { PropertyType.Number, PropertyValue.Of(0.12345m), PropertyValueError.TooManyDecimals },
        { PropertyType.Number, PropertyValue.Of(1_000_000_000_000m), PropertyValueError.OutOfRange },
        { PropertyType.Number, PropertyValue.Of(-1_000_000_000_000m), PropertyValueError.OutOfRange },
        { PropertyType.Date, PropertyValue.Of("09.12.2026"), PropertyValueError.InvalidDate },
        { PropertyType.Date, PropertyValue.Of("2026-02-30"), PropertyValueError.InvalidDate },
        { PropertyType.Boolean, PropertyValue.Of("true"), PropertyValueError.WrongType },
        { PropertyType.Url, PropertyValue.Of("example.com"), PropertyValueError.InvalidUrl },
        { PropertyType.Url, PropertyValue.Of("ftp://example.com"), PropertyValueError.InvalidUrl },
        { PropertyType.Url, PropertyValue.Of("javascript:alert(1)"), PropertyValueError.InvalidUrl },
        { PropertyType.Url, PropertyValue.Of("https://example.com/" + new string('a', 481)), PropertyValueError.TooLong },
    };

    [Theory]
    [MemberData(nameof(InvalidValues))]
    public void TryNormalize_InvalidValue_ReturnsError(PropertyType type, PropertyValue input, PropertyValueError expected)
    {
        PropertyFormat.Create(type).TryNormalize(input, out var normalized, out var error).Should().BeFalse();

        error.Should().Be(expected);
        normalized.Should().BeNull();
    }

    [Fact]
    public void TryNormalize_UnknownOption_ReturnsUnknownOption()
    {
        Select.TryNormalize(PropertyValue.Of("Bronze"), out _, out var error).Should().BeFalse();

        error.Should().Be(PropertyValueError.UnknownOption);
    }

    [Fact]
    public void Create_SelectOptions_TrimsThemAndKeepsTheOrder()
    {
        var format = PropertyFormat.Create(PropertyType.Select, [" Gold ", "Bronze", "Silber"]);

        format.Options.Should().Equal("Gold", "Bronze", "Silber");
    }

    [Theory]
    [InlineData("Gold", "gold")]
    [InlineData("Gold", " ")]
    public void Create_DuplicateOrBlankOption_Throws(string first, string second)
    {
        var act = () => PropertyFormat.Create(PropertyType.Select, [first, second]);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_SelectWithoutOptions_Throws()
    {
        var act = () => PropertyFormat.Create(PropertyType.Select, []);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_TooManyOrTooLongOptions_Throws()
    {
        var tooMany = () => PropertyFormat.Create(PropertyType.Select, Enumerable.Range(1, 51).Select(i => $"O{i}"));
        var tooLong = () => PropertyFormat.Create(PropertyType.Select, [new string('x', 101)]);

        tooMany.Should().Throw<ArgumentException>();
        tooLong.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_OptionsForTextProperty_Throws()
    {
        var act = () => PropertyFormat.Create(PropertyType.Text, ["A"]);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Equals_SameTypeAndOptions_IsTrue()
    {
        PropertyFormat.Create(PropertyType.Select, ["A", "B"]).Should().Be(PropertyFormat.Create(PropertyType.Select, ["A", "B"]));
        PropertyFormat.Create(PropertyType.Select, ["A", "B"]).Should().NotBe(PropertyFormat.Create(PropertyType.Select, ["B", "A"]));
    }
}

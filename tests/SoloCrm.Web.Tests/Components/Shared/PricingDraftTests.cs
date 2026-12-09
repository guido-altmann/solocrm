using SoloCrm.Domain.Opportunities;
using SoloCrm.Web.Components.Shared;

namespace SoloCrm.Web.Tests.Components.Shared;

public sealed class PricingDraftTests
{
    [Fact]
    public void OnSiteAmountToSave_HourlyWithAmount_KeepsOnSiteAmount()
    {
        new PricingDraft(PricingModel.Hourly, 95m, "EUR", 110m).OnSiteAmountToSave.Should().Be(110m);
    }

    [Fact]
    public void OnSiteAmountToSave_AmountCleared_ClearsOnSiteAmount()
    {
        new PricingDraft(PricingModel.Hourly, null, "EUR", 110m).OnSiteAmountToSave.Should().BeNull();
    }

    [Theory]
    [InlineData(PricingModel.FixedPrice)]
    [InlineData(PricingModel.Retainer)]
    public void OnSiteAmountToSave_ModelWithoutOnSiteRate_DropsOnSiteAmount(PricingModel model)
    {
        var draft = new PricingDraft(model, 8_000m, "EUR", 9_000m);

        draft.OnSiteAmountToSave.Should().BeNull();
        draft.ToPricing().Should().Be(Pricing.Create(model, 8_000m));
    }

    [Theory]
    [InlineData(PricingModel.Hourly, 110, "Stundensatz remote")]
    [InlineData(PricingModel.Hourly, null, "Stundensatz")]
    [InlineData(PricingModel.FixedPrice, 110, "Festpreis")]
    public void AmountLabel_OnSiteAmount_MarksAmountAsRemote(PricingModel model, int? onSiteAmount, string expected)
    {
        new PricingDraft(model, 95m, "EUR", onSiteAmount).AmountLabel.Should().Be(expected);
    }

    [Fact]
    public void ToPricing_ValidInput_IncludesOnSiteAmount()
    {
        new PricingDraft(PricingModel.Daily, 800m, "EUR", 950m).ToPricing()
            .Should().Be(Pricing.Create(PricingModel.Daily, 800m, onSiteAmount: 950m));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(110.555)]
    public void MissingPricingHint_InvalidOnSiteAmount_NamesOnSiteRate(decimal onSiteAmount)
    {
        var draft = new PricingDraft(PricingModel.Hourly, 95m, "EUR", onSiteAmount);

        draft.ToPricing().Should().BeNull();
        draft.MissingPricingHint.Should().Be(PricingDraft.InvalidOnSiteAmountHint);
    }

    [Fact]
    public void MissingPricingHint_NoAmount_NamesAmount()
    {
        new PricingDraft(PricingModel.Hourly, null, "EUR", 110m).MissingPricingHint.Should().Be(PricingDraft.MissingAmountHint);
    }
}

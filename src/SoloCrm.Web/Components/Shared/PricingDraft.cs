using SoloCrm.Domain.Opportunities;

namespace SoloCrm.Web.Components.Shared;

/// <summary>
/// The price fields while editing (create dialog and inline editor of the detail page), with the rules for the
/// on-site rate (SOL-17) in one place.
/// </summary>
public sealed record PricingDraft(PricingModel Model, decimal? Amount, string Currency, decimal? OnSiteAmount)
{
    public const string MissingAmountHint = "Für den geschätzten Wert fehlt der Betrag.";

    public const string InvalidOnSiteAmountHint = "Für den geschätzten Wert fehlt ein gültiger Vor-Ort-Satz.";

    public bool SupportsOnSiteAmount => Pricing.SupportsOnSiteAmount(Model);

    /// <summary>
    /// The on-site rate as sent on saving: only for models that have one, and only with an amount (clearing the amount
    /// clears the pricing, the on-site rate goes with it).
    /// </summary>
    public decimal? OnSiteAmountToSave => SupportsOnSiteAmount && Amount is not null ? OnSiteAmount : null;

    /// <summary>With an on-site rate the amount is the remote rate: „Stundensatz remote“.</summary>
    public string AmountLabel => SupportsOnSiteAmount && OnSiteAmount is not null
        ? $"{Labels.AmountLabel(Model)} remote"
        : Labels.AmountLabel(Model);

    /// <summary>The pricing for the live valuation, or <c>null</c> while the input is incomplete or invalid.</summary>
    public Pricing? ToPricing() =>
        IsValidAmount(Amount) && Domain.Opportunities.Currency.IsValid(Currency) && (OnSiteAmountToSave is null || IsValidAmount(OnSiteAmountToSave))
            ? Pricing.Create(Model, Amount!.Value, Currency, OnSiteAmountToSave)
            : null;

    /// <summary>Why <see cref="ToPricing"/> has no value: an invalid on-site rate or a missing amount.</summary>
    public string MissingPricingHint =>
        IsValidAmount(Amount) && OnSiteAmountToSave is not null && !IsValidAmount(OnSiteAmountToSave)
            ? InvalidOnSiteAmountHint
            : MissingAmountHint;

    private static bool IsValidAmount(decimal? amount) =>
        amount is { } value && value > 0 && value <= Pricing.MaxAmount && decimal.Round(value, 2) == value;
}

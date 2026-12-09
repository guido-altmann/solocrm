namespace SoloCrm.Domain.Opportunities;

/// <summary>
/// Pricing model and amount of an opportunity (SPEC 2.3, ADR-011). Immutable; mapped as EF Core complex type.
/// Hourly and daily rates may carry a second, on-site rate (SOL-17); <see cref="Amount"/> is then the remote rate.
/// </summary>
public sealed record Pricing
{
    /// <summary>Upper bound of <c>decimal(12,2)</c>.</summary>
    public const decimal MaxAmount = 9_999_999_999.99m;

    private const int FullRemote = 100;

    private Pricing(PricingModel model, decimal amount, string currency, decimal? onSiteAmount)
    {
        Model = model;
        Amount = amount;
        Currency = currency;
        OnSiteAmount = onSiteAmount;
    }

    public PricingModel Model { get; private init; }

    /// <summary>Hourly/daily rate, total price or monthly amount, depending on <see cref="Model"/>.</summary>
    public decimal Amount { get; private init; }

    /// <summary>ISO 4217 code.</summary>
    public string Currency { get; private init; }

    /// <summary>
    /// On-site rate besides the remote rate <see cref="Amount"/> (SOL-17); only for hourly and daily rates.
    /// <c>null</c> means one rate for all work.
    /// </summary>
    public decimal? OnSiteAmount { get; private init; }

    /// <summary>Whether <paramref name="model"/> allows an <see cref="OnSiteAmount"/> (hourly and daily rates).</summary>
    public static bool SupportsOnSiteAmount(PricingModel? model) => model is PricingModel.Hourly or PricingModel.Daily;

    /// <exception cref="ArgumentException">
    /// Unknown model, amount or on-site amount not in (0, <see cref="MaxAmount"/>] or more than two decimals, unknown
    /// currency, on-site amount for a model other than hourly or daily.
    /// </exception>
    public static Pricing Create(PricingModel model, decimal amount, string currency = Opportunities.Currency.Euro, decimal? onSiteAmount = null)
    {
        if (!Enum.IsDefined(model))
        {
            throw new ArgumentOutOfRangeException(nameof(model), model, "Unknown pricing model.");
        }

        RequireAmount(amount, nameof(amount));
        if (onSiteAmount is { } onSite)
        {
            if (!SupportsOnSiteAmount(model))
            {
                throw new ArgumentException("Only hourly and daily rates can have an on-site rate.", nameof(onSiteAmount));
            }

            RequireAmount(onSite, nameof(onSiteAmount));
        }

        if (!Opportunities.Currency.IsValid(currency))
        {
            throw new ArgumentException("Unknown ISO 4217 currency code.", nameof(currency));
        }

        return new Pricing(model, amount, currency, onSiteAmount);
    }

    /// <summary>
    /// The rate the valuation works with: <see cref="Amount"/>, or with an <see cref="OnSiteAmount"/> the blend of
    /// both weighted by <paramref name="remotePercentage"/> (missing counts as 100 % remote).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="remotePercentage"/> not between 0 and 100.</exception>
    public decimal BlendedAmount(int? remotePercentage)
    {
        if (remotePercentage is < 0 or > FullRemote)
        {
            throw new ArgumentOutOfRangeException(nameof(remotePercentage), remotePercentage, "The remote share must be between 0 and 100.");
        }

        if (OnSiteAmount is not { } onSite)
        {
            return Amount;
        }

        var remote = remotePercentage ?? FullRemote;
        return ((Amount * remote) + (onSite * (FullRemote - remote))) / FullRemote;
    }

    /// <summary>
    /// Display in the format of the model: „95 €/h“, „760 €/Tag“, „8.000 € fix“, „2.500 €/Monat“; with an on-site
    /// rate „95 €/h remote · 110 €/h vor Ort“.
    /// </summary>
    public string ToDisplayString()
    {
        var display = Format(Amount);
        return OnSiteAmount is { } onSite ? $"{display} remote · {Format(onSite)} vor Ort" : display;
    }

    private string Format(decimal value)
    {
        var amount = Opportunities.Currency.Format(value, Currency);
        return Model switch
        {
            PricingModel.Hourly => $"{amount}/h",
            PricingModel.Daily => $"{amount}/Tag",
            PricingModel.FixedPrice => $"{amount} fix",
            _ => $"{amount}/Monat",
        };
    }

    private static void RequireAmount(decimal amount, string name)
    {
        if (amount <= 0 || amount > MaxAmount || decimal.Round(amount, 2) != amount)
        {
            throw new ArgumentOutOfRangeException(name, amount, "The amount must be positive with at most two decimals.");
        }
    }
}

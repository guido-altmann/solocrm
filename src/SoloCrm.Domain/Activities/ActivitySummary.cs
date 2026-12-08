using SoloCrm.Domain.Common;

namespace SoloCrm.Domain.Activities;

/// <summary>
/// The AI summary of the activities of exactly one contact, organization or opportunity (SOL-14, ADR-017). Derived
/// data: not audited, not exported, regenerated when <see cref="SourceFingerprint"/> no longer matches the activities.
/// </summary>
public sealed class ActivitySummary : Entity
{
    public const int TextMaxLength = 20_000;
    public const int FingerprintLength = 64;
    public const int ModelMaxLength = 100;

    // Required by EF Core.
    private ActivitySummary()
    {
        Text = null!;
        SourceFingerprint = null!;
        Model = null!;
    }

    private ActivitySummary(Guid? contactId, Guid? organizationId, Guid? opportunityId)
    {
        Text = null!;
        SourceFingerprint = null!;
        Model = null!;
        ContactId = contactId;
        OrganizationId = organizationId;
        OpportunityId = opportunityId;
    }

    public Guid? ContactId { get; private set; }

    public Guid? OrganizationId { get; private set; }

    public Guid? OpportunityId { get; private set; }

    /// <summary>Markdown, rendered without raw HTML.</summary>
    public string Text { get; private set; }

    /// <summary>SHA-256 (hex) over id and last change of all activities the summary was made from.</summary>
    public string SourceFingerprint { get; private set; }

    /// <summary>Number of activities sent to the model.</summary>
    public int ActivityCount { get; private set; }

    /// <summary>Name of the model deployment that wrote the summary.</summary>
    public string Model { get; private set; }

    public long? InputTokens { get; private set; }

    public long? OutputTokens { get; private set; }

    /// <exception cref="ArgumentException">Not exactly one record, or invalid content.</exception>
    public static ActivitySummary Create(
        LinkedRecords record, string text, string sourceFingerprint, int activityCount, string model, long? inputTokens, long? outputTokens)
    {
        ArgumentNullException.ThrowIfNull(record);
        var count = (record.ContactId is null ? 0 : 1) + (record.OrganizationId is null ? 0 : 1) + (record.OpportunityId is null ? 0 : 1);
        if (count != 1)
        {
            throw new ArgumentException("A summary belongs to exactly one contact, organization or opportunity.", nameof(record));
        }

        var summary = new ActivitySummary(record.ContactId, record.OrganizationId, record.OpportunityId);
        summary.Replace(text, sourceFingerprint, activityCount, model, inputTokens, outputTokens);
        return summary;
    }

    /// <summary>Replaces the content with a newly generated summary.</summary>
    /// <exception cref="ArgumentException">Invalid content.</exception>
    public void Replace(string text, string sourceFingerprint, int activityCount, string model, long? inputTokens, long? outputTokens)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentOutOfRangeException.ThrowIfNegative(activityCount);
        if (sourceFingerprint is null || sourceFingerprint.Length != FingerprintLength)
        {
            throw new ArgumentException($"The fingerprint must have {FingerprintLength} characters.", nameof(sourceFingerprint));
        }

        Text = Shortened(text.Trim(), TextMaxLength);
        SourceFingerprint = sourceFingerprint;
        ActivityCount = activityCount;
        Model = Shortened(model.Trim(), ModelMaxLength);
        InputTokens = inputTokens;
        OutputTokens = outputTokens;
    }

    private static string Shortened(string value, int maxLength) => value.Length > maxLength ? value[..maxLength] : value;
}

using SoloCrm.Domain.Activities;
using SoloCrm.Domain.Common;

namespace SoloCrm.Domain.Tests.Activities;

public sealed class ActivitySummaryTests
{
    private static readonly string Fingerprint = new('a', ActivitySummary.FingerprintLength);

    private static ActivitySummary Create(LinkedRecords record, string text = "  **Stand:** offen  ") =>
        ActivitySummary.Create(record, text, Fingerprint, 3, " gpt-5-mini ", 1200, 180);

    [Fact]
    public void Create_OneRecord_TrimsAndKeepsTheValues()
    {
        var contactId = Guid.CreateVersion7();

        var summary = Create(new LinkedRecords(ContactId: contactId));

        summary.ContactId.Should().Be(contactId);
        summary.OrganizationId.Should().BeNull();
        summary.OpportunityId.Should().BeNull();
        summary.Text.Should().Be("**Stand:** offen");
        summary.Model.Should().Be("gpt-5-mini");
        summary.ActivityCount.Should().Be(3);
        summary.InputTokens.Should().Be(1200);
        summary.OutputTokens.Should().Be(180);
    }

    [Fact]
    public void Create_NoRecord_Throws()
    {
        var act = () => Create(LinkedRecords.None);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_TwoRecords_Throws()
    {
        var act = () => Create(new LinkedRecords(ContactId: Guid.CreateVersion7(), OrganizationId: Guid.CreateVersion7()));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_BlankText_Throws()
    {
        var act = () => Create(new LinkedRecords(OpportunityId: Guid.CreateVersion7()), " ");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_FingerprintOfWrongLength_Throws()
    {
        var act = () => ActivitySummary.Create(new LinkedRecords(OpportunityId: Guid.CreateVersion7()), "Text", "abc", 1, "m", null, null);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_TooLongText_IsShortened()
    {
        var summary = Create(new LinkedRecords(OrganizationId: Guid.CreateVersion7()), new string('x', ActivitySummary.TextMaxLength + 10));

        summary.Text.Should().HaveLength(ActivitySummary.TextMaxLength);
    }

    [Fact]
    public void Replace_NewSummary_OverwritesTheContentButNotTheRecord()
    {
        var organizationId = Guid.CreateVersion7();
        var summary = Create(new LinkedRecords(OrganizationId: organizationId));
        var fingerprint = new string('b', ActivitySummary.FingerprintLength);

        summary.Replace("Neu", fingerprint, 5, "gpt-5", null, null);

        summary.OrganizationId.Should().Be(organizationId);
        summary.Text.Should().Be("Neu");
        summary.SourceFingerprint.Should().Be(fingerprint);
        summary.ActivityCount.Should().Be(5);
        summary.Model.Should().Be("gpt-5");
        summary.InputTokens.Should().BeNull();
    }
}

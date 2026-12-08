using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SoloCrm.Domain.Activities;
using SoloCrm.Domain.Contacts;
using SoloCrm.Domain.Opportunities;
using SoloCrm.Domain.Organizations;

namespace SoloCrm.Infrastructure.Persistence.Configurations;

internal sealed class ActivitySummaryConfiguration : IEntityTypeConfiguration<ActivitySummary>
{
    public void Configure(EntityTypeBuilder<ActivitySummary> builder)
    {
        builder.ToTable("activity_summaries", t => t.HasCheckConstraint(
            "ck_activity_summaries_exactly_one_record",
            "num_nonnulls(contact_id, organization_id, opportunity_id) = 1"));

        builder.Property(s => s.Text).HasMaxLength(ActivitySummary.TextMaxLength);
        builder.Property(s => s.SourceFingerprint).HasMaxLength(ActivitySummary.FingerprintLength).IsFixedLength();
        builder.Property(s => s.Model).HasMaxLength(ActivitySummary.ModelMaxLength);

        // The summary is derived from its record and goes with it (ADR-017, point 5).
        builder.HasOne<Contact>().WithMany().HasForeignKey(s => s.ContactId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Organization>().WithMany().HasForeignKey(s => s.OrganizationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Opportunity>().WithMany().HasForeignKey(s => s.OpportunityId).OnDelete(DeleteBehavior.Cascade);

        // At most one summary per record; NULLs are distinct in PostgreSQL.
        builder.HasIndex(s => s.ContactId).IsUnique();
        builder.HasIndex(s => s.OrganizationId).IsUnique();
        builder.HasIndex(s => s.OpportunityId).IsUnique();
    }
}

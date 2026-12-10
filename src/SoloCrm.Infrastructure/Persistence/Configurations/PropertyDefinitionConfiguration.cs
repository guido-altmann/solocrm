using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SoloCrm.Domain.CustomProperties;
using SoloCrm.Infrastructure.Persistence.Seeding;

namespace SoloCrm.Infrastructure.Persistence.Configurations;

internal sealed class PropertyDefinitionConfiguration : IEntityTypeConfiguration<PropertyDefinition>
{
    public void Configure(EntityTypeBuilder<PropertyDefinition> builder)
    {
        // citext makes the unique label index case-insensitive (SPEC 2.7); the length is checked like tags.name.
        builder.ToTable("property_definitions", t => t.HasCheckConstraint(
            "ck_property_definitions_label_length", $"char_length(label) <= {PropertyDefinition.LabelMaxLength}"));
        builder.Property(d => d.EntityType).HasConversion<string>().HasMaxLength(20);
        builder.Property(d => d.Key).HasMaxLength(PropertyKey.MaxLength);
        builder.Property(d => d.Label).HasColumnType("citext");
        builder.Property(d => d.Type).HasConversion<string>().HasMaxLength(20);
        // Explicitly a primitive collection: EF Core 11 no longer infers that for IReadOnlyList<string>.
        builder.PrimitiveCollection(d => d.Options).HasColumnType("text[]");
        builder.Ignore(d => d.Format);

        builder.HasIndex(d => new { d.EntityType, d.Key }).IsUnique();
        builder.HasIndex(d => new { d.EntityType, d.Label }).IsUnique();

        builder.HasData(SystemPropertyDefinitions.SeedData);
    }
}

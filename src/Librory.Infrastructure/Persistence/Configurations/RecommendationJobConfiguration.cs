using Librory.Domain.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Librory.Infrastructure.Persistence.Configurations;

internal sealed class RecommendationJobConfiguration : IEntityTypeConfiguration<RecommendationJob>
{
    public void Configure(EntityTypeBuilder<RecommendationJob> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("recommendation_jobs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.LeaseId).IsConcurrencyToken();
        builder.Property(x => x.ResultJson).HasColumnType("jsonb");

        builder.HasOne<ScanSession>()
            .WithOne()
            .HasForeignKey<RecommendationJob>(x => x.ScanSessionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.Status, x.UpdatedAt });
    }
}

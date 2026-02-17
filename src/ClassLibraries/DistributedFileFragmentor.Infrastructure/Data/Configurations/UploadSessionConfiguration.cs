using DistributedFileFragmentor.Domain.Entities;
using DistributedFileFragmentor.Domain.ValueObjects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DistributedFileFragmentor.Infrastructure.Data.Configurations;

public class UploadSessionConfiguration : IEntityTypeConfiguration<UploadSession>
{
    public void Configure(EntityTypeBuilder<UploadSession> builder)
    {
        builder.ToTable("UploadSessions");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.Status).IsRequired();
        builder.Property(s => s.CreatedAtUtc).IsRequired();
        builder.Property(s => s.LastUpdatedAtUtc).IsRequired();

        builder.Property(s => s.FileHash)
            .IsRequired()
            .HasConversion(
                fileHash => fileHash.Value,
                value => new FileHash(value))
            .HasMaxLength(64);

        // A session for a given file hash should be unique if it's not in a final state.
        // We allow multiple sessions if the previous ones are Failed (Status = 3).
        // This enables retrying failed uploads.
        builder.HasIndex(s => s.FileHash)
            .IsUnique()
            .HasFilter("[Status] <> 3");

        // Configure the RowVersion for optimistic concurrency control.
        builder.Property(s => s.RowVersion).IsRowVersion();
    }
}
using DistributedFileFragmentor.Domain.Entities;
using DistributedFileFragmentor.Domain.ValueObjects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DistributedFileFragmentor.Infrastructure.Data.Configurations;

public class FileMetadataConfiguration : IEntityTypeConfiguration<FileMetadata>
{
    public void Configure(EntityTypeBuilder<FileMetadata> builder)
    {
        builder.ToTable("FileMetadata");

        builder.HasKey(f => f.Id);

        builder.Property(f => f.OriginalFileName).IsRequired().HasMaxLength(255);
        builder.Property(f => f.OriginalFileSize).IsRequired();
        builder.Property(f => f.TotalChunks).IsRequired();
        builder.Property(f => f.CreatedAtUtc).IsRequired();

        builder.Property(f => f.Hash)
            .IsRequired()
            .HasConversion(
                fileHash => fileHash.Value,
                value => new FileHash(value))
            .HasMaxLength(64); // SHA256 hex string length

        builder.HasIndex(f => f.Hash).IsUnique();

        builder.HasMany(f => f.Chunks)
            .WithOne(c => c.FileMetadata)
            .HasForeignKey(c => c.FileMetadataId);
    }
}
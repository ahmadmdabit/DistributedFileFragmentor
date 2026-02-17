using DistributedFileFragmentor.Domain.Entities;
using DistributedFileFragmentor.Domain.ValueObjects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DistributedFileFragmentor.Infrastructure.Data.Configurations;

public class ChunkMetadataConfiguration : IEntityTypeConfiguration<ChunkMetadata>
{
    public void Configure(EntityTypeBuilder<ChunkMetadata> builder)
    {
        builder.ToTable("ChunkMetadata");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.ChunkIndex).IsRequired();
        builder.Property(c => c.Size).IsRequired();
        builder.Property(c => c.StorageProviderType)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(c => c.Hash)
            .IsRequired()
            .HasConversion(
                fileHash => fileHash.Value,
                value => new FileHash(value))
            .HasMaxLength(64); // SHA256 hex string length

        builder.Property(c => c.StorageReference)
            .IsRequired()
            .HasConversion(
                storageRef => storageRef.Value,
                value => new StorageReference(value))
            .HasMaxLength(1024); // Accommodate file paths or long IDs

        builder.HasOne(c => c.FileMetadata)
            .WithMany(f => f.Chunks)
            .HasForeignKey(c => c.FileMetadataId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
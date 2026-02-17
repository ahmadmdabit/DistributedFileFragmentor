namespace DistributedFileFragmentor.Infrastructure.Storage.Providers;

// Internal entity to hold blob data, separating it from metadata.
internal class ChunkBlob
{
    public Guid Id { get; set; }
    public byte[] Content { get; set; } = null!;
}
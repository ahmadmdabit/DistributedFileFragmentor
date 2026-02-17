using DistributedFileFragmentor.Application.Chunking;

namespace DistributedFileFragmentor.Infrastructure.Services;

public class AdaptiveChunkingCalculator : IChunkingCalculator
{
    private const long BytesInKb = 1024;
    private const long BytesInMb = 1024 * BytesInKb;
    private const long BytesInGb = 1024 * BytesInMb;

    public int Calculate(long totalFileSize)
    {
        // CRITICAL: Don't chunk files that don't benefit from distribution
        // Production principle: Chunking has overhead (metadata, I/O, network latency)
        // Only fragment files large enough to benefit from parallel distribution
        const long MinimumChunkingThreshold = 100 * BytesInMb;

        if (totalFileSize < MinimumChunkingThreshold)
        {
            // Return file size as chunk size = single chunk (no fragmentation)
            // Avoids metadata explosion and unnecessary I/O overhead for small files
            return (int)totalFileSize;
        }

        return totalFileSize switch
        {
            // 100-500MB: 50MB chunks (2-10 chunks) - balance metadata vs I/O efficiency
            <= (500 * BytesInMb) => (int)(50 * BytesInMb),

            // 500MB-2GB: 100MB chunks (5-20 chunks) - optimal for cloud storage APIs
            <= (2 * BytesInGb) => (int)(100 * BytesInMb),

            // 2-10GB: 200MB chunks (10-50 chunks) - minimize network round trips
            <= (10 * BytesInGb) => (int)(200 * BytesInMb),

            // >10GB: 500MB chunks (20+ chunks) - maximize throughput for large files
            _ => (int)(500 * BytesInMb)
        };
    }
}
namespace DistributedFileFragmentor.Shared.Common;

public static class ConcurrencyConfiguration
{
    // For I/O-bound operations (file I/O, network, database)
    // Reduced to 8 to prevent OOM when handling large chunks (e.g., 8 * 500MB = 4GB RAM)
    public static readonly int IOBoundConcurrency = Math.Min(
        Environment.ProcessorCount,
        8
    );

    // For CPU-bound operations (hashing, compression, encoding)
    public static readonly int CPUBoundConcurrency = Environment.ProcessorCount;

    // For mixed workloads (typical scenario)
    public static readonly int MixedWorkloadConcurrency = Math.Min(
        Environment.ProcessorCount,
        8
    );

    // For batch operations that invoke handlers with nested parallelism
    // Adaptive: Use 25% of IOBoundConcurrency to prevent resource contention
    // Rationale: FragmentFileHandler/ReassembleHandler already saturate I/O bandwidth
    // Min of 2 ensures some parallelism even on low-core systems
    public static readonly int BatchConcurrency = Math.Max(2, IOBoundConcurrency / 4);
}
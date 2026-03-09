using System.Collections.Concurrent;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;
using DistributedFileFragmentor.Shared.Common;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.StorageExploration;

/// <summary>
/// Handles retrieval of storage provider state information.
/// Queries all registered storage providers or a specific provider by key.
/// </summary>
public sealed class GetStorageStateHandler : IQueryHandler<GetStorageStateQuery, StorageExplorationResult>
{
    private readonly IReadOnlyDictionary<StorageProviderType, IStorageStateProvider> _storageProviders;
    private readonly IAppDbContext _dbContext;
    private readonly ILogger<GetStorageStateHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetStorageStateHandler"/> class.
    /// </summary>
    /// <param name="storageProviders">The collection of available storage state providers.</param>
    /// <param name="dbContext">The application database context for querying file metadata.</param>
    /// <param name="logger">The logger for recording state retrieval events.</param>
    public GetStorageStateHandler(
        IReadOnlyList<IStorageStateProvider> storageProviders,
        IAppDbContext dbContext,
        ILogger<GetStorageStateHandler> logger)
    {
        _storageProviders = storageProviders.ToDictionary(p => p.ProviderType);
        _dbContext = dbContext;
        _logger = logger;
    }

    /// <summary>
    /// Handles the storage state query.
    /// </summary>
    /// <param name="query">The query containing optional provider key filter.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that represents the asynchronous operation. The task result contains storage exploration result.</returns>
    public async ValueTask<StorageExplorationResult> Handle(GetStorageStateQuery query, CancellationToken cancellationToken)
    {
        _logger.ZLogInformation($"Retrieving storage state. Filter: {(query.ProviderType == StorageProviderType.Unknown ? "All providers" : query.ProviderType.ToString())}");

        try
        {
            HashSet<IStorageStateProvider> providersToQuery = query.ProviderType == StorageProviderType.Unknown
                ? [.. _storageProviders.Values]
                : GetFilteredProviders(query.ProviderType);

            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = ConcurrencyConfiguration.IOBoundConcurrency,
                CancellationToken = cancellationToken
            };

            var states = new ConcurrentQueue<StorageStateInfo>();
            // Fix #3: Explicit ConfigureAwait consistency (already correct, documented for clarity)
            await Parallel.ForEachAsync(providersToQuery, parallelOptions, async (provider, ct) =>
            {
                try
                {
                    var state = await provider.GetStateAsync(ct).ConfigureAwait(false);
                    states.Enqueue(state);
                    _logger.ZLogInformation($"Retrieved state for provider {provider.ProviderType}");
                }
                catch (Exception ex)
                {
                    _logger.ZLogError(ex, $"Failed to retrieve state for provider {provider.ProviderType}");
                }
            }).ConfigureAwait(false);

            // Query file metadata and chunk distribution
            var fileMetadataList = await QueryFileMetadata(cancellationToken).ConfigureAwait(false);

            // Update provider states with actual file counts
            var statesWithCorrectFileCounts = UpdateProviderStatesWithActualFileCounts(states, fileMetadataList);

            var totalChunks = statesWithCorrectFileCounts.Sum(s => s.TotalChunksStored);
            var totalBytes = statesWithCorrectFileCounts.Sum(s => s.TotalBytesUsed);

            // Retrieve debug info for all providers
            var debugInfos = new ConcurrentDictionary<StorageProviderType, StorageDebugInfo>();
            await Parallel.ForEachAsync(providersToQuery, parallelOptions, async (provider, ct) =>
            {
                try
                {
                    var debugInfo = await provider.GetDebugInfoAsync(ct).ConfigureAwait(false);
                    debugInfos.TryAdd(provider.ProviderType, debugInfo);
                    _logger.ZLogInformation($"Retrieved debug info for provider {provider.ProviderType}");
                }
                catch (Exception ex)
                {
                    _logger.ZLogError(ex, $"Failed to retrieve debug info for provider {provider.ProviderType}");
                }
            }).ConfigureAwait(false);

            _logger.ZLogInformation(
                $"Storage state retrieved. Providers: {statesWithCorrectFileCounts.Count}, Total Chunks: {totalChunks}, Total Bytes: {totalBytes}, Total Files: {fileMetadataList.Count}");

            return new StorageExplorationResult(
                statesWithCorrectFileCounts,
                totalChunks,
                totalBytes,
                DateTime.UtcNow,
                debugInfos.AsReadOnly(),
                fileMetadataList);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Failed to retrieve storage state");
            throw;
        }
    }

    /// <summary>
    /// Queries file metadata and chunk distribution from the database.
    /// Fix #7 & #8: Server-side projection eliminates eager loading and N+1 query pattern.
    /// Fix #11: Split query to avoid untranslatable GroupBy in projection - load data then group in-memory.
    /// </summary>
    private async ValueTask<IReadOnlyList<FileMetadataInfo>> QueryFileMetadata(CancellationToken cancellationToken)
    {
        // Impact: This query loads metadata for every file and chunk in the system into a list.
        // For a system with 100k files and 10M chunks, this request will time out or crash the server.
        // TODO: Fix: Reporting on "All Files" cannot be a single synchronous list return. It requires Pagination or Streaming.
        // Immediate Mitigation: If this is an admin tool, enforce a Take(1000) limit or require a date range filter.

        // Load file metadata with chunks (server-side) - limited to 1000 rows
        var filesWithChunks = await _dbContext.FileMetadata
            .AsNoTracking()
            .Take(1000)
            .Select(f => new
            {
                f.Id,
                f.OriginalFileName,
                Hash = f.Hash.Value,
                f.OriginalFileSize,
                f.TotalChunks,
                Chunks = f.Chunks.Select(c => c.StorageProviderType).ToList()
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Perform GroupBy in-memory (client-side)
        return filesWithChunks
            .Select(f => new FileMetadataInfo(
                f.Id,
                f.OriginalFileName,
                f.Hash,
                f.OriginalFileSize,
                f.TotalChunks,
                f.Chunks
                    .GroupBy(c => c)
                    .ToDictionary(g => g.Key, g => g.Count())
                    .AsReadOnly()))
            .ToList();
    }

    /// <summary>
    /// Updates provider states with actual file counts based on chunk distribution.
    /// Fix #10: Pre-compute lookup dictionary to avoid O(p × f) complexity.
    /// </summary>
    private IReadOnlyList<StorageStateInfo> UpdateProviderStatesWithActualFileCounts(
        ConcurrentQueue<StorageStateInfo> states,
        IReadOnlyList<FileMetadataInfo> fileMetadataList)
    {
        // Fix #10: Pre-compute file counts per provider (single pass)
        var filesByProvider = fileMetadataList
            .SelectMany(f => f.ProviderDistribution.Keys.Select(p => (Provider: p, FileId: f.FileId)))
            .GroupBy(x => x.Provider)
            .ToDictionary(g => g.Key, g => g.Count());

        // Fix #9: Use List instead of array for safer capacity management
        var updatedStates = new List<StorageStateInfo>(states.Count);

        while (states.TryDequeue(out var state))
        {
            var filesInProvider = filesByProvider.TryGetValue(state.StorageProviderType, out var count) ? count : 0;
            updatedStates.Add(state with { UniqueFilesReferenced = filesInProvider });
        }

        return updatedStates;
    }

    private HashSet<IStorageStateProvider> GetFilteredProviders(StorageProviderType providerType)
    {
        if (_storageProviders.TryGetValue(providerType, out var provider))
        {
            return [provider];
        }

        throw new InvalidOperationException($"Storage provider '{providerType}' not found.");
    }
}
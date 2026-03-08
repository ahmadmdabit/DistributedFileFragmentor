using DistributedFileFragmentor.Domain.Enums;

using Mediator;

namespace DistributedFileFragmentor.Application.Features.Maintenance;

/// <summary>
/// Command to clean up orphaned chunks from storage providers.
/// Removes chunks that exist in storage but have no corresponding metadata in the database.
/// </summary>
/// <param name="DryRun">If true, only reports orphaned chunks without deleting them.</param>
/// <param name="ProviderFilter">Optional provider key to limit cleanup scope (e.g., "FileSystem", "Database").</param>
/// <param name="Progress">Optional progress reporter for long-running operations.</param>
public sealed record CleanupOrphanedChunksCommand(
    bool DryRun = false,
    StorageProviderType ProviderFilter = StorageProviderType.Unknown,
    IProgress<int>? Progress = null) : ICommand<CleanupResult>;
using Mediator;

namespace DistributedFileFragmentor.Application.Features.Fragmentation;

/// <summary>
/// Represents a command to fragment a single file.
/// </summary>
/// <param name="FilePath">The full path to the file that needs to be fragmented.</param>
public sealed record FragmentFileCommand(string FilePath) : ICommand<Guid>;
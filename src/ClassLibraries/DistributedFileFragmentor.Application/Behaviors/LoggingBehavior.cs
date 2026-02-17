using System.Diagnostics;

using Mediator;

using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Behaviors;

/// <summary>
/// A Mediator pipeline behavior that logs information about command execution,
/// including the time taken.
/// </summary>
public sealed class LoggingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IMessage
{
    private readonly ILogger<LoggingBehavior<TRequest, TResponse>> _logger;

    public LoggingBehavior(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    {
        _logger = logger;
    }

    public async ValueTask<TResponse> Handle(
        TRequest message,
        MessageHandlerDelegate<TRequest, TResponse> next,
        CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        _logger.ZLogInformation($"Handling command: {requestName}");

        var stopwatch = Stopwatch.StartNew();
        var response = await next(message, cancellationToken);
        stopwatch.Stop();

        _logger.ZLogInformation($"Command {requestName} handled successfully in {stopwatch.ElapsedMilliseconds}ms.");

        return response;
    }
}
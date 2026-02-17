using Microsoft.Extensions.Logging;

namespace DistributedFileFragmentor.Shared.Common.Logging;

public static class NullLoggerFactory
{
    private static readonly ILoggerFactory _loggerFactory = LoggerFactory.Create(builder => builder.AddFilter(null, LogLevel.None));

    public static ILogger Create() => _loggerFactory.CreateLogger("NullLogger");
}
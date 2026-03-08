using System.CommandLine;
using System.CommandLine.Parsing;

using DistributedFileFragmentor.Application;
using DistributedFileFragmentor.Application.Behaviors;
using DistributedFileFragmentor.Console.Commands;
using DistributedFileFragmentor.Console.Services;
using DistributedFileFragmentor.Infrastructure;

using Mediator;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using ZLogger;
using ZLogger.Providers;

// 0. Set the DataDirectory for the connection string
var appDataPath = Path.Combine(AppContext.BaseDirectory, "App_Data");
if (!Directory.Exists(appDataPath))
{
    Directory.CreateDirectory(appDataPath);
}
AppDomain.CurrentDomain.SetData("DataDirectory", appDataPath);

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory // This ensures appsettings.json is found
});

var connString = builder.Configuration.GetConnectionString("DefaultConnection");

builder.Logging.ClearProviders();
builder.Logging.AddZLoggerConsole(options =>
{
    options.UsePlainTextFormatter(formatter =>
    {
        formatter.SetPrefixFormatter($"{0:utc-longdate} [{1:short}] ", (in MessageTemplate template, in LogInfo info) => template.Format(info.Timestamp, info.LogLevel));
        formatter.SetSuffixFormatter($" ({0})", (in MessageTemplate template, in LogInfo info) => template.Format(info.Category));
        formatter.SetExceptionFormatter((writer, ex) => Utf8StringInterpolation.Utf8String.Format(writer, $"\n{ex}"));
    });
});
builder.Logging.AddZLoggerRollingFile(
    options =>
    {
        options.FilePathSelector = (timestamp, sequenceNumber) =>
            Path.Combine(AppContext.BaseDirectory, "logs", $"app-{timestamp:yyyy-MM-dd}.{sequenceNumber:D4}.log");
        options.RollingInterval = RollingInterval.Day;
        options.RollingSizeKB = 10240; // 10 MB

        options.UsePlainTextFormatter(formatter =>
        {
            formatter.SetPrefixFormatter($"{0:utc-longdate} [{1:short}] ", (in MessageTemplate template, in LogInfo info) => template.Format(info.Timestamp, info.LogLevel));
            formatter.SetSuffixFormatter($" ({0})", (in MessageTemplate template, in LogInfo info) => template.Format(info.Category));
            formatter.SetExceptionFormatter((writer, ex) => Utf8StringInterpolation.Utf8String.Format(writer, $"\n{ex}"));
        });
    });

builder.Services.AddApplicationServices(); 
builder.Services.AddScoped(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));

builder.Services.AddInfrastructureServices(builder.Configuration);

// Register Console services
builder.Services.AddSingleton<IFilePathValidator, FilePathValidator>();
builder.Services.AddSingleton<IGlobPatternResolver>(provider =>
{
    var validator = provider.GetRequiredService<IFilePathValidator>();
    var logger = provider.GetRequiredService<ILogger<GlobPatternResolver>>();
    return new GlobPatternResolver(validator, logger);
});

using var host = builder.Build();

var rootCommand = new RootCommand("Distributed File Fragmentor Utility");

// In beta4, use .Add() instead of .AddCommand()
rootCommand.Add(FragmentCommand.GetCommand(host.Services));
rootCommand.Add(ReassembleCommand.GetCommand(host.Services));
rootCommand.Add(BatchFragmentCommand.GetCommand(host.Services));
rootCommand.Add(BatchReassembleCommand.GetCommand(host.Services));
rootCommand.Add(DeleteCommand.GetCommand(host.Services));
rootCommand.Add(BatchDeleteCommand.GetCommand(host.Services));
rootCommand.Add(StorageInsightsCommand.GetCommand(host.Services));
rootCommand.Add(CleanupCommand.GetCommand(host.Services));

// .InvokeAsync is an extension method in the System.CommandLine namespace
return await rootCommand.Parse(args).InvokeAsync();

public partial class Program { }
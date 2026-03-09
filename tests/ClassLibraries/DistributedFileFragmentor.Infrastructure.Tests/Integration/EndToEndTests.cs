using System.Security.Cryptography;
using DistributedFileFragmentor.Application;
using DistributedFileFragmentor.Application.Features.FileOperations.Fragmentation;
using DistributedFileFragmentor.Application.Features.FileOperations.Reassembly;
using DistributedFileFragmentor.Infrastructure.Data;

using FluentAssertions;
using Mediator;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;

namespace DistributedFileFragmentor.Infrastructure.Tests.Integration;

[TestFixture]
public class EndToEndTests
{
    private IServiceProvider _serviceProvider = null!;
    private string _tempDirectory = null!;

    [SetUp]
    public async Task SetUp() // Change to async Task
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "EndToEndTests", Guid.NewGuid().ToString());
        Directory.CreateDirectory(_tempDirectory);

        var dbName = $"TestDb_{Guid.NewGuid():N}"; // Use 'N' for cleaner names
        var connectionString = $"Server=(localdb)\\mssqllocaldb;Database={dbName};Trusted_Connection=True;Encrypt=False;";

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString,
                ["Storage:FileSystem:BasePath"] = Path.Combine(_tempDirectory, "FileStorage")
            })
            .Build();

        var services = new ServiceCollection();
        services.AddApplicationServices();
        services.AddInfrastructureServices(configuration);
        services.AddLogging();

        _serviceProvider = services.BuildServiceProvider();

        // --- ADD THIS BLOCK TO FIX THE ERROR ---
        // Resolve the DbContext and ensure the database is physically created
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // EnsureCreated creates the database and the tables defined in your configurations
        await dbContext.Database.EnsureCreatedAsync();
        // ---------------------------------------
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_serviceProvider is IServiceProvider sp)
        {
            using var scope = sp.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Deletes the physical database and the .mdf file
            await dbContext.Database.EnsureDeletedAsync();
        }

        // 1. Dispose the ServiceProvider to release all registered services (Fixes NUnit1032)
        if (_serviceProvider is IDisposable disposable)
        {
            disposable.Dispose();
        }

        // 2. Clean up the physical test directory
        if (Directory.Exists(_tempDirectory))
        {
            try
            {
                Directory.Delete(_tempDirectory, true);
            }
            catch (IOException)
            {
                // Sometimes files are still being released by the OS; 
                // in a test environment, a simple catch or retry is acceptable.
            }
        }
    }

    [TestCase(1 * 1024 * 1024, "1MB_TestFile.bin")] // 1MB
    [TestCase(10 * 1024 * 1024, "10MB_TestFile.bin")] // 10MB
    public async Task FragmentAndReassemble_Should_ProduceIdenticalFile(int fileSize, string fileName)
    {
        // 1. Arrange: Create a random file and get its hash
        var originalFilePath = Path.Combine(_tempDirectory, fileName);
        var reassembledFilePath = Path.Combine(_tempDirectory, "reassembled_" + fileName);

        var randomBytes = new byte[fileSize];
        Random.Shared.NextBytes(randomBytes);
        await File.WriteAllBytesAsync(originalFilePath, randomBytes);

        string originalHash;
        await using (var originalStream = File.OpenRead(originalFilePath))
        {
            originalHash = Convert.ToHexString(await SHA256.HashDataAsync(originalStream));
        }

        var mediator = _serviceProvider.GetRequiredService<IMediator>();

        // 2. Act: Fragment the file
        var fragmentResult = await mediator.Send(new FragmentFilesCommand([originalFilePath]));
        var fileId = fragmentResult.SuccessfulFiles[originalFilePath];

        // 3. Act: Reassemble the file
        await mediator.Send(new ReassembleFilesCommand([new ReassemblyRequest(fileId, reassembledFilePath)]));

        // 4. Assert: Verify the reassembled file's hash matches the original
        string reassembledHash;
        await using (var reassembledStream = File.OpenRead(reassembledFilePath))
        {
            reassembledHash = Convert.ToHexString(await SHA256.HashDataAsync(reassembledStream));
        }

        reassembledHash.Should().Be(originalHash);
    }
}
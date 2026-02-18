using DistributedFileFragmentor.Infrastructure.Data;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace DistributedFileFragmentor.Console;

public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        // For Design-Time, we usually want the actual project folder
        string projectPath = Directory.GetCurrentDirectory(); 
        
        // If running from solution root, we need to point to the console project
        if (projectPath.EndsWith("DistributedFileFragmentor")) 
        {
            projectPath = Path.Combine(projectPath, "src", "DistributedFileFragmentor.Console");
        }

        // Build configuration to read the connection string from the Console project
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .SetBasePath(projectPath)
            .AddJsonFile("appsettings.json")
            .Build();

        // Set the DataDirectory for the connection string
        var appDataPath = Path.Combine(AppContext.BaseDirectory, "App_Data");
        if (!Directory.Exists(appDataPath))
        {
            Directory.CreateDirectory(appDataPath);
        }
        AppDomain.CurrentDomain.SetData("DataDirectory", appDataPath);

        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        var connectionString = configuration.GetConnectionString("DefaultConnection");

        optionsBuilder.UseSqlServer(connectionString);

        return new AppDbContext(optionsBuilder.Options);
    }
}
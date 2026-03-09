# DistributedFileFragmentor

A .NET 9 console application implementing distributed file storage with fragmentation, multi-provider distribution, and cryptographic integrity verification.

## Architecture

### Clean Architecture Layers

```mermaid
%%{init: {'theme': 'base', 'themeVariables': { 
  'background': '#f8f9fa', 
  'primaryTextColor': '#2d3748',
  'secondaryTextColor': '#4a5568',
  'lineColor': '#718096' 
}}}%%

graph TB
    subgraph Presentation["Presentation Layer"]
        Console["DistributedFileFragmentor.Console<br/>(CLI Commands)"]
    end
    
    subgraph Infrastructure["Infrastructure Layer"]
        Infra["DistributedFileFragmentor.Infrastructure<br/>(Storage, EF Core, Resilience)"]
    end
    
    subgraph Application["Application Layer"]
        App["DistributedFileFragmentor.Application<br/>(CQRS, Abstractions)"]
    end
    
    subgraph Domain["Domain Layer"]
        Dom["DistributedFileFragmentor.Domain<br/>(Entities, Value Objects)"]
    end
    
    subgraph Shared["Shared Layer"]
        Common["DistributedFileFragmentor.Shared.Common<br/>(Utilities)"]
    end
    
    Console -->|depends on| Infra
    Console -->|depends on| App
    Console -->|depends on| Dom
    Console -->|depends on| Common
    
    Infra -->|implements| App
    Infra -->|depends on| Dom
    Infra -->|depends on| Common
    
    App -->|depends on| Dom
    App -->|depends on| Common
    
    Dom -->|no dependencies| Dom
    Common -->|no dependencies| Common
    
    style Presentation fill:#e8f5e9,stroke:#388e3c,stroke-width:2px,color:#2d3748
    style Console fill:#c8e6c9,stroke:#388e3c,stroke-width:2px,color:#2d3748
    style Infrastructure fill:#e8f5e9,stroke:#388e3c,stroke-width:2px,color:#2d3748
    style Infra fill:#c8e6c9,stroke:#388e3c,stroke-width:2px,color:#2d3748
    style Application fill:#e8f5e9,stroke:#388e3c,stroke-width:2px,color:#2d3748
    style App fill:#c8e6c9,stroke:#388e3c,stroke-width:2px,color:#2d3748
    style Domain fill:#e8f5e9,stroke:#388e3c,stroke-width:2px,color:#2d3748
    style Dom fill:#c8e6c9,stroke:#388e3c,stroke-width:2px,color:#2d3748
    style Shared fill:#e8f5e9,stroke:#388e3c,stroke-width:2px,color:#2d3748
    style Common fill:#c8e6c9,stroke:#388e3c,stroke-width:2px,color:#2d3748
```

**Layer Responsibilities:**
- **Domain**: Entities (FileMetadata, ChunkMetadata, UploadSession), value objects, enums
- **Application**: CQRS commands/handlers, abstractions (IAppDbContext, IStorageProvider, ICleanupService)
- **Infrastructure**: EF Core, storage providers (FileSystem, Database), resilience patterns
- **Presentation**: CLI commands with System.CommandLine
- **Shared.Common**: Cross-cutting utilities (ReadOnlyMemoryStream)

## Core Features

- **File Fragmentation**: Adaptive chunking (50-500MB) with SHA-256 hashing
- **Batch Operations**: Parallel processing with isolated DbContext scopes
- **Multi-Provider Storage**: Round-robin distribution (FileSystem + Database BLOB)
- **Reassembly**: Parallel chunk downloads with sequential writes and integrity verification
- **Deletion**: Idempotent chunk cleanup with partial failure recovery
- **Maintenance**: Orphaned chunk cleanup with dry-run mode
- **Storage Insights**: Multi-format reporting (Console, JSON, CSV, Markdown)
- **Resilience**: Exponential backoff retry + circuit breaker patterns
- **Security**: Path traversal prevention, symlink detection, glob pattern validation

## Technology Stack

- .NET 9 with EF Core 9 + SQL Server LocalDB
- Mediator.SourceGenerator (reflection-free CQRS)
- ZLogger (zero-allocation logging)
- System.CommandLine 2.0.3
- NUnit 4.4.0 + NSubstitute 5.3.0 + FluentAssertions 8.8.0

## Prerequisites

- .NET 9 SDK
- SQL Server LocalDB

## Setup

```cmd
# Initialize database
dotnet ef database update --project src/ClassLibraries/DistributedFileFragmentor.Infrastructure --startup-project src/Presentation/DistributedFileFragmentor.Console

# Build
dotnet build --configuration Release
```

## Usage

### Fragment Files (Single or Batch)
```cmd
# Single file
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- fragment --files "C:\path\to\file.zip"

# Multiple files with glob patterns
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- fragment --files "C:\data\*.zip" "C:\docs\*.pdf"
```

### Reassemble Files (Single or Batch)
```cmd
# Single file
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- reassemble --ids "a1b2c3d4-e5f6-7890-abcd-ef1234567890" --output "C:\restored\file.zip"

# Multiple files to directory
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- reassemble --ids "guid1" "guid2" --output "C:\restored"
```

### Delete Files (Single, Batch, or All)
```cmd
# Single file
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- delete --ids "a1b2c3d4-e5f6-7890-abcd-ef1234567890"

# Multiple files
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- delete --ids "guid1" "guid2"

# Delete all files (requires confirmation)
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- delete --all
```

### Storage Insights
```cmd
# Console view
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- storage-insights --detailed --debug

# Export reports
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- storage-insights --format json --output report.json
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- storage-insights --format csv --output ./reports/
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- storage-insights --format markdown --output report.md
```

### Cleanup Orphaned Chunks
```cmd
# Dry run (preview orphaned chunks)
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- cleanup --dry-run

# Execute cleanup (delete orphaned chunks)
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- cleanup

# Filter by provider (case-insensitive)
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- cleanup --provider filesystem
dotnet run --project src/Presentation/DistributedFileFragmentor.Console -- cleanup --provider database
```

## Key Implementation Details

### DbContext Concurrency Fix
All file operations (single and batch) use `IServiceScopeFactory` to create an isolated child scope per file, resolving a fresh `IAppDbContext` instance per task. This prevents DbContext sharing violations across parallel operations. Orchestration is centralized in `BatchOrchestrator`.

### Race Condition Handling
`FileFragmentationService` catches `DbUpdateException` on unique hash constraint violations (`IX_FileMetadata_Hash`), queries the existing record, and returns the cached FileId — enabling transparent deduplication.

### EF Core Query Translation
`GetStorageStateHandler` splits queries: server-side data load + client-side GroupBy to avoid translation errors.

### Stream Seekability
`FileReassemblyService` buffers downloaded chunks to `MemoryStream` for hash verification (requires seekable streams).

### Adaptive Chunking
- < 100MB: Single chunk
- 100-500MB: 50MB chunks
- 500MB-2GB: 100MB chunks
- 2-10GB: 200MB chunks
- \> 10GB: 500MB chunks

### Memory Efficiency
- `MemoryPool<byte>` for chunk buffering
- `ArrayPool<byte>` for database streaming (25% memory reduction)
- Producer-consumer pattern with bounded channels

### Resilience
- Retry: 3 attempts, exponential backoff (200ms-10s), decorrelated jitter
- Circuit Breaker: 3-failure threshold, 60s timeout, lock-free state machine

## Testing

```cmd
dotnet test --configuration Release
```

**Coverage**: 55 tests (Console.Tests only in current structure)

## Configuration

Edit `appsettings.json`:

```json
{
  "Storage": {
    "FileSystem": {
      "BasePath": "D:\\FileStorageChunks"
    }
  },
  "ConnectionStrings": {
    "DefaultConnection": "Data Source=(localdb)\\MSSQLLocalDB;Initial Catalog=DistributedFileFragmentor;Integrated Security=True"
  }
}
```

## Project Structure

```
src/
├── ClassLibraries/
│   ├── Domain/                    # Entities, value objects, enums
│   ├── Application/               # CQRS, abstractions, features
│   │   ├── Abstractions/Services/ # IFileFragmentationService, IFileDeletionService, IFileReassemblyService
│   │   ├── Services/              # FileFragmentationService, FileDeletionService, FileReassemblyService
│   │   ├── Features/FileOperations/
│   │   │   ├── BatchOrchestrator.cs        # Shared parallel execution infrastructure
│   │   │   ├── FileOperationExtensions.cs  # Single-file ergonomic wrappers
│   │   │   ├── Deletion/          # DeleteFilesCommand, DeleteFilesHandler, DeleteFilesResult, DeleteFileResult
│   │   │   ├── Fragmentation/     # FragmentFilesCommand, FragmentFilesHandler, FragmentFilesResult
│   │   │   └── Reassembly/        # ReassembleFilesCommand, ReassembleFilesHandler, ReassembleFilesResult
│   │   ├── Features/Maintenance/
│   │   └── Features/StorageExploration/
│   ├── Infrastructure/            # EF Core, storage, resilience
│   └── Shared.Common/             # Utilities (ReadOnlyMemoryStream)
└── Presentation/
    └── Console/                   # CLI commands, services, validators

tests/
└── Presentation/
    └── Console.Tests/             # 55 tests
```

## Known Limitations

- Windows-only (SQL Server LocalDB)
- Single-machine design (no distributed coordination)
- No compression or encryption
- Fixed round-robin distribution

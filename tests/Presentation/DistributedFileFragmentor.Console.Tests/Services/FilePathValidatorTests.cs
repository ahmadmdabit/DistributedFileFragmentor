using DistributedFileFragmentor.Console.Services;

using FluentAssertions;

using NUnit.Framework;

namespace DistributedFileFragmentor.Console.Tests.Services;

[TestFixture]
public class FilePathValidatorTests
{
    private FilePathValidator validator;

    [SetUp]
    public void SetUp()
    {
        validator = new FilePathValidator();
    }

    [Test]
    public void ValidatePath_WithValidAbsolutePath_ShouldReturnSuccess()
    {
        // Arrange
        var validPath = Path.Combine(Path.GetTempPath(), "test");

        // Act
        var result = validator.ValidatePath(validPath);

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Test]
    public void ValidatePath_WithNullPath_ShouldReturnFail()
    {
        // Act
        var result = validator.ValidatePath(null!);

        // Assert
        result.IsValid.Should().BeFalse();
        result.ErrorMessage.Should().Contain("empty");
    }

    [Test]
    public void ValidatePath_WithEmptyPath_ShouldReturnFail()
    {
        // Act
        var result = validator.ValidatePath(string.Empty);

        // Assert
        result.IsValid.Should().BeFalse();
    }

    [Test]
    public void ValidatePath_WithPathTraversalAttempt_ShouldReturnFail()
    {
        // Arrange
        var maliciousPath = Path.Combine(Path.GetTempPath(), "..", "..", "etc", "passwd");

        // Act
        var result = validator.ValidatePath(maliciousPath);

        // Assert
        result.IsValid.Should().BeFalse();
    }

    [Test]
    public void ValidateGlobPattern_WithValidWildcardPattern_ShouldReturnSuccess()
    {
        // Arrange
        var pattern = "*.txt";

        // Act
        var result = validator.ValidateGlobPattern(pattern);

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Test]
    public void ValidateGlobPattern_WithNullPattern_ShouldReturnFail()
    {
        // Act
        var result = validator.ValidateGlobPattern(null!);

        // Assert
        result.IsValid.Should().BeFalse();
    }

    [Test]
    public void ValidateGlobPattern_WithQuestionMarkPattern_ShouldReturnSuccess()
    {
        // Arrange
        var pattern = "file?.dat";

        // Act
        var result = validator.ValidateGlobPattern(pattern);

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Test]
    public void ValidateGlobPattern_WithComplexPattern_ShouldReturnSuccess()
    {
        // Arrange
        var pattern = "**/*.log";

        // Act
        var result = validator.ValidateGlobPattern(pattern);

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Test]
    public void ValidatePath_WithRelativePath_ShouldReturnSuccess()
    {
        // Arrange
        var relativePath = "subfolder/file.txt";

        // Act
        var result = validator.ValidatePath(relativePath);

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Test]
    public void ValidatePath_WithInvalidCharacters_ShouldReturnFail()
    {
        // Arrange - use invalid characters like quotes or pipes
        var invalidPath = "file|name.txt";

        // Act
        var result = validator.ValidatePath(invalidPath);

        // Assert
        result.IsValid.Should().BeFalse();
        result.ErrorMessage.Should().Contain("invalid characters");
    }

    [Test]
    public void ValidatePath_WithWhitespaceOnlyPath_ShouldReturnFail()
    {
        // Act
        var result = validator.ValidatePath("   ");

        // Assert
        result.IsValid.Should().BeFalse();
    }

    [Test]
    public void ValidateGlobPattern_WithTooManyWildcards_ShouldReturnFail()
    {
        // Arrange - create pattern with more than MaxWildcards (10)
        var pattern = "*?*?*?*?*?*?*?*?*?*?*?";

        // Act
        var result = validator.ValidateGlobPattern(pattern);

        // Assert
        result.IsValid.Should().BeFalse();
        result.ErrorMessage.Should().Contain("too many wildcards");
    }

    [Test]
    public void ValidateGlobPattern_WithBroadPattern_ShouldReturnSuccess()
    {
        // Act - broad patterns are now allowed with warnings
        var result = validator.ValidateGlobPattern("*");

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Test]
    public void ValidateGlobPattern_WithBroadWildcardDotPattern_ShouldReturnSuccess()
    {
        // Act - broad patterns are now allowed with warnings
        var result = validator.ValidateGlobPattern("*.*");

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Test]
    public void ValidatePath_WithExceptionDuringValidation_ShouldReturnFail()
    {
        // Arrange - use invalid path characters that cause exception
        var invalidPath = "\0";

        // Act
        var result = validator.ValidatePath(invalidPath);

        // Assert
        result.IsValid.Should().BeFalse();
        result.ErrorMessage.Should().Contain("invalid characters");
    }

    [Test]
    public void ValidateGlobPattern_WithMaxResultsParameter_ShouldReturnSuccess()
    {
        // Arrange
        var pattern = "*.txt";

        // Act
        var result = validator.ValidateGlobPattern(pattern, maxResults: 500);

        // Assert
        result.IsValid.Should().BeTrue();
    }

    [Test]
    public void ValidatePath_WithSymlinkInPath_ShouldReturnFail()
    {
        // Arrange - Lines 96, 141: symlink detection in path hierarchy
        var tempDir = Path.Combine(Path.GetTempPath(), $"SymlinkTest_{Guid.NewGuid()}");
        var targetDir = Path.Combine(Path.GetTempPath(), $"TargetDir_{Guid.NewGuid()}");
        var symlinkPath = Path.Combine(tempDir, "symlink");

        try
        {
            Directory.CreateDirectory(targetDir);
            Directory.CreateDirectory(tempDir);

            // Create a symbolic link (requires admin on Windows or developer mode)
            try
            {
                Directory.CreateSymbolicLink(symlinkPath, targetDir);
                var testFile = Path.Combine(symlinkPath, "test.txt");

                // Act
                var result = validator.ValidatePath(testFile);

                // Assert - Should detect symlink in path hierarchy
                result.IsValid.Should().BeFalse();
                result.ErrorMessage.Should().Contain("Symlink");
            }
            catch (IOException)
            {
                // Symlink creation failed (no permissions) - skip test
                Assert.Inconclusive("Cannot create symlinks on this system");
            }
        }
        finally
        {
            if (Directory.Exists(symlinkPath))
                Directory.Delete(symlinkPath, true);
            if (Directory.Exists(targetDir))
                Directory.Delete(targetDir, true);
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Test]
    public void ValidatePath_WithFileSymlink_OutsideScope_ShouldReturnFail()
    {
        // Arrange - Lines 146-150: file-level symlink validation
        var tempDir = Path.Combine(Path.GetTempPath(), $"FileLinkTest_{Guid.NewGuid()}");
        var targetFile = Path.Combine(Path.GetTempPath(), $"target_{Guid.NewGuid()}.txt");
        var symlinkFile = Path.Combine(tempDir, "link.txt");

        try
        {
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(targetFile, "content");

            // Create a file symbolic link
            try
            {
                File.CreateSymbolicLink(symlinkFile, targetFile);

                // Act - symlink points outside current directory
                var result = validator.ValidatePath(symlinkFile);

                // Assert
                result.IsValid.Should().BeFalse();
                result.ErrorMessage.Should().Contain("outside allowed directory");
            }
            catch (IOException)
            {
                // Symlink creation failed - skip test
                Assert.Inconclusive("Cannot create file symlinks on this system");
            }
        }
        finally
        {
            if (File.Exists(symlinkFile))
                File.Delete(symlinkFile);
            if (File.Exists(targetFile))
                File.Delete(targetFile);
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    [Test]
    public void ValidatePath_WithExceptionInSymlinkCheck_ShouldContinue()
    {
        // Arrange - Lines 100-101, 104-105: exception handling in HasSymlinkInPath
        // This tests the catch block that allows validation to continue when directory check fails
        var deepPath = Path.Combine(Path.GetTempPath(), "a", "b", "c", "d", "e", "file.txt");

        // Act - path with non-existent intermediate directories
        var result = validator.ValidatePath(deepPath);

        // Assert - should succeed despite inaccessible parent directories
        result.IsValid.Should().BeTrue();
    }

    [Test]
    public void ValidatePath_WithPathContainingException_ShouldReturnFail()
    {
        // Arrange - Lines 156-158: exception handling in ValidatePath
        // Use a path with invalid characters that GetFullPath can't handle
        var invalidPath = "C:\\test\0file.txt"; // null character is invalid

        // Act
        var result = validator.ValidatePath(invalidPath);

        // Assert
        result.IsValid.Should().BeFalse();
        result.ErrorMessage.Should().Contain("invalid characters");
    }

    [Test]
    public void ValidatePath_WithFileSymlinkInsideScope_ShouldReturnSuccess()
    {
        // Arrange - Lines 146-152: file symlink within allowed scope
        var currentDir = Directory.GetCurrentDirectory();
        var targetFile = Path.Combine(currentDir, $"target_{Guid.NewGuid()}.txt");
        var symlinkFile = Path.Combine(currentDir, $"link_{Guid.NewGuid()}.txt");

        try
        {
            File.WriteAllText(targetFile, "content");

            try
            {
                File.CreateSymbolicLink(symlinkFile, targetFile);

                // Act - symlink within current directory scope
                var result = validator.ValidatePath(symlinkFile);

                // Assert - should succeed as target is within scope
                result.IsValid.Should().BeTrue();
            }
            catch (IOException)
            {
                Assert.Inconclusive("Cannot create file symlinks on this system");
            }
        }
        finally
        {
            if (File.Exists(symlinkFile))
                File.Delete(symlinkFile);
            if (File.Exists(targetFile))
                File.Delete(targetFile);
        }
    }
}
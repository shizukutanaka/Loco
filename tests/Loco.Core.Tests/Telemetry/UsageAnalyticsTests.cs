using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using Loco.Core.Telemetry;

namespace Loco.Core.Tests.Telemetry;

public class UsageAnalyticsTests
{
    [Fact]
    public async Task SaveSessionAsync_WithCorruptedAnalyticsFile_ThrowsAndPreservesOriginalFile()
    {
        using var context = new TestContext();
        var validJson = JsonSerializer.Serialize(new[]
        {
            new UsageAnalytics.UsageStatistics { Version = "1.0.0" },
            new UsageAnalytics.UsageStatistics { Version = "1.1.0" }
        });
        var corruptedJson = validJson[..^1];
        corruptedJson.Should().Contain("1.0.0").And.Contain("1.1.0");
        await File.WriteAllTextAsync(context.AnalyticsFile, corruptedJson);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => context.Analytics.SaveSessionAsync());

        exception.Message.Should().Contain("usage analytics");
        exception.InnerException.Should().NotBeNull();
        (await File.ReadAllTextAsync(context.AnalyticsFile)).Should().Be(corruptedJson);
    }

    [Fact]
    public async Task SaveSessionAsync_WithNullEntryInAnalyticsFile_ThrowsInvalidDataException()
    {
        using var context = new TestContext();
        await File.WriteAllTextAsync(context.AnalyticsFile, "[null]");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => context.Analytics.SaveSessionAsync());

        exception.Message.Should().Contain("null");
        (await File.ReadAllTextAsync(context.AnalyticsFile)).Should().Be("[null]");
    }

    [Fact]
    public async Task SaveSessionAsync_WithValidExistingFile_PreservesExistingSessions()
    {
        using var context = new TestContext();
        var existingJson = JsonSerializer.Serialize(new[]
        {
            new UsageAnalytics.UsageStatistics { Version = "1.0.0" }
        });
        await File.WriteAllTextAsync(context.AnalyticsFile, existingJson);

        await context.Analytics.SaveSessionAsync();

        var savedJson = await File.ReadAllTextAsync(context.AnalyticsFile);
        var sessions = JsonSerializer.Deserialize<List<UsageAnalytics.UsageStatistics>>(savedJson);
        sessions.Should().HaveCount(2);
        sessions.Should().Contain(s => s.Version == "1.0.0");
        sessions.Should().Contain(s => s.Version == "test-version");
    }

    [Fact]
    public async Task SaveSessionAsync_WhenSaveFails_PropagatesException()
    {
        using var context = new TestContext();
        var blockingFile = Path.Combine(context.DirectoryPath, "blocking-file");
        await File.WriteAllTextAsync(blockingFile, "not a directory");
        context.SetAnalyticsFile(Path.Combine(blockingFile, "usage-analytics.json"));

        var action = () => context.Analytics.SaveSessionAsync();

        await action.Should().ThrowAsync<IOException>();
    }

    private sealed class TestContext : IDisposable
    {
        private readonly UsageAnalytics _analytics;

        public TestContext()
        {
            DirectoryPath = Path.Combine(Path.GetTempPath(), $"loco-analytics-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(DirectoryPath);
            AnalyticsFile = Path.Combine(DirectoryPath, "usage-analytics.json");
            _analytics = new UsageAnalytics("test-version", enabled: true);
            SetAnalyticsFile(AnalyticsFile);
        }

        public UsageAnalytics Analytics => _analytics;
        public string DirectoryPath { get; }
        public string AnalyticsFile { get; private set; }

        public void SetAnalyticsFile(string analyticsFile)
        {
            typeof(UsageAnalytics)
                .GetField("_analyticsFile", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(_analytics, analyticsFile);
            AnalyticsFile = analyticsFile;
        }

        public void Dispose()
        {
            _analytics.Dispose();
            if (Directory.Exists(DirectoryPath))
            {
                Directory.Delete(DirectoryPath, recursive: true);
            }
        }
    }
}

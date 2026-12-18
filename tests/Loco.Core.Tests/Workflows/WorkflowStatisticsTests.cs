using System.Text.Json;
using FluentAssertions;
using Loco.Core.Workflows;

namespace Loco.Core.Tests.Workflows;

public class WorkflowStatisticsTests
{
    [Fact]
    public void Constructor_WithCorruptedStatsFile_ThrowsInvalidDataException()
    {
        using var context = new TestContext();
        File.WriteAllText(context.StatsFile, "[{\"WorkflowId\":\"FlowA\"");

        var exception = Assert.Throws<InvalidDataException>(() => new WorkflowStatistics(context.StatsFile));

        exception.Message.Should().Contain("workflow statistics").And.Contain(context.StatsFile);
        exception.InnerException.Should().NotBeNull();
    }

    [Fact]
    public void Constructor_WithCorruptedStatsFile_PreservesOriginalFile()
    {
        using var context = new TestContext();
        var validJson = JsonSerializer.Serialize(new[]
        {
            new WorkflowStats { WorkflowId = "FlowA" },
            new WorkflowStats { WorkflowId = "FlowB" }
        });
        var corruptedJson = validJson[..^1];
        corruptedJson.Should().Contain("FlowA").And.Contain("FlowB");
        File.WriteAllText(context.StatsFile, corruptedJson);

        Assert.Throws<InvalidDataException>(() => new WorkflowStatistics(context.StatsFile));

        File.ReadAllText(context.StatsFile).Should().Be(corruptedJson);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    public void Constructor_WithNonArrayRootInStatsFile_ThrowsInvalidDataException(string json)
    {
        using var context = new TestContext();
        File.WriteAllText(context.StatsFile, json);

        var exception = Assert.Throws<InvalidDataException>(() => new WorkflowStatistics(context.StatsFile));

        exception.Message.Should().Contain(context.StatsFile);
        File.ReadAllText(context.StatsFile).Should().Be(json);
    }

    [Fact]
    public void Constructor_WithNullEntryInStatsFile_ThrowsInvalidDataException()
    {
        using var context = new TestContext();
        File.WriteAllText(context.StatsFile, "[null]");

        var exception = Assert.Throws<InvalidDataException>(() => new WorkflowStatistics(context.StatsFile));

        exception.Message.Should().Contain("null");
        File.ReadAllText(context.StatsFile).Should().Be("[null]");
    }

    [Theory]
    [InlineData("[{\"WorkflowId\":null}]")]
    [InlineData("[{\"WorkflowId\":\"\"}]")]
    [InlineData("[{}]")]
    public void Constructor_WithMissingWorkflowIdInStatsFile_ThrowsInvalidDataException(string json)
    {
        using var context = new TestContext();
        File.WriteAllText(context.StatsFile, json);

        var exception = Assert.Throws<InvalidDataException>(() => new WorkflowStatistics(context.StatsFile));

        exception.Message.Should().Contain("workflow ID");
        File.ReadAllText(context.StatsFile).Should().Be(json);
    }

    [Fact]
    public void RecordExecution_WithValidPersistenceFile_RoundTripsStats()
    {
        using var context = new TestContext();
        var statistics = new WorkflowStatistics(context.StatsFile);

        statistics.RecordExecution("FlowA", success: true, TimeSpan.FromMilliseconds(100));
        statistics.RecordExecution("FlowA", success: false, TimeSpan.FromMilliseconds(300));

        var reloaded = new WorkflowStatistics(context.StatsFile);
        var stats = reloaded.GetStats("FlowA");
        stats.Should().NotBeNull();
        stats!.WorkflowId.Should().Be("FlowA");
        stats.TotalExecutions.Should().Be(2);
        stats.SuccessfulExecutions.Should().Be(1);
        stats.FailedExecutions.Should().Be(1);
        stats.TotalDuration.Should().Be(TimeSpan.FromMilliseconds(400));
        stats.AverageDuration.Should().Be(TimeSpan.FromMilliseconds(200));
        stats.MinDuration.Should().Be(TimeSpan.FromMilliseconds(100));
        stats.MaxDuration.Should().Be(TimeSpan.FromMilliseconds(300));
        stats.LastExecutionTime.Should().NotBeNull();
    }

    [Fact]
    public void RecordExecution_WhenSaveFails_PropagatesException()
    {
        using var context = new TestContext();
        var blockingFile = Path.Combine(context.DirectoryPath, "blocking-file");
        File.WriteAllText(blockingFile, "not a directory");
        var statistics = new WorkflowStatistics(Path.Combine(blockingFile, "workflow-stats.json"));

        var action = () => statistics.RecordExecution("FlowA", success: true, TimeSpan.FromMilliseconds(1));

        action.Should().Throw<IOException>();
    }

    private sealed class TestContext : IDisposable
    {
        public TestContext()
        {
            DirectoryPath = Path.Combine(Path.GetTempPath(), $"loco-workflow-statistics-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(DirectoryPath);
            StatsFile = Path.Combine(DirectoryPath, "workflow-stats.json");
        }

        public string DirectoryPath { get; }
        public string StatsFile { get; }

        public void Dispose()
        {
            if (Directory.Exists(DirectoryPath))
            {
                Directory.Delete(DirectoryPath, recursive: true);
            }
        }
    }
}

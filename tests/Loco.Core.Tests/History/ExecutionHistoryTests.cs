using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using Loco.Core.History;

namespace Loco.Core.Tests.History;

public class ExecutionHistoryTests
{
    [Fact]
    public async Task GetHistoryAsync_WithCorruptedHistoryFile_ThrowsInvalidDataException()
    {
        using var context = new TestContext();
        await File.WriteAllTextAsync(context.HistoryFile, "[{\"flowName\":\"FlowA\"");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => context.History.GetHistoryAsync());

        exception.Message.Should().Contain("execution history");
        exception.InnerException.Should().NotBeNull();
    }

    [Fact]
    public async Task AddEntryAsync_WithCorruptedHistoryFile_ThrowsAndPreservesOriginalFile()
    {
        using var context = new TestContext();
        var validJson = JsonSerializer.Serialize(new[]
        {
            new ExecutionHistory.HistoryEntry { FlowName = "FlowA" },
            new ExecutionHistory.HistoryEntry { FlowName = "FlowB" }
        });
        var corruptedJson = validJson[..^1];
        corruptedJson.Should().Contain("FlowA").And.Contain("FlowB");
        await File.WriteAllTextAsync(context.HistoryFile, corruptedJson);
        var entry = new ExecutionHistory.HistoryEntry { FlowName = "NewFlow" };

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => context.History.AddEntryAsync(entry));

        exception.InnerException.Should().NotBeNull();
        (await File.ReadAllTextAsync(context.HistoryFile)).Should().Be(corruptedJson);
    }

    [Fact]
    public async Task GetHistoryAsync_WithNullEntryInHistoryFile_ThrowsInvalidDataException()
    {
        using var context = new TestContext();
        await File.WriteAllTextAsync(context.HistoryFile, "[null]");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => context.History.GetHistoryAsync());

        exception.Message.Should().Contain("null");
    }

    [Fact]
    public async Task AddThenGetHistory_WithValidFile_RoundTripsEntry()
    {
        using var context = new TestContext();
        var entry = new ExecutionHistory.HistoryEntry
        {
            FlowName = "FlowA",
            Status = ExecutionHistory.ExecutionStatus.Success,
            DurationMs = 12.5
        };

        await context.History.AddEntryAsync(entry);
        var entries = await context.History.GetHistoryAsync();

        entries.Should().HaveCount(1);
        entries[0].FlowName.Should().Be("FlowA");
        entries[0].Status.Should().Be(ExecutionHistory.ExecutionStatus.Success);
    }

    [Fact]
    public async Task GetHistoryAsync_WhenFileDoesNotExist_ReturnsEmptyList()
    {
        using var context = new TestContext();

        var entries = await context.History.GetHistoryAsync();

        entries.Should().BeEmpty();
    }

    [Fact]
    public async Task AddEntryAsync_WhenSaveFails_PropagatesException()
    {
        using var context = new TestContext();
        var blockingFile = Path.Combine(context.DirectoryPath, "blocking-file");
        await File.WriteAllTextAsync(blockingFile, "not a directory");
        context.SetHistoryFile(Path.Combine(blockingFile, "execution-history.json"));

        var action = () => context.History.AddEntryAsync(new ExecutionHistory.HistoryEntry { FlowName = "FlowA" });

        await action.Should().ThrowAsync<IOException>();
    }

    private sealed class TestContext : IDisposable
    {
        private readonly ExecutionHistory _history;

        public TestContext()
        {
            DirectoryPath = Path.Combine(Path.GetTempPath(), $"loco-history-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(DirectoryPath);
            HistoryFile = Path.Combine(DirectoryPath, "execution-history.json");
            _history = new ExecutionHistory();
            SetHistoryFile(HistoryFile);
        }

        public ExecutionHistory History => _history;
        public string DirectoryPath { get; }
        public string HistoryFile { get; private set; }

        public void SetHistoryFile(string historyFile)
        {
            typeof(ExecutionHistory)
                .GetField("_historyFile", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(_history, historyFile);
            HistoryFile = historyFile;
        }

        public void Dispose()
        {
            _history.Dispose();
            if (Directory.Exists(DirectoryPath))
            {
                Directory.Delete(DirectoryPath, recursive: true);
            }
        }
    }
}

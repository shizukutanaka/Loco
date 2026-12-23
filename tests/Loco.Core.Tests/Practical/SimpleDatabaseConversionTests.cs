using Loco.Core.Practical;
using Assert = Xunit.Assert;
using Microsoft.Data.Sqlite;

namespace Loco.Core.Tests.Practical;

public class SimpleDatabaseConversionTests
{
    [Fact]
    public async Task QueryAsync_ReturnsMappedObjects_WhenValuesAreValid()
    {
        await using var keepAlive = new SqliteConnection("Data Source=valid-conversion;Mode=Memory;Cache=Shared");
        await keepAlive.OpenAsync();
        var db = CreateDatabase("valid-conversion");
        await db.ExecuteAsync("CREATE TABLE users (Id INTEGER, Name TEXT)");
        await db.ExecuteAsync("INSERT INTO users (Id, Name) VALUES (1, 'Alice')");

        var users = await db.QueryAsync<TestUser>("SELECT Id, Name FROM users");

        var user = Assert.Single(users);
        Assert.Equal(1, user.Id);
        Assert.Equal("Alice", user.Name);
    }

    [Fact]
    public async Task ExecuteScalarAsync_ReturnsDefault_WhenResultIsDbNull()
    {
        await using var keepAlive = new SqliteConnection("Data Source=scalar-null;Mode=Memory;Cache=Shared");
        await keepAlive.OpenAsync();
        var db = CreateDatabase("scalar-null");
        await db.ExecuteAsync("CREATE TABLE values_table (Value INTEGER)");
        await db.ExecuteAsync("INSERT INTO values_table (Value) VALUES (NULL)");

        var result = await db.ExecuteScalarAsync<int>("SELECT Value FROM values_table");

        Assert.Equal(0, result);
    }

    [Fact]
    public async Task ExecuteScalarAsync_ThrowsInvalidDataException_WhenValueCannotConvert()
    {
        await using var keepAlive = new SqliteConnection("Data Source=scalar-invalid;Mode=Memory;Cache=Shared");
        await keepAlive.OpenAsync();
        var db = CreateDatabase("scalar-invalid");
        await db.ExecuteAsync("CREATE TABLE values_table (Value TEXT)");
        await db.ExecuteAsync("INSERT INTO values_table (Value) VALUES ('not-a-number')");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            db.ExecuteScalarAsync<int>("SELECT Value FROM values_table"));

        Assert.Contains("scalar result", exception.Message);
        Assert.Contains(typeof(int).Name, exception.Message);
    }

    [Fact]
    public async Task ExecuteScalarAsync_ReturnsValue_WhenTargetIsNullable()
    {
        await using var keepAlive = new SqliteConnection("Data Source=scalar-nullable;Mode=Memory;Cache=Shared");
        await keepAlive.OpenAsync();
        var db = CreateDatabase("scalar-nullable");
        await db.ExecuteAsync("CREATE TABLE values_table (Value INTEGER)");
        await db.ExecuteAsync("INSERT INTO values_table (Value) VALUES (42)");

        var result = await db.ExecuteScalarAsync<int?>("SELECT Value FROM values_table");

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task ExecuteScalarAsync_ConvertsValidNumericValue()
    {
        await using var keepAlive = new SqliteConnection("Data Source=scalar-valid;Mode=Memory;Cache=Shared");
        await keepAlive.OpenAsync();
        var db = CreateDatabase("scalar-valid");
        await db.ExecuteAsync("CREATE TABLE values_table (Value INTEGER)");
        await db.ExecuteAsync("INSERT INTO values_table (Value) VALUES (1)");
        await db.ExecuteAsync("INSERT INTO values_table (Value) VALUES (2)");

        var result = await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM values_table");

        Assert.Equal(2, result);
    }

    [Fact]
    public async Task QueryAsync_ReturnsNullableProperty_WhenValueIsValid()
    {
        await using var keepAlive = new SqliteConnection("Data Source=nullable-query-conversion;Mode=Memory;Cache=Shared");
        await keepAlive.OpenAsync();
        var db = CreateDatabase("nullable-query-conversion");
        await db.ExecuteAsync("CREATE TABLE users (Id INTEGER, Score INTEGER)");
        await db.ExecuteAsync("INSERT INTO users (Id, Score) VALUES (1, 42)");

        var users = await db.QueryAsync<TestNullableUser>("SELECT Id, Score FROM users");

        var user = Assert.Single(users);
        Assert.Equal(42, user.Score);
    }

    [Fact]
    public async Task TransactionQueryAsync_ReturnsNullableProperty_WhenValueIsValid()
    {
        await using var keepAlive = new SqliteConnection("Data Source=nullable-transaction-conversion;Mode=Memory;Cache=Shared");
        await keepAlive.OpenAsync();
        var db = CreateDatabase("nullable-transaction-conversion");
        await db.ExecuteAsync("CREATE TABLE users (Id INTEGER, Score INTEGER)");
        await db.ExecuteAsync("INSERT INTO users (Id, Score) VALUES (1, 42)");

        var score = await db.TransactionAsync(async tx =>
        {
            var users = await tx.QueryAsync<TestNullableUser>("SELECT Id, Score FROM users");
            return users.Single().Score;
        });

        Assert.Equal(42, score);
    }

    [Fact]
    public async Task QueryAsync_ThrowsInvalidDataException_WhenNullableColumnValueCannotConvert()
    {
        await using var keepAlive = new SqliteConnection("Data Source=invalid-nullable-query-conversion;Mode=Memory;Cache=Shared");
        await keepAlive.OpenAsync();
        var db = CreateDatabase("invalid-nullable-query-conversion");
        await db.ExecuteAsync("CREATE TABLE users (Id INTEGER, Score TEXT)");
        await db.ExecuteAsync("INSERT INTO users (Id, Score) VALUES (1, 'not-a-number')");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            db.QueryAsync<TestNullableUser>("SELECT Id, Score FROM users"));

        Assert.Contains("Score", exception.Message);
        Assert.Contains("Failed to convert", exception.Message);
        Assert.Contains(typeof(int).Name, exception.Message);
        Assert.IsType<FormatException>(exception.InnerException);
    }

    [Fact]
    public async Task QueryAsync_ThrowsInvalidDataException_WhenColumnValueCannotConvert()
    {
        await using var keepAlive = new SqliteConnection("Data Source=invalid-conversion;Mode=Memory;Cache=Shared");
        await keepAlive.OpenAsync();
        var db = CreateDatabase("invalid-conversion");
        await db.ExecuteAsync("CREATE TABLE users (Id INTEGER, Name TEXT)");
        await db.ExecuteAsync("INSERT INTO users (Id, Name) VALUES ('not-a-number', 'Alice')");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => db.QueryAsync<TestUser>("SELECT Id, Name FROM users"));

        Assert.Contains("Id", exception.Message);
        Assert.Contains(typeof(int).Name, exception.Message);
    }

    [Fact]
    public async Task TransactionQueryAsync_ThrowsInvalidDataException_WhenColumnValueCannotConvert()
    {
        await using var keepAlive = new SqliteConnection("Data Source=invalid-transaction-conversion;Mode=Memory;Cache=Shared");
        await keepAlive.OpenAsync();
        var db = CreateDatabase("invalid-transaction-conversion");
        await db.ExecuteAsync("CREATE TABLE users (Id INTEGER, Name TEXT)");
        await db.ExecuteAsync("INSERT INTO users (Id, Name) VALUES ('not-a-number', 'Alice')");

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            db.TransactionAsync<TestUser?>(async tx =>
            {
                var users = await tx.QueryAsync<TestUser>("SELECT Id, Name FROM users");
                return users.SingleOrDefault();
            }));

        Assert.Contains("Id", exception.Message);
        Assert.Contains(typeof(int).Name, exception.Message);
    }

    private static SimpleDatabase CreateDatabase(string databaseName)
    {
        var connectionString = $"Data Source={databaseName};Mode=Memory;Cache=Shared";
        return new SimpleDatabase(() => new SqliteConnection(connectionString));
    }

    private sealed class TestUser
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }

    private sealed class TestNullableUser
    {
        public int Id { get; set; }
        public int? Score { get; set; }
    }
}

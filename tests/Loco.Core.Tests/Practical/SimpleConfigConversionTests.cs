using Loco.Core.Practical;
using Assert = Xunit.Assert;

namespace Loco.Core.Tests.Practical;

public class SimpleConfigConversionTests
{
    [Fact]
    public void Get_ReturnsConvertedValue_WhenStringValueIsValid()
    {
        var config = new SimpleConfig();
        config.Set("Port", "8080");

        var result = config.Get<int>("Port", 1234);

        Assert.Equal(8080, result);
    }

    [Fact]
    public void Get_ReturnsDefaultValue_WhenKeyIsMissing()
    {
        var config = new SimpleConfig();

        var result = config.Get<int>("Missing", 1234);

        Assert.Equal(1234, result);
    }

    [Fact]
    public void Get_ThrowsInvalidDataException_WhenStringValueCannotConvert()
    {
        var config = new SimpleConfig();
        config.Set("Port", "not-a-number");

        var exception = Assert.Throws<InvalidDataException>(() => config.Get<int>("Port", 1234));

        Assert.Contains("Port", exception.Message);
        Assert.Contains(typeof(int).Name, exception.Message);
    }

    [Fact]
    public void Get_ReturnsNullableValue_WhenStringValueIsValid()
    {
        var config = new SimpleConfig();
        config.Set("OptionalPort", "8080");

        var result = config.Get<int?>("OptionalPort");

        Assert.Equal(8080, result);
    }

    [Fact]
    public void Get_ReturnsNullableValue_WhenLongValueIsValid()
    {
        var config = new SimpleConfig();
        config.Set("OptionalPort", 8080L);

        var result = config.Get<int?>("OptionalPort");

        Assert.Equal(8080, result);
    }

    [Fact]
    public void Get_ReturnsConvertedValue_WhenLongValueTargetsNonNullableInt()
    {
        var config = new SimpleConfig();
        config.Set("Port", 8080L);

        var result = config.Get<int>("Port", 1234);

        Assert.Equal(8080, result);
    }

    [Fact]
    public void Get_ThrowsInvalidDataException_WhenNullableStringValueCannotConvert()
    {
        var config = new SimpleConfig();
        config.Set("OptionalPort", "not-a-number");

        var exception = Assert.Throws<InvalidDataException>(() => config.Get<int?>("OptionalPort"));

        Assert.Contains("OptionalPort", exception.Message);
        Assert.Contains("Failed to convert", exception.Message);
        Assert.Contains(typeof(int).Name, exception.Message);
        Assert.IsType<FormatException>(exception.InnerException);
    }

    [Fact]
    public void TypedConfigGet_ReturnsNullableProperty_WhenValueIsValid()
    {
        var config = new SimpleConfig();
        config.Set("OptionalPort", 8080);
        var typedConfig = new TypedConfig<TestNullableAppConfig>(config);

        var result = typedConfig.Get();

        Assert.Equal(8080, result.OptionalPort);
    }

    [Fact]
    public void TypedConfigGet_ReturnsPopulatedObject_WhenValuesAreValid()
    {
        var config = new SimpleConfig();
        config.Set("Port", 8080);
        config.Set("AppName", "Loco");
        var typedConfig = new TypedConfig<TestAppConfig>(config);

        var result = typedConfig.Get();

        Assert.Equal(8080, result.Port);
        Assert.Equal("Loco", result.AppName);
    }

    [Fact]
    public void TypedConfigGet_ThrowsInvalidDataException_WhenPropertyValueCannotConvert()
    {
        var config = new SimpleConfig();
        config.Set("Port", "not-a-number");
        var typedConfig = new TypedConfig<TestAppConfig>(config);

        var exception = Assert.Throws<InvalidDataException>(() => typedConfig.Get());

        Assert.Contains("Port", exception.Message);
        Assert.Contains(typeof(int).Name, exception.Message);
    }

    private sealed class TestAppConfig
    {
        public string AppName { get; set; } = "";
        public int Port { get; set; }
    }

    private sealed class TestNullableAppConfig
    {
        public int? OptionalPort { get; set; }
    }
}

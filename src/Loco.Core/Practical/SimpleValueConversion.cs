namespace Loco.Core.Practical;

internal static class SimpleValueConversion
{
    public static object ChangeType(object value, Type targetType, string description)
    {
        try
        {
            return Convert.ChangeType(value, targetType);
        }
        catch (Exception ex) when (IsConversionFailure(ex))
        {
            throw CreateException(value, targetType, description, ex);
        }
    }

    public static InvalidDataException CreateException(object value, Type targetType, string description, Exception innerException)
    {
        return new InvalidDataException(
            $"Failed to convert {description} from {value.GetType().Name} to {targetType.Name}.",
            innerException);
    }

    public static bool IsConversionFailure(Exception ex)
    {
        return ex is FormatException or InvalidCastException or OverflowException or ArgumentException;
    }
}

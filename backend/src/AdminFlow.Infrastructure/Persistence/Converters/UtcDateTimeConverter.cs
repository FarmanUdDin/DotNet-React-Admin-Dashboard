using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AdminFlow.Infrastructure.Persistence.Converters;

/// <summary>
/// Stores <see cref="DateTime"/> values as UTC and marks values read from the
/// database as <see cref="DateTimeKind.Utc"/>.
/// </summary>
internal sealed class UtcDateTimeConverter()
    : ValueConverter<DateTime, DateTime>(
        value => UtcDateTime.ToStore(value),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

/// <inheritdoc cref="UtcDateTimeConverter"/>
internal sealed class NullableUtcDateTimeConverter()
    : ValueConverter<DateTime?, DateTime?>(
        value => value.HasValue ? UtcDateTime.ToStore(value.Value) : value,
        value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : value);

internal static class UtcDateTime
{
    /// <summary>
    /// Local times are converted to UTC; unspecified values are assumed to already be UTC.
    /// </summary>
    public static DateTime ToStore(DateTime value) => value.Kind switch
    {
        DateTimeKind.Local => value.ToUniversalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        _ => value
    };
}

using System.Linq.Expressions;
using AdminFlow.Application.Common.Pagination;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Persistence.Querying;

/// <summary>
/// Database-side paging, whitelisted sorting and safe "contains" search for list endpoints.
/// </summary>
internal static class QueryExtensions
{
    /// <summary>
    /// Escape character for <c>EF.Functions.Like(value, ContainsPattern(term), LikeEscape)</c>. The call
    /// is parameterized, so the term never becomes SQL text, and matching is case-insensitive under
    /// SQL Server's default CI collation (and for ASCII on SQLite).
    /// </summary>
    public const string LikeEscape = @"\";

    /// <summary>Counts and fetches one page in the database (two queries: COUNT and OFFSET/FETCH).</summary>
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IQueryable<T> query,
        PagedQuery paging,
        CancellationToken cancellationToken)
    {
        var totalCount = await query.CountAsync(cancellationToken);
        var items = totalCount == 0
            ? []
            : await query.Skip((paging.Page - 1) * paging.PageSize).Take(paging.PageSize).ToListAsync(cancellationToken);

        return new PagedResult<T>(items, paging.Page, paging.PageSize, totalCount);
    }

    /// <summary>
    /// Sorts by a whitelisted key (case-insensitive), then by <paramref name="tieBreaker"/> so pages are stable.
    /// Unknown keys fall back to <paramref name="defaultKey"/>; validation rejects them before this point.
    /// </summary>
    public static IOrderedQueryable<T> OrderByKey<T>(
        this IQueryable<T> query,
        string? sortBy,
        bool descending,
        IReadOnlyDictionary<string, Expression<Func<T, object?>>> sortKeys,
        string defaultKey,
        Expression<Func<T, object?>> tieBreaker)
    {
        var key = sortBy is not null && sortKeys.TryGetValue(sortBy, out var selected) ? selected : sortKeys[defaultKey];

        var ordered = descending ? query.OrderByDescending(key) : query.OrderBy(key);
        return ordered.ThenBy(tieBreaker);
    }

    /// <summary>
    /// A LIKE pattern for "contains", with the client's wildcard characters escaped so they
    /// match literally. Use it with <see cref="Like"/>.
    /// </summary>
    public static string ContainsPattern(string term)
    {
        var escaped = term
            .Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal)
            .Replace("[", @"\[", StringComparison.Ordinal);

        return $"%{escaped}%";
    }

    /// <summary>
    /// True for a unique index or key violation on SQL Server (2601, 2627) or SQLite (constraint 2067/1555).
    /// </summary>
    public static bool IsUniqueViolation(this DbUpdateException exception, string? indexOrColumnHint = null)
    {
        var inner = exception.InnerException;
        var isUnique = inner switch
        {
            SqlException sql => sql.Number is 2601 or 2627,
            _ => inner?.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase) == true
        };

        return isUnique
            && (indexOrColumnHint is null
                || inner!.Message.Contains(indexOrColumnHint, StringComparison.OrdinalIgnoreCase));
    }
}

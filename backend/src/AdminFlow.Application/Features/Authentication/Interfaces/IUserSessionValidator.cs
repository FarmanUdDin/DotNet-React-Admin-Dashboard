namespace AdminFlow.Application.Features.Authentication.Interfaces;

/// <summary>
/// Checks, on every authenticated request, that the access token still belongs to an
/// active user whose security state has not changed since the token was issued.
/// </summary>
public interface IUserSessionValidator
{
    /// <param name="userId">The <c>sub</c> claim.</param>
    /// <param name="securityStampHash">The <c>sst</c> claim: a hash of the user's security stamp when the token was issued.</param>
    Task<bool> IsValidAsync(Guid userId, string? securityStampHash, CancellationToken cancellationToken = default);
}

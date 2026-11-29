using System.ComponentModel.DataAnnotations;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Common.Results;

namespace AdminFlow.Application.Features.Customers;

/// <summary><c>GET /api/v1/customers</c>: search by first/last name, email or phone; filter by <c>isActive</c>.</summary>
public sealed record CustomerListQuery : PagedQuery
{
    [AllowedSortFields("lastName", "firstName", "email", "createdAt")]
    public string? SortBy { get; init; }

    public bool? IsActive { get; init; }
}

public sealed record CustomerResponse(
    Guid Id,
    string FirstName,
    string LastName,
    string Email,
    string? PhoneNumber,
    string? Address,
    string? City,
    string? Country,
    bool IsActive,
    int OrderCount,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <summary>Body for creating or updating a customer. Email is required but not unique.</summary>
public sealed record SaveCustomerRequest
{
    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string FirstName { get; init; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string LastName { get; init; } = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; init; } = string.Empty;

    [Phone]
    [StringLength(32)]
    public string? PhoneNumber { get; init; }

    [StringLength(256)]
    public string? Address { get; init; }

    [StringLength(100)]
    public string? City { get; init; }

    [StringLength(100)]
    public string? Country { get; init; }
}

public interface ICustomerService
{
    Task<PagedResult<CustomerResponse>> ListAsync(CustomerListQuery query, CancellationToken cancellationToken);

    Task<Result<CustomerResponse>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Result<CustomerResponse>> CreateAsync(SaveCustomerRequest request, CancellationToken cancellationToken);

    Task<Result<CustomerResponse>> UpdateAsync(Guid id, SaveCustomerRequest request, CancellationToken cancellationToken);

    Task<Result<CustomerResponse>> SetStatusAsync(Guid id, UpdateStatusRequest request, CancellationToken cancellationToken);

    /// <summary>Deletes a customer that has never ordered (e.g. a duplicate entry). Customers with orders are kept.</summary>
    Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken);
}

public static class CustomerErrors
{
    public static readonly Error NotFound = CommonErrors.NotFound("Customer");

    public static readonly Error HasOrders = new(
        "customer.has_orders",
        "Customers with orders cannot be deleted because order history must be preserved. Deactivate the customer instead.",
        ErrorType.Conflict);
}

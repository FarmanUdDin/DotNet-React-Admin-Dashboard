using System.Linq.Expressions;
using AdminFlow.Application.Common;
using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Common.Results;
using AdminFlow.Application.Features.Customers;
using AdminFlow.Domain.Entities;
using AdminFlow.Infrastructure.Persistence;
using AdminFlow.Infrastructure.Persistence.Querying;
using Microsoft.EntityFrameworkCore;

namespace AdminFlow.Infrastructure.Business;

internal sealed class CustomerService(ApplicationDbContext dbContext) : ICustomerService
{
    private static readonly Dictionary<string, Expression<Func<Customer, object?>>> SortKeys =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["lastName"] = c => c.LastName,
            ["firstName"] = c => c.FirstName,
            ["email"] = c => c.Email,
            ["createdAt"] = c => c.CreatedAt
        };

    private static readonly Expression<Func<Customer, CustomerResponse>> ToResponse = c => new CustomerResponse(
        c.Id, c.FirstName, c.LastName, c.Email, c.PhoneNumber, c.Address, c.City, c.Country,
        c.IsActive, c.Orders.Count(), c.CreatedAt, c.UpdatedAt);

    public Task<PagedResult<CustomerResponse>> ListAsync(CustomerListQuery query, CancellationToken cancellationToken)
    {
        var customers = dbContext.Customers.AsNoTracking();

        if (query.SearchTerm is { } term)
        {
            var pattern = QueryExtensions.ContainsPattern(term);
            customers = customers.Where(c =>
                EF.Functions.Like(c.FirstName, pattern, QueryExtensions.LikeEscape)
                || EF.Functions.Like(c.LastName, pattern, QueryExtensions.LikeEscape)
                || EF.Functions.Like(c.Email, pattern, QueryExtensions.LikeEscape)
                || (c.PhoneNumber != null && EF.Functions.Like(c.PhoneNumber, pattern, QueryExtensions.LikeEscape)));
        }

        if (query.IsActive is { } isActive)
        {
            customers = customers.Where(c => c.IsActive == isActive);
        }

        return customers
            .OrderByKey(query.SortBy, query.IsDescending, SortKeys, "lastName", c => c.Id)
            .Select(ToResponse)
            .ToPagedResultAsync(query, cancellationToken);
    }

    public async Task<Result<CustomerResponse>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var customer = await dbContext.Customers.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(ToResponse)
            .SingleOrDefaultAsync(cancellationToken);

        return customer is null ? CustomerErrors.NotFound : customer;
    }

    public async Task<Result<CustomerResponse>> CreateAsync(SaveCustomerRequest request, CancellationToken cancellationToken)
    {
        var customer = new Customer(
            request.FirstName, request.LastName, request.Email,
            request.PhoneNumber, request.Address, request.City, request.Country);

        dbContext.Customers.Add(customer);
        await dbContext.SaveChangesAsync(cancellationToken);

        return await GetAsync(customer.Id, cancellationToken);
    }

    public async Task<Result<CustomerResponse>> UpdateAsync(Guid id, SaveCustomerRequest request, CancellationToken cancellationToken)
    {
        var customer = await dbContext.Customers.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        customer.UpdateDetails(
            request.FirstName, request.LastName, request.Email,
            request.PhoneNumber, request.Address, request.City, request.Country);

        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task<Result<CustomerResponse>> SetStatusAsync(Guid id, UpdateStatusRequest request, CancellationToken cancellationToken)
    {
        var customer = await dbContext.Customers.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        if (request.IsActive == true)
        {
            customer.Activate();
        }
        else
        {
            customer.Deactivate();
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    /// <summary>
    /// Only customers without orders can be deleted. The database's RESTRICT foreign key backs
    /// this check up if an order is created at the same moment.
    /// </summary>
    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var customer = await dbContext.Customers.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        if (await dbContext.Orders.AnyAsync(o => o.CustomerId == id, cancellationToken))
        {
            return CustomerErrors.HasOrders;
        }

        dbContext.Customers.Remove(customer);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return CustomerErrors.HasOrders;
        }

        return Result.Success();
    }
}

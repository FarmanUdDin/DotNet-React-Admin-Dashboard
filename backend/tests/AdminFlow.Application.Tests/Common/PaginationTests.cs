using AdminFlow.Application.Common.Pagination;
using AdminFlow.Application.Features.Categories;
using AdminFlow.Application.Features.Customers;
using AdminFlow.Application.Features.Orders;
using AdminFlow.Application.Features.Products;
using AdminFlow.Application.Features.Users;
using AdminFlow.Application.Tests.Support;

namespace AdminFlow.Application.Tests.Common;

public sealed class PaginationTests
{
    [Fact]
    public void Defaults_are_page_one_with_ten_items_and_no_search()
    {
        var query = new ProductListQuery();

        Assert.Equal(1, query.Page);
        Assert.Equal(PagedQuery.DefaultPageSize, query.PageSize);
        Assert.Null(query.SearchTerm);
        Assert.False(query.IsDescending);
        Validation.AssertValid(query);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1_000_001)]
    public void Page_outside_the_allowed_range_is_invalid(int page) =>
        Validation.AssertInvalid(new ProductListQuery { Page = page }, nameof(PagedQuery.Page));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(PagedQuery.MaxPageSize + 1)]
    [InlineData(10_000)]
    public void Page_size_is_limited_to_one_through_one_hundred(int pageSize) =>
        Validation.AssertInvalid(new CustomerListQuery { PageSize = pageSize }, nameof(PagedQuery.PageSize));

    [Fact]
    public void The_maximum_page_size_is_accepted() =>
        Validation.AssertValid(new OrderListQuery { PageSize = PagedQuery.MaxPageSize });

    [Fact]
    public void Search_longer_than_one_hundred_characters_is_invalid() =>
        Validation.AssertInvalid(new CategoryListQuery { Search = new string('a', 101) }, nameof(PagedQuery.Search));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  mouse ", "mouse")]
    public void Search_term_is_trimmed_and_blank_means_no_search(string? search, string? expected) =>
        Assert.Equal(expected, new ProductListQuery { Search = search }.SearchTerm);

    [Theory]
    [InlineData("desc", true)]
    [InlineData("DESC", true)]
    [InlineData("asc", false)]
    [InlineData(null, false)]
    public void Sort_direction_is_case_insensitive(string? direction, bool descending)
    {
        var query = new ProductListQuery { SortDirection = direction };

        Validation.AssertValid(query);
        Assert.Equal(descending, query.IsDescending);
    }

    [Theory]
    [InlineData("descending")]
    [InlineData("random")]
    [InlineData("asc; DROP TABLE Products")]
    public void Unknown_sort_directions_are_invalid(string direction) =>
        Validation.AssertInvalid(new ProductListQuery { SortDirection = direction }, nameof(PagedQuery.SortDirection));
}

public sealed class SortWhitelistTests
{
    public static TheoryData<object> AllowedSorts => new()
    {
        new ProductListQuery { SortBy = "price" },
        new ProductListQuery { SortBy = "STOCK" },
        new CategoryListQuery { SortBy = "productCount" },
        new CustomerListQuery { SortBy = "lastName" },
        new OrderListQuery { SortBy = "totalAmount" },
        new UserListQuery { SortBy = "email" },
    };

    public static TheoryData<object> RejectedSorts => new()
    {
        // Real columns that are deliberately not sortable, and injection attempts.
        new ProductListQuery { SortBy = "CategoryId" },
        new ProductListQuery { SortBy = "name; DROP TABLE Products--" },
        new CategoryListQuery { SortBy = "Description" },
        new CustomerListQuery { SortBy = "PhoneNumber" },
        new OrderListQuery { SortBy = "Notes" },
        new UserListQuery { SortBy = "PasswordHash" },
        new UserListQuery { SortBy = "SecurityStamp" },
    };

    [Theory]
    [MemberData(nameof(AllowedSorts))]
    public void Whitelisted_sort_fields_are_accepted_case_insensitively(object query) =>
        Validation.AssertValid(query);

    [Theory]
    [MemberData(nameof(RejectedSorts))]
    public void Sort_fields_outside_the_whitelist_are_rejected(object query) =>
        Validation.AssertInvalid(query, "SortBy");

    [Fact]
    public void Rejection_message_lists_the_allowed_fields()
    {
        var error = Assert.Single(Validation.Validate(new OrderListQuery { SortBy = "x" }));

        Assert.Contains("orderDate, orderNumber, totalAmount, status", error.ErrorMessage);
    }
}

public sealed class PagedResultTests
{
    [Theory]
    [InlineData(1, 10, 0, 0, false, false)]
    [InlineData(1, 10, 10, 1, false, false)]
    [InlineData(1, 10, 11, 2, false, true)]
    [InlineData(2, 10, 11, 2, true, false)]
    [InlineData(3, 25, 100, 4, true, true)]
    public void Metadata_is_derived_from_the_counts(int page, int pageSize, int total, int pages, bool hasPrevious, bool hasNext)
    {
        var result = new PagedResult<int>([], page, pageSize, total);

        Assert.Equal(pages, result.TotalPages);
        Assert.Equal(hasPrevious, result.HasPreviousPage);
        Assert.Equal(hasNext, result.HasNextPage);
    }
}

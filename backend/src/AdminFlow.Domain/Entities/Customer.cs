using AdminFlow.Domain.Common;

namespace AdminFlow.Domain.Entities;

/// <summary>
/// A person or organisation that places orders.
/// </summary>
public sealed class Customer : AuditableEntity
{
    private readonly List<Order> _orders = [];

    private Customer()
    {
        // Required by EF Core.
    }

    public Customer(
        string firstName,
        string lastName,
        string email,
        string? phoneNumber = null,
        string? address = null,
        string? city = null,
        string? country = null)
    {
        UpdateDetails(firstName, lastName, email, phoneNumber, address, city, country);
        IsActive = true;
    }

    public string FirstName { get; private set; } = string.Empty;

    public string LastName { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string? PhoneNumber { get; private set; }

    public string? Address { get; private set; }

    public string? City { get; private set; }

    public string? Country { get; private set; }

    public bool IsActive { get; private set; }

    public IReadOnlyCollection<Order> Orders => _orders.AsReadOnly();

    public string FullName => $"{FirstName} {LastName}";

    public void UpdateDetails(
        string firstName,
        string lastName,
        string email,
        string? phoneNumber,
        string? address,
        string? city,
        string? country)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(firstName);
        ArgumentException.ThrowIfNullOrWhiteSpace(lastName);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        FirstName = firstName.Trim();
        LastName = lastName.Trim();
        Email = email.Trim();
        PhoneNumber = Normalize(phoneNumber);
        Address = Normalize(address);
        City = Normalize(city);
        Country = Normalize(country);
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

using KUKULCAN.SharedKernel.Abstractions.Capabilities;

namespace KUKULCAN.SharedKernel.Example.Domain.Entities;

/// <summary>
/// Supplier master data. Deletion is logical so purchase history remains available.
/// </summary>
public sealed class Provider : ISoftDelete
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TenantId { get; set; }

    /// <summary>Application-managed optimistic concurrency version.</summary>
    public int Version { get; set; } = 1;

    public string Name { get; set; } = string.Empty;

    public string? City { get; set; }

    public string? State { get; set; }

    public string? PostalCode { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedOn { get; set; }

    public ICollection<ProdInvoice> ProdInvoices { get; set; } = new List<ProdInvoice>();
}

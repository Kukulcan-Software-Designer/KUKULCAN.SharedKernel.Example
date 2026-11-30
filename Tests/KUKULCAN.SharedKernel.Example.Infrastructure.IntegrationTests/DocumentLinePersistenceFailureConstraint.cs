using System.Globalization;
using KUKULCAN.SharedKernel.Example.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests;

/// <summary>
/// Adds a temporary database CHECK constraint so an otherwise valid document line
/// fails in the database during the aggregate SaveChanges transaction.
/// </summary>
internal static class DocumentLinePersistenceFailureConstraint
{
    internal sealed record Handle(string Name, string TableName, string ProviderName);

    public static async Task<Handle> AddAsync(
        ExampleDbContext context,
        string providerName,
        string tableName,
        decimal blockedQuantity)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerName);
        if (tableName is not ("InvoiceLines" or "ProdInvoiceLines"))
        {
            throw new ArgumentOutOfRangeException(nameof(tableName));
        }

        string name = $"CK_I18_020_{tableName}_{Guid.NewGuid():N}";
        string table = GetQualifiedTableName(providerName, tableName);
        string constraint = QuoteIdentifier(providerName, name);
        string quantity = QuoteIdentifier(providerName, "Quantity");
        string blockedValue = blockedQuantity.ToString(CultureInfo.InvariantCulture);
        string sql = $"ALTER TABLE {table} ADD CONSTRAINT {constraint} CHECK ({quantity} <> {blockedValue})";

        await context.Database.ExecuteSqlRawAsync(sql);
        return new Handle(name, tableName, providerName);
    }

    public static async Task DropAsync(ExampleDbContext context, Handle handle)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(handle);

        string table = GetQualifiedTableName(handle.ProviderName, handle.TableName);
        string constraint = QuoteIdentifier(handle.ProviderName, handle.Name);
        string dropClause = string.Equals(handle.ProviderName, "MySql", StringComparison.OrdinalIgnoreCase)
            ? $"DROP CHECK {constraint}"
            : $"DROP CONSTRAINT {constraint}";

        string sql = $"ALTER TABLE {table} {dropClause}";
        await context.Database.ExecuteSqlRawAsync(sql);
    }

    private static string GetQualifiedTableName(string providerName, string tableName)
    {
        string quotedTable = QuoteIdentifier(providerName, tableName);
        return providerName switch
        {
            "PostgresSql" or "SqlServer" => $"{QuoteIdentifier(providerName, "Example")}.{quotedTable}",
            "MySql" => quotedTable,
            _ => throw new NotSupportedException($"Unsupported database provider '{providerName}'.")
        };
    }

    private static string QuoteIdentifier(string providerName, string identifier) => providerName switch
    {
        "PostgresSql" => $"\"{identifier}\"",
        "SqlServer" => $"[{identifier}]",
        "MySql" => $"\x60{identifier}\x60",
        _ => throw new NotSupportedException($"Unsupported database provider '{providerName}'.")
    };
}

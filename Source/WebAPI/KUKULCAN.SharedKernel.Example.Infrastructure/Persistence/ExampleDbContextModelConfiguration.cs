using KUKULCAN.SharedKernel.Database.Configuration;
using KUKULCAN.SharedKernel.Example.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace KUKULCAN.SharedKernel.Example.Infrastructure.Persistence;

/// <summary>
/// Shared entity mappings consumed by the runtime DbContext and provider-specific migration snapshots.
/// </summary>
public static class ExampleDbContextModelConfiguration
{
    /// <summary>Configures every Example-owned table, key, index, and relationship.</summary>
    public static void Configure(ModelBuilder modelBuilder)
        => Configure(modelBuilder, includeSchema: true);

    private static void Configure(ModelBuilder modelBuilder, bool includeSchema)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        if (includeSchema)
            modelBuilder.HasDefaultSchema("Example");

        modelBuilder.Entity<DatabaseIntegrationRecord>(entity =>
        {
            entity.ToTable("DatabaseIntegrationRecords", includeSchema ? "Example" : null);
            entity.HasKey(record => record.Id);
            entity.Property(record => record.Value)
                .HasMaxLength(200)
                .IsRequired();
        });

        modelBuilder.Entity<Client>(entity =>
        {
            entity.ToTable("Clients", includeSchema ? "Example" : null);
            entity.HasKey(client => client.Id);
            entity.HasAlternateKey(client => new { client.TenantId, client.Id });
            entity.Property(client => client.Id).ValueGeneratedNever();
            entity.Property(client => client.Version).HasDefaultValue(1);
            entity.Property(client => client.Name).HasMaxLength(200).IsRequired();
            entity.Property(client => client.City).HasMaxLength(120);
            entity.Property(client => client.State).HasMaxLength(120);
            entity.Property(client => client.PostalCode).HasMaxLength(32);
            entity.Property(client => client.IsDeleted).HasDefaultValue(false);
            entity.Property(client => client.DeletedOn);
            entity.HasIndex(client => new { client.TenantId, client.Name });
            entity.HasIndex(client => new { client.TenantId, client.City, client.State, client.PostalCode });
            entity.HasMany(client => client.Invoices)
                .WithOne(invoice => invoice.Client)
                .HasForeignKey(invoice => new { invoice.TenantId, invoice.ClientId })
                .HasPrincipalKey(client => new { client.TenantId, client.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Provider>(entity =>
        {
            entity.ToTable("Providers", includeSchema ? "Example" : null);
            entity.HasKey(provider => provider.Id);
            entity.HasAlternateKey(provider => new { provider.TenantId, provider.Id });
            entity.Property(provider => provider.Id).ValueGeneratedNever();
            entity.Property(provider => provider.Version).HasDefaultValue(1);
            entity.Property(provider => provider.Name).HasMaxLength(200).IsRequired();
            entity.Property(provider => provider.City).HasMaxLength(120);
            entity.Property(provider => provider.State).HasMaxLength(120);
            entity.Property(provider => provider.PostalCode).HasMaxLength(32);
            entity.Property(provider => provider.IsDeleted).HasDefaultValue(false);
            entity.Property(provider => provider.DeletedOn);
            entity.HasIndex(provider => new { provider.TenantId, provider.Name });
            entity.HasIndex(provider => new { provider.TenantId, provider.City, provider.State, provider.PostalCode });
            entity.HasMany(provider => provider.ProdInvoices)
                .WithOne(invoice => invoice.Provider)
                .HasForeignKey(invoice => new { invoice.TenantId, invoice.ProviderId })
                .HasPrincipalKey(provider => new { provider.TenantId, provider.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.ToTable("Products", includeSchema ? "Example" : null);
            entity.HasKey(product => product.Id);
            entity.HasAlternateKey(product => new { product.TenantId, product.Id });
            entity.Property(product => product.Id).ValueGeneratedNever();
            entity.Property(product => product.Version).HasDefaultValue(1);
            entity.Property(product => product.Code).HasMaxLength(64).IsRequired();
            entity.Property(product => product.Name).HasMaxLength(200).IsRequired();
            entity.Property(product => product.Description).HasMaxLength(1000);
            entity.Property(product => product.IsDeleted).HasDefaultValue(false);
            entity.Property(product => product.DeletedOn);
            entity.HasIndex(product => new { product.TenantId, product.Code }).IsUnique();
            entity.HasIndex(product => new { product.TenantId, product.Name });
            entity.HasMany(product => product.WarehouseStocks)
                .WithOne(stock => stock.Product)
                .HasForeignKey(stock => new { stock.TenantId, stock.ProductId })
                .HasPrincipalKey(product => new { product.TenantId, product.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(product => product.InvoiceLines)
                .WithOne(line => line.Product)
                .HasForeignKey(line => new { line.TenantId, line.ProductId })
                .HasPrincipalKey(product => new { product.TenantId, product.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(product => product.ProdInvoiceLines)
                .WithOne(line => line.Product)
                .HasForeignKey(line => new { line.TenantId, line.ProductId })
                .HasPrincipalKey(product => new { product.TenantId, product.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Warehouse>(entity =>
        {
            entity.ToTable("Warehouses", includeSchema ? "Example" : null);
            entity.HasKey(warehouse => warehouse.Id);
            entity.HasAlternateKey(warehouse => new { warehouse.TenantId, warehouse.Id });
            entity.Property(warehouse => warehouse.Id).ValueGeneratedNever();
            entity.Property(warehouse => warehouse.Version).HasDefaultValue(1);
            entity.Property(warehouse => warehouse.Name).HasMaxLength(160).IsRequired();
            entity.Property(warehouse => warehouse.City).HasMaxLength(120);
            entity.Property(warehouse => warehouse.State).HasMaxLength(120);
            entity.Property(warehouse => warehouse.PostalCode).HasMaxLength(32);
            entity.HasIndex(warehouse => new { warehouse.TenantId, warehouse.Name });
            entity.HasMany(warehouse => warehouse.WarehouseStocks)
                .WithOne(stock => stock.Warehouse)
                .HasForeignKey(stock => new { stock.TenantId, stock.WarehouseId })
                .HasPrincipalKey(warehouse => new { warehouse.TenantId, warehouse.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<WarehouseStock>(entity =>
        {
            entity.ToTable("WarehouseStocks", includeSchema ? "Example" : null);
            entity.HasKey(stock => stock.Id);
            entity.Property(stock => stock.Id).ValueGeneratedNever();
            entity.Property(stock => stock.Quantity).HasPrecision(18, 3);
            entity.Property(stock => stock.Version).HasDefaultValue(1);
            entity.HasIndex(stock => new { stock.WarehouseId, stock.ProductId }).IsUnique();
            entity.HasIndex(stock => new { stock.TenantId, stock.ProductId });
            entity.HasIndex(stock => new { stock.TenantId, stock.WarehouseId });
        });

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.ToTable("Invoices", includeSchema ? "Example" : null);
            entity.HasKey(invoice => invoice.Id);
            entity.HasAlternateKey(invoice => new { invoice.TenantId, invoice.Id });
            entity.Property(invoice => invoice.Id).ValueGeneratedNever();
            entity.Property(invoice => invoice.InvoiceNumber).HasMaxLength(64).IsRequired();
            entity.Property(invoice => invoice.IssuedAt).IsRequired();
            entity.Property(invoice => invoice.ClientName).HasMaxLength(200).IsRequired();
            entity.HasIndex(invoice => new { invoice.TenantId, invoice.InvoiceNumber }).IsUnique();
            entity.HasIndex(invoice => new { invoice.TenantId, invoice.ClientId, invoice.IssuedAt });
            entity.HasMany(invoice => invoice.Lines)
                .WithOne(line => line.Invoice)
                .HasForeignKey(line => new { line.TenantId, line.InvoiceId })
                .HasPrincipalKey(invoice => new { invoice.TenantId, invoice.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InvoiceLine>(entity =>
        {
            entity.ToTable("InvoiceLines", includeSchema ? "Example" : null);
            entity.HasKey(line => line.Id);
            entity.Property(line => line.Id).ValueGeneratedNever();
            entity.Property(line => line.ProductCode).HasMaxLength(64).IsRequired();
            entity.Property(line => line.ProductName).HasMaxLength(200).IsRequired();
            entity.Property(line => line.Quantity).HasPrecision(18, 3);
            entity.Property(line => line.UnitPrice).HasPrecision(18, 2);
            entity.HasIndex(line => new { line.TenantId, line.InvoiceId, line.LineNumber }).IsUnique();
            entity.HasIndex(line => new { line.TenantId, line.ProductId });
            entity.HasOne(line => line.Product)
                .WithMany(product => product.InvoiceLines)
                .HasForeignKey(line => new { line.TenantId, line.ProductId })
                .HasPrincipalKey(product => new { product.TenantId, product.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProdInvoice>(entity =>
        {
            entity.ToTable("ProdInvoices", includeSchema ? "Example" : null);
            entity.HasKey(invoice => invoice.Id);
            entity.HasAlternateKey(invoice => new { invoice.TenantId, invoice.Id });
            entity.Property(invoice => invoice.Id).ValueGeneratedNever();
            entity.Property(invoice => invoice.InvoiceNumber).HasMaxLength(64).IsRequired();
            entity.Property(invoice => invoice.IssuedAt).IsRequired();
            entity.Property(invoice => invoice.ProviderName).HasMaxLength(200).IsRequired();
            entity.HasIndex(invoice => new { invoice.TenantId, invoice.InvoiceNumber }).IsUnique();
            entity.HasIndex(invoice => new { invoice.TenantId, invoice.ProviderId, invoice.IssuedAt });
            entity.HasMany(invoice => invoice.Lines)
                .WithOne(line => line.ProdInvoice)
                .HasForeignKey(line => new { line.TenantId, line.ProdInvoiceId })
                .HasPrincipalKey(invoice => new { invoice.TenantId, invoice.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ProdInvoiceLine>(entity =>
        {
            entity.ToTable("ProdInvoiceLines", includeSchema ? "Example" : null);
            entity.HasKey(line => line.Id);
            entity.Property(line => line.Id).ValueGeneratedNever();
            entity.Property(line => line.ProductCode).HasMaxLength(64).IsRequired();
            entity.Property(line => line.ProductName).HasMaxLength(200).IsRequired();
            entity.Property(line => line.Quantity).HasPrecision(18, 3);
            entity.Property(line => line.UnitPrice).HasPrecision(18, 2);
            entity.HasIndex(line => new { line.TenantId, line.ProdInvoiceId, line.LineNumber }).IsUnique();
            entity.HasIndex(line => new { line.TenantId, line.ProductId });
            entity.HasOne(line => line.Product)
                .WithMany(product => product.ProdInvoiceLines)
                .HasForeignKey(line => new { line.TenantId, line.ProductId })
                .HasPrincipalKey(product => new { product.TenantId, product.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

    }

    /// <summary>
    /// Configures provider-specific column types and identifier metadata so runtime models,
    /// migration targets, and snapshots remain aligned for the same database engine.
    /// </summary>
    public static void ConfigureForProvider(ModelBuilder modelBuilder, DatabaseProvider provider)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasAnnotation("ProductVersion", "10.0.13");
        modelBuilder.HasAnnotation(
            "Relational:MaxIdentifierLength",
            provider switch
            {
                DatabaseProvider.PostgresSql => 63,
                DatabaseProvider.SqlServer => 128,
                DatabaseProvider.MySql => 64,
                _ => throw new NotSupportedException($"Database provider '{provider}' is not supported.")
            });

        switch (provider)
        {
            case DatabaseProvider.PostgresSql:
                NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);
                break;
            case DatabaseProvider.SqlServer:
                SqlServerModelBuilderExtensions.UseIdentityColumns(modelBuilder);
                break;
            case DatabaseProvider.MySql:
                break;
            default:
                throw new NotSupportedException($"Database provider '{provider}' is not supported.");
        }

        Configure(modelBuilder, includeSchema: provider != DatabaseProvider.MySql);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToArray())
        {
            var entity = modelBuilder.Entity(entityType.ClrType);
            foreach (var property in entityType.GetProperties())
            {
                entity.Property(property.Name).HasColumnType(GetStoreType(property, provider));
            }
        }
    }

    private static string GetStoreType(
        Microsoft.EntityFrameworkCore.Metadata.IReadOnlyProperty property,
        DatabaseProvider provider)
    {
        var clrType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;

        if (clrType == typeof(Guid))
        {
            return provider switch
            {
                DatabaseProvider.PostgresSql => "uuid",
                DatabaseProvider.SqlServer => "uniqueidentifier",
                DatabaseProvider.MySql => "char(36)",
                _ => throw new NotSupportedException()
            };
        }

        if (clrType == typeof(string))
        {
            var length = property.GetMaxLength();
            return provider switch
            {
                DatabaseProvider.PostgresSql => length.HasValue ? $"character varying({length.Value})" : "text",
                DatabaseProvider.SqlServer => length.HasValue ? $"nvarchar({length.Value})" : "nvarchar(max)",
                DatabaseProvider.MySql => length.HasValue ? $"varchar({length.Value})" : "longtext",
                _ => throw new NotSupportedException()
            };
        }

        if (clrType == typeof(bool))
        {
            return provider switch
            {
                DatabaseProvider.PostgresSql => "boolean",
                DatabaseProvider.SqlServer => "bit",
                DatabaseProvider.MySql => "tinyint(1)",
                _ => throw new NotSupportedException()
            };
        }

        if (clrType == typeof(DateTimeOffset))
        {
            return provider switch
            {
                DatabaseProvider.PostgresSql => "timestamp with time zone",
                DatabaseProvider.SqlServer => "datetimeoffset",
                DatabaseProvider.MySql => "datetime(6)",
                _ => throw new NotSupportedException()
            };
        }

        if (clrType == typeof(int))
        {
            return provider == DatabaseProvider.PostgresSql ? "integer" : "int";
        }

        if (clrType == typeof(decimal))
        {
            var precision = property.GetPrecision() ?? 18;
            var scale = property.GetScale() ?? 2;
            var storeType = provider == DatabaseProvider.PostgresSql ? "numeric" : "decimal";
            return $"{storeType}({precision},{scale})";
        }

        throw new NotSupportedException($"No Example migration store type is defined for CLR type '{clrType}'.");
    }
}

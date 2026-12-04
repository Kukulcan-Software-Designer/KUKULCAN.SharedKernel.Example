using KUKULCAN.SharedKernel.Abstractions;
using KUKULCAN.SharedKernel.Database.Abstractions;
using KUKULCAN.SharedKernel.Database.Configuration;
using KUKULCAN.SharedKernel.DomainEvents.Abstractions;
using KUKULCAN.SharedKernel.Example.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests;

/// <summary>
/// Opt-in integration tests for the developer-provided SQL Server Atlas database.
/// These tests never provision a server or use an in-memory database.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class SqlServerAtlasMigrationIntegrationTests
{
    private const string ProviderEnvironmentVariable = "KUKULCAN__DATABASE__PROVIDER";
    private const string AtlasConnectionStringEnvironmentVariable =
        "KUKULCAN__DATABASE__SQLSERVER__ATLAS__CONNECTIONSTRING";
    private const string ExpectedDatabaseName = "Atlas";
    private const string ExpectedSchema = "Example";

    [Test]
    public async Task SqlServerAtlas_ConnectsAndAppliesMigrationsIdempotentlyToExampleSchema()
    {
        var provider = Environment.GetEnvironmentVariable(ProviderEnvironmentVariable);
        var atlasConnectionString =
            Environment.GetEnvironmentVariable(AtlasConnectionStringEnvironmentVariable);

        if (!string.Equals(provider, "SqlServer", StringComparison.Ordinal))
        {
            Assert.Ignore(
                $"{ProviderEnvironmentVariable} is '{provider ?? "<unset>"}'. " +
                "This opt-in integration test runs only when the configured provider is SqlServer.");
        }

        if (string.IsNullOrWhiteSpace(atlasConnectionString))
        {
            Assert.Ignore(
                $"Set {AtlasConnectionStringEnvironmentVariable} explicitly to run this opt-in SQL Server Atlas test. " +
                "The canonical KUKULCAN__DATABASE__CONNECTIONSTRING variable is reserved for Testcontainers and does not enable this test.");
        }

        var sqlServerConnectionString = NormalizeSqlServerConnectionString(atlasConnectionString);
        var connectionStringBuilder = new SqlConnectionStringBuilder(sqlServerConnectionString);
        Assert.That(connectionStringBuilder.InitialCatalog, Is.EqualTo(ExpectedDatabaseName),
            $"The configured SQL Server database must be '{ExpectedDatabaseName}'. " +
            "The test refuses to apply migrations to another database.");

        await using var context = CreateContext(sqlServerConnectionString);

        // Verify the configured instance/database is reachable before testing migrations.
        await context.Database.OpenConnectionAsync();
        await context.Database.CloseConnectionAsync();

        var appliedBeforeMigration = (await context.Database.GetAppliedMigrationsAsync()).ToArray();

        await context.Database.MigrateAsync();

        var appliedAfterFirstMigration = (await context.Database.GetAppliedMigrationsAsync()).ToArray();
        var pendingAfterFirstMigration = (await context.Database.GetPendingMigrationsAsync()).ToArray();
        var tables = await ReadTablesInExampleSchemaAsync(context);

        Assert.Multiple(() =>
        {
            Assert.That(appliedAfterFirstMigration, Is.Not.Empty,
                "At least one versioned Example migration should be recorded.");
            Assert.That(pendingAfterFirstMigration, Is.Empty,
                "No Example migrations should remain pending after initialization.");
            Assert.That(tables, Does.Contain("DatabaseIntegrationRecords"));
            Assert.That(tables, Does.Contain("Clients"));
            Assert.That(tables, Does.Contain("Providers"));
            Assert.That(tables, Does.Contain("Products"));
            Assert.That(tables, Does.Contain("Warehouses"));
            Assert.That(tables, Does.Contain("WarehouseStocks"));
            Assert.That(tables, Does.Contain("Invoices"));
            Assert.That(tables, Does.Contain("InvoiceLines"));
            Assert.That(tables, Does.Contain("ProdInvoices"));
            Assert.That(tables, Does.Contain("ProdInvoiceLines"));
        });

        // A second migration run must be a no-op for the already-applied migration history.
        await context.Database.MigrateAsync();

        var appliedAfterSecondMigration = (await context.Database.GetAppliedMigrationsAsync()).ToArray();
        var pendingAfterSecondMigration = (await context.Database.GetPendingMigrationsAsync()).ToArray();
        var tablesAfterSecondMigration = await ReadTablesInExampleSchemaAsync(context);

        Assert.Multiple(() =>
        {
            Assert.That(appliedAfterSecondMigration, Is.EqualTo(appliedAfterFirstMigration),
                "A second run must not add or reapply migration-history entries.");
            Assert.That(pendingAfterSecondMigration, Is.Empty);
            Assert.That(tablesAfterSecondMigration, Is.EquivalentTo(tables),
                "Rerunning migrations must not recreate, remove or rename Example tables.");
        });

        Assert.That(appliedAfterFirstMigration, Is.SupersetOf(appliedBeforeMigration),
            "Migrations that were already applied must remain in the migration history.");
    }

    private static string NormalizeSqlServerConnectionString(string connectionString)
    {
        // SqlClient uses "Server=host,port", while some local environment
        // configurations express the same endpoint as "Server=host;Port=port".
        // Normalize only this endpoint syntax; credentials and other settings
        // are passed through unchanged.
        var values = new System.Data.Common.DbConnectionStringBuilder
        {
            ConnectionString = connectionString
        };

        if (values.TryGetValue("Port", out var portValue))
        {
            var serverKey = new[] { "Server", "Data Source", "Address", "Addr", "Network Address" }
                .FirstOrDefault(values.ContainsKey);

            if (serverKey is null || string.IsNullOrWhiteSpace(Convert.ToString(values[serverKey])))
            {
                throw new ArgumentException(
                    "A SQL Server connection string containing 'Port' must also specify a server endpoint.",
                    nameof(connectionString));
            }

            var server = Convert.ToString(values[serverKey])!;
            if (server.Contains(',', StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "Specify the SQL Server port either in the server endpoint (host,port) or as 'Port', not both.",
                    nameof(connectionString));
            }

            values[serverKey] = $"{server},{portValue}";
            values.Remove("Port");
        }

        return new SqlConnectionStringBuilder(values.ConnectionString).ConnectionString;
    }

    private static async Task<HashSet<string>> ReadTablesInExampleSchemaAsync(ExampleDbContext context)
    {
        var connection = context.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;

        if (shouldClose)
        {
            await connection.OpenAsync();
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT TABLE_NAME
                FROM INFORMATION_SCHEMA.TABLES
                WHERE TABLE_SCHEMA = @schema
                  AND TABLE_TYPE = 'BASE TABLE';
                """;

            var parameter = command.CreateParameter();
            parameter.ParameterName = "@schema";
            parameter.Value = ExpectedSchema;
            command.Parameters.Add(parameter);

            var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                tables.Add(reader.GetString(0));
            }

            return tables;
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static ExampleDbContext CreateContext(string connectionString)
        => new(
            Options.Create(new KukulcanDatabaseOptions
            {
                Provider = DatabaseProvider.SqlServer,
                ConnectionString = connectionString,
                Migration = new KukulcanDatabaseOptions.MigrationOptions
                {
                    AutoMigrateOnStartup = false,
                    SeedDataOnStartup = false
                }
            }),
            new TestTenantContext(Guid.NewGuid()),
            new TestClock(),
            new TestDomainEventDispatcher());

    private sealed class TestTenantContext(Guid tenantId) : ITenantContext
    {
        public Guid TenantId { get; } = tenantId;
    }

    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }

    private sealed class TestDomainEventDispatcher : IDomainEventDispatcher
    {
        public Task DispatchAsync(IDomainEvent domainEvent, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(domainEvent);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }
}

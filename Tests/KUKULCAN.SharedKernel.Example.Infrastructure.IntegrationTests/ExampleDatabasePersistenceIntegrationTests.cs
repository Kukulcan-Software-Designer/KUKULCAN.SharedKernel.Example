using KUKULCAN.SharedKernel.Abstractions;
using KUKULCAN.SharedKernel.Database.Abstractions;
using KUKULCAN.SharedKernel.Database.Configuration;
using KUKULCAN.SharedKernel.DomainEvents.Abstractions;
using KUKULCAN.SharedKernel.Example.Infrastructure;
using KUKULCAN.SharedKernel.Example.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Testcontainers.PostgreSql;

namespace KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests;

[TestFixture]
[NonParallelizable]
public sealed class ExampleDatabasePersistenceIntegrationTests
{
    [Test]
    public async Task ExampleDatabase_PersistsAndRetrievesARecordUsingTheConfiguredProviderAndUnitOfWork()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("example_database_integration")
            .WithUsername(TestDatabaseCredentials.GenerateUserName())
            .WithPassword(TestDatabaseCredentials.GeneratePassword())
            .Build();
        await postgres.StartAsync();
        using var connectionStringScope = new TestcontainersConnectionStringScope(postgres.GetConnectionString());

        var settings = new Dictionary<string, string?>
        {
            [$"{KukulcanDatabaseOptions.SectionKey}:Provider"] = nameof(DatabaseProvider.PostgresSql),
            [$"{KukulcanDatabaseOptions.SectionKey}:ConnectionString"] = TestcontainersConnectionStringScope.Current,
            [$"{KukulcanDatabaseOptions.SectionKey}:Migration:AutoMigrateOnStartup"] = "false",
            [$"{KukulcanDatabaseOptions.SectionKey}:Migration:SeedDataOnStartup"] = "false"
        };
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        var tenantId = Guid.NewGuid();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IClock, TestClock>();
        services.AddSingleton<IDomainEventDispatcher, TestDomainEventDispatcher>();
        services.AddScoped<ITenantContext>(_ => new TestTenantContext(tenantId));
        services.AddExampleDatabase(configuration);

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await context.Database.EnsureCreatedAsync();

        var record = new DatabaseIntegrationRecord
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Value = "database-provider-integration"
        };
        context.DatabaseIntegrationRecords.Add(record);

        Assert.That(await unitOfWork.SaveChangesAsync(), Is.EqualTo(1));

        context.ChangeTracker.Clear();
        var persisted = await context.DatabaseIntegrationRecords
            .AsNoTracking()
            .SingleAsync(entity => entity.Id == record.Id);

        Assert.Multiple(() =>
        {
            Assert.That(persisted.Id, Is.EqualTo(record.Id));
            Assert.That(persisted.Value, Is.EqualTo("database-provider-integration"));
            Assert.That(persisted.TenantId, Is.EqualTo(tenantId));
        });

        await using var otherTenantContext = new ExampleDbContext(
            Options.Create(new KukulcanDatabaseOptions
            {
                Provider = DatabaseProvider.PostgresSql,
                ConnectionString = TestcontainersConnectionStringScope.Current,
                Migration = new KukulcanDatabaseOptions.MigrationOptions
                {
                    AutoMigrateOnStartup = false,
                    SeedDataOnStartup = false
                }
            }),
            new TestTenantContext(Guid.NewGuid()),
            new TestClock(),
            new TestDomainEventDispatcher());
        Assert.That(
            await otherTenantContext.DatabaseIntegrationRecords
                .AsNoTracking()
                .SingleOrDefaultAsync(entity => entity.Id == record.Id),
            Is.Null);
    }

    [Test]
    public async Task PostgreSqlConnectionFailure_IsNotReportedAsSuccessfulConnection()
    {
        const string passwordSentinel = "never-log-this-secret";
        const string connectionString =
            "Host=127.0.0.1;Port=1;Database=example-tests;Username=example-test-user;Password="
            + passwordSentinel + ";Timeout=1";

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{KukulcanDatabaseOptions.SectionKey}:Provider"] = nameof(DatabaseProvider.PostgresSql),
                [$"{KukulcanDatabaseOptions.SectionKey}:ConnectionString"] = connectionString,
                [$"{KukulcanDatabaseOptions.SectionKey}:Pool:Enabled"] = "false",
                [$"{KukulcanDatabaseOptions.SectionKey}:Migration:AutoMigrateOnStartup"] = "false",
                [$"{KukulcanDatabaseOptions.SectionKey}:Migration:SeedDataOnStartup"] = "false"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IClock, TestClock>();
        services.AddSingleton<IDomainEventDispatcher, TestDomainEventDispatcher>();
        services.AddScoped<ITenantContext>(_ => new TestTenantContext(Guid.NewGuid()));
        services.AddExampleDatabase(configuration);

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ExampleDbContext>();
        var configuredOptions = scope.ServiceProvider
            .GetRequiredService<IOptions<KukulcanDatabaseOptions>>()
            .Value;

        Assert.Multiple(() =>
        {
            Assert.That(configuredOptions.Provider, Is.EqualTo(DatabaseProvider.PostgresSql));
            Assert.That(configuredOptions.ConnectionString, Is.EqualTo(connectionString));
        });

        var exception = await Assert.CatchAsync<Exception>(
            async () => await context.Database.OpenConnectionAsync());

        Assert.That(exception, Is.Not.Null, "A failed PostgreSQL connection must be reported as an error.");
        Assert.That(
            exception!.ToString(),
            Does.Not.Contain(passwordSentinel),
            "Connection failures must not expose the configured password in exception details.");
    }

    [Test]
    public void AddExampleDatabase_RequiresAnExternallyConfiguredConnectionString()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{KukulcanDatabaseOptions.SectionKey}:Provider"] = nameof(DatabaseProvider.PostgresSql)
            })
            .Build();

        var services = new ServiceCollection();

        Assert.That(
            () => services.AddExampleDatabase(configuration),
            Throws.InvalidOperationException.With.Message.Contains(
                "KUKULCAN__DATABASE__CONNECTIONSTRING"));
    }


    [Test]
    public async Task PostgreSqlSoftDelete_MarksClientAsDeletedWithoutRemovingHistoricalRecord()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("example_soft_delete_integration")
            .WithUsername(TestDatabaseCredentials.GenerateUserName())
            .WithPassword(TestDatabaseCredentials.GeneratePassword())
            .Build();
        await postgres.StartAsync();
        using var connectionStringScope = new TestcontainersConnectionStringScope(postgres.GetConnectionString());

        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(TestcontainersConnectionStringScope.Current, tenantId);
        await context.Database.MigrateAsync();

        var client = new KUKULCAN.SharedKernel.Example.Domain.Entities.Client
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = "Client retained for history"
        };
        context.Clients.Add(client);
        await context.SaveChangesAsync();

        var provider = new KUKULCAN.SharedKernel.Example.Domain.Entities.Provider
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = "Provider retained for history"
        };
        context.Providers.Add(provider);
        await context.SaveChangesAsync();

        context.Clients.Remove(client);
        context.Providers.Remove(provider);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var visibleClient = await context.Clients
            .AsNoTracking()
            .SingleOrDefaultAsync(entity => entity.Id == client.Id);
        var visibleProvider = await context.Providers
            .AsNoTracking()
            .SingleOrDefaultAsync(entity => entity.Id == provider.Id);
        var persistedClient = await context.Clients
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(entity => entity.Id == client.Id);
        var persistedProvider = await context.Providers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(entity => entity.Id == provider.Id);

        Assert.Multiple(() =>
        {
            Assert.That(visibleClient, Is.Null,
                "Default client queries must exclude soft-deleted records.");
            Assert.That(visibleProvider, Is.Null,
                "Default provider queries must exclude soft-deleted records.");
            Assert.That(persistedClient.IsDeleted, Is.True,
                "Removing a client must mark it as deleted instead of physically deleting it.");
            Assert.That(persistedClient.DeletedOn, Is.Not.Null,
                "Client soft deletion must record when the client was deleted.");
            Assert.That(persistedProvider.IsDeleted, Is.True,
                "Removing a provider must mark it as deleted instead of physically deleting it.");
            Assert.That(persistedProvider.DeletedOn, Is.Not.Null,
                "Provider soft deletion must record when the provider was deleted.");
        });
    }

    [Test]
    public async Task PostgreSqlTransaction_RollbackDoesNotPersistPartialChanges()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("example_transaction_integration")
            .WithUsername(TestDatabaseCredentials.GenerateUserName())
            .WithPassword(TestDatabaseCredentials.GeneratePassword())
            .Build();
        await postgres.StartAsync();
        using var connectionStringScope = new TestcontainersConnectionStringScope(postgres.GetConnectionString());

        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(TestcontainersConnectionStringScope.Current, tenantId);
        await context.Database.MigrateAsync();

        var record = new KUKULCAN.SharedKernel.Example.Infrastructure.Persistence.DatabaseIntegrationRecord
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Value = "must-not-survive-rollback"
        };

        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync();
            context.DatabaseIntegrationRecords.Add(record);
            await context.SaveChangesAsync();
            await transaction.RollbackAsync();
        });

        context.ChangeTracker.Clear();
        var persisted = await context.DatabaseIntegrationRecords
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(entity => entity.Id == record.Id);

        Assert.That(persisted, Is.Null,
            "A rolled-back PostgreSQL transaction must not leave a partially persisted record.");
    }

    [Test]
    public async Task PostgreSqlBusinessQueries_AreScopedToTheCurrentTenant()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("example_tenant_query_integration")
            .WithUsername(TestDatabaseCredentials.GenerateUserName())
            .WithPassword(TestDatabaseCredentials.GeneratePassword())
            .Build();
        await postgres.StartAsync();
        using var connectionStringScope = new TestcontainersConnectionStringScope(postgres.GetConnectionString());

        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        await using var context = CreateContext(TestcontainersConnectionStringScope.Current, tenantId);
        await context.Database.MigrateAsync();

        var ownClient = new KUKULCAN.SharedKernel.Example.Domain.Entities.Client
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = "Current tenant client"
        };
        var otherClient = new KUKULCAN.SharedKernel.Example.Domain.Entities.Client
        {
            Id = Guid.NewGuid(),
            TenantId = otherTenantId,
            Name = "Other tenant client"
        };

        context.Clients.AddRange(ownClient, otherClient);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var visibleClients = await context.Clients
            .AsNoTracking()
            .Select(client => client.Name)
            .ToArrayAsync();

        Assert.That(visibleClients, Is.EquivalentTo(new[] { "Current tenant client" }),
            "Business queries must not return clients belonging to a different tenant.");
    }


    [Test]
    public async Task PostgreSqlDecimalColumns_UseExpectedSqlPrecisionAndRoundTripWithoutUnexpectedLoss()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("example_decimal_precision_integration")
            .WithUsername(TestDatabaseCredentials.GenerateUserName())
            .WithPassword(TestDatabaseCredentials.GeneratePassword())
            .Build();
        await postgres.StartAsync();
        using var connectionStringScope = new TestcontainersConnectionStringScope(postgres.GetConnectionString());

        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(TestcontainersConnectionStringScope.Current, tenantId);
        await context.Database.MigrateAsync();

        var actualQuantityAndPriceColumns = await context.Database.SqlQueryRaw<string>(
            """
            SELECT table_name || '.' || column_name || '=' || data_type
                || CASE WHEN data_type IN ('numeric', 'decimal')
                    THEN '(' || numeric_precision::text || ',' || numeric_scale::text || ')'
                    ELSE '' END AS "Value"
            FROM information_schema.columns
            WHERE table_schema = 'Example'
              AND (table_name, column_name) IN (
                ('WarehouseStocks', 'Quantity'),
                ('InvoiceLines', 'Quantity'),
                ('InvoiceLines', 'UnitPrice'),
                ('ProdInvoiceLines', 'Quantity'),
                ('ProdInvoiceLines', 'UnitPrice'))
            ORDER BY table_name, column_name
            """).ToArrayAsync();

        Assert.That(actualQuantityAndPriceColumns, Is.EquivalentTo(new[]
        {
            "WarehouseStocks.Quantity=bigint",
            "InvoiceLines.Quantity=bigint",
            "InvoiceLines.UnitPrice=numeric(18,3)",
            "ProdInvoiceLines.Quantity=bigint",
            "ProdInvoiceLines.UnitPrice=numeric(18,3)"
        }), "PostgreSQL must materialize BIGINT quantities and decimal(18,3) unit prices.");

        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        const long expectedQuantity = 123456789012345L;
        const decimal expectedUnitPrice = 123456789012345.678m;

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""INSERT INTO "Example"."Clients" ("Id", "TenantId", "Name") VALUES ({clientId}, {tenantId}, {"Precision client"})""");
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""INSERT INTO "Example"."Products" ("Id", "TenantId", "Code", "Name") VALUES ({productId}, {tenantId}, {"PRECISION-1"}, {"Precision product"})""");
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO "Example"."Invoices"
                ("Id", "TenantId", "ClientId", "InvoiceNumber", "IssuedAt", "ClientName")
             VALUES ({invoiceId}, {tenantId}, {clientId}, {"PRECISION-INV-1"}, {DateTimeOffset.UtcNow}, {"Precision client snapshot"})
             """);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO "Example"."InvoiceLines"
                ("Id", "TenantId", "InvoiceId", "LineNumber", "ProductId", "ProductCode", "ProductName", "Quantity", "UnitPrice")
             VALUES ({lineId}, {tenantId}, {invoiceId}, {1}, {productId}, {"PRECISION-1"}, {"Precision product snapshot"}, {expectedQuantity}, {expectedUnitPrice})
             """);

        context.ChangeTracker.Clear();
        var persistedQuantity = await context.Database.SqlQuery<long>(
            $"""SELECT "Quantity" AS "Value" FROM "Example"."InvoiceLines" WHERE "Id" = {lineId}""")
            .SingleAsync();
        var persistedUnitPrice = await context.Database.SqlQuery<decimal>(
            $"""SELECT "UnitPrice" AS "Value" FROM "Example"."InvoiceLines" WHERE "Id" = {lineId}""")
            .SingleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(persistedQuantity, Is.EqualTo(expectedQuantity),
                "An integer quantity must round-trip through PostgreSQL without changing its value.");
            Assert.That(persistedUnitPrice, Is.EqualTo(expectedUnitPrice),
                "A monetary amount must round-trip through PostgreSQL without losing its configured scale.");
        });
    }

    [Test]
    public async Task PostgreSqlBusinessPersistence_SupportsCrudAndQueriesAcrossCommercialRelationships()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("example_business_crud_integration")
            .WithUsername(TestDatabaseCredentials.GenerateUserName())
            .WithPassword(TestDatabaseCredentials.GeneratePassword())
            .Build();
        await postgres.StartAsync();
        using var connectionStringScope = new TestcontainersConnectionStringScope(postgres.GetConnectionString());

        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(TestcontainersConnectionStringScope.Current, tenantId);
        await context.Database.MigrateAsync();

        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var lineId = Guid.NewGuid();
        var disposableProductId = Guid.NewGuid();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""INSERT INTO "Example"."Clients" ("Id", "TenantId", "Name") VALUES ({clientId}, {tenantId}, {"CRUD client"})""");
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""INSERT INTO "Example"."Products" ("Id", "TenantId", "Code", "Name") VALUES ({productId}, {tenantId}, {"CRUD-P1"}, {"Original product"})""");
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO "Example"."Invoices"
                ("Id", "TenantId", "ClientId", "InvoiceNumber", "IssuedAt", "ClientName")
             VALUES ({invoiceId}, {tenantId}, {clientId}, {"CRUD-INV-1"}, {DateTimeOffset.UtcNow}, {"Client at sale"})
             """);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO "Example"."InvoiceLines"
                ("Id", "TenantId", "InvoiceId", "LineNumber", "ProductId", "ProductCode", "ProductName", "Quantity", "UnitPrice")
             VALUES ({lineId}, {tenantId}, {invoiceId}, {1}, {productId}, {"CRUD-P1"}, {"Product at sale"}, {2L}, {19.95m})
             """);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""INSERT INTO "Example"."Products" ("Id", "TenantId", "Code", "Name") VALUES ({disposableProductId}, {tenantId}, {"CRUD-DELETE"}, {"Temporary product"})""");

        var initiallyReadName = await context.Database.SqlQuery<string>(
            $"""SELECT "Name" AS "Value" FROM "Example"."Products" WHERE "Id" = {productId}""")
            .SingleAsync();
        Assert.That(initiallyReadName, Is.EqualTo("Original product"),
            "A newly inserted product must be readable from PostgreSQL.");

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "Example"."Products" SET "Code" = {"CRUD-P1-UPDATED"}, "Name" = {"Updated product"} WHERE "Id" = {productId} AND "TenantId" = {tenantId}""");
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "Example"."Clients" SET "Name" = {"Updated client"} WHERE "Id" = {clientId} AND "TenantId" = {tenantId}""");

        var joinedCommercialData = await context.Database.SqlQuery<string>(
            $"""
             SELECT c."Name" || '|' || p."Code" || '|' || p."Name" || '|'
                    || i."ClientName" || '|' || il."ProductCode" || '|' || il."ProductName" AS "Value"
             FROM "Example"."Invoices" AS i
             INNER JOIN "Example"."Clients" AS c
                ON c."TenantId" = i."TenantId" AND c."Id" = i."ClientId"
             INNER JOIN "Example"."InvoiceLines" AS il
                ON il."TenantId" = i."TenantId" AND il."InvoiceId" = i."Id"
             INNER JOIN "Example"."Products" AS p
                ON p."TenantId" = il."TenantId" AND p."Id" = il."ProductId"
             WHERE i."Id" = {invoiceId}
             """).SingleAsync();

        Assert.That(joinedCommercialData,
            Is.EqualTo("Updated client|CRUD-P1-UPDATED|Updated product|Client at sale|CRUD-P1|Product at sale"),
            "Relational queries must resolve current master data while retaining the invoice's historical snapshots.");

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""DELETE FROM "Example"."Products" WHERE "Id" = {disposableProductId} AND "TenantId" = {tenantId}""");
        var deletedProductCount = await context.Database.SqlQuery<int>(
            $"""SELECT COUNT(*)::integer AS "Value" FROM "Example"."Products" WHERE "Id" = {disposableProductId}""")
            .SingleAsync();

        Assert.That(deletedProductCount, Is.Zero,
            "A product without dependent commercial records must be physically removable.");

        var retainedInvoiceLineCount = await context.Database.SqlQuery<int>(
            $"""SELECT COUNT(*)::integer AS "Value" FROM "Example"."InvoiceLines" WHERE "Id" = {lineId}""")
            .SingleAsync();
        Assert.That(retainedInvoiceLineCount, Is.EqualTo(1),
            "Updating master data or deleting an unrelated product must not remove persisted invoice lines.");
    }


    [Test]
    public async Task PostgreSqlSoftDelete_PreservesSalesAndPurchaseDocumentsAndHistoricalSnapshots()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("example_commercial_history_soft_delete")
            .WithUsername(TestDatabaseCredentials.GenerateUserName())
            .WithPassword(TestDatabaseCredentials.GeneratePassword())
            .Build();
        await postgres.StartAsync();
        using var connectionStringScope = new TestcontainersConnectionStringScope(postgres.GetConnectionString());

        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(TestcontainersConnectionStringScope.Current, tenantId);
        await context.Database.MigrateAsync();

        var client = new KUKULCAN.SharedKernel.Example.Domain.Entities.Client
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = "Historical sales client"
        };
        var provider = new KUKULCAN.SharedKernel.Example.Domain.Entities.Provider
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = "Historical purchase provider"
        };
        var product = new KUKULCAN.SharedKernel.Example.Domain.Entities.Product
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Code = "HISTORY-PRODUCT-01",
            Name = "Historical product name"
        };

        context.Clients.Add(client);
        context.Providers.Add(provider);
        context.Products.Add(product);
        await context.SaveChangesAsync();

        var salesInvoiceId = Guid.NewGuid();
        var salesLineId = Guid.NewGuid();
        var purchaseInvoiceId = Guid.NewGuid();
        var purchaseLineId = Guid.NewGuid();
        var issuedAt = DateTimeOffset.UtcNow;
        const string salesClientSnapshot = "Historical sales client";
        const string purchaseProviderSnapshot = "Historical purchase provider";
        const string productCodeSnapshot = "HISTORY-PRODUCT-01";
        const string productNameSnapshot = "Historical product name";

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO "Example"."Invoices"
                ("Id", "TenantId", "ClientId", "InvoiceNumber", "IssuedAt", "ClientName")
             VALUES ({salesInvoiceId}, {tenantId}, {client.Id}, {"HIST-SALE-001"}, {issuedAt}, {salesClientSnapshot})
             """);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO "Example"."InvoiceLines"
                ("Id", "TenantId", "InvoiceId", "LineNumber", "ProductId", "ProductCode", "ProductName", "Quantity", "UnitPrice")
             VALUES ({salesLineId}, {tenantId}, {salesInvoiceId}, {1}, {product.Id}, {productCodeSnapshot}, {productNameSnapshot}, {2L}, {12.75m})
             """);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO "Example"."ProdInvoices"
                ("Id", "TenantId", "ProviderId", "InvoiceNumber", "IssuedAt", "ProviderName")
             VALUES ({purchaseInvoiceId}, {tenantId}, {provider.Id}, {"HIST-PURCHASE-001"}, {issuedAt}, {purchaseProviderSnapshot})
             """);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO "Example"."ProdInvoiceLines"
                ("Id", "TenantId", "ProdInvoiceId", "LineNumber", "ProductId", "ProductCode", "ProductName", "Quantity", "UnitPrice")
             VALUES ({purchaseLineId}, {tenantId}, {purchaseInvoiceId}, {1}, {product.Id}, {productCodeSnapshot}, {productNameSnapshot}, {5L}, {8.25m})
             """);

        context.ChangeTracker.Clear();
        var clientToDelete = await context.Clients.SingleAsync(entity => entity.Id == client.Id);
        var providerToDelete = await context.Providers.SingleAsync(entity => entity.Id == provider.Id);
        context.Clients.Remove(clientToDelete);
        context.Providers.Remove(providerToDelete);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var visibleClient = await context.Clients
            .AsNoTracking()
            .SingleOrDefaultAsync(entity => entity.Id == client.Id);
        var visibleProvider = await context.Providers
            .AsNoTracking()
            .SingleOrDefaultAsync(entity => entity.Id == provider.Id);

        var salesInvoiceCount = await context.Database.SqlQuery<int>(
            $"""SELECT COUNT(*)::integer AS "Value" FROM "Example"."Invoices" WHERE "Id" = {salesInvoiceId}""")
            .SingleAsync();
        var salesLineCount = await context.Database.SqlQuery<int>(
            $"""SELECT COUNT(*)::integer AS "Value" FROM "Example"."InvoiceLines" WHERE "Id" = {salesLineId}""")
            .SingleAsync();
        var purchaseInvoiceCount = await context.Database.SqlQuery<int>(
            $"""SELECT COUNT(*)::integer AS "Value" FROM "Example"."ProdInvoices" WHERE "Id" = {purchaseInvoiceId}""")
            .SingleAsync();
        var purchaseLineCount = await context.Database.SqlQuery<int>(
            $"""SELECT COUNT(*)::integer AS "Value" FROM "Example"."ProdInvoiceLines" WHERE "Id" = {purchaseLineId}""")
            .SingleAsync();

        var salesSnapshots = await context.Database.SqlQuery<string>(
            $"""
             SELECT i."ClientName" || '|' || line."ProductCode" || '|' || line."ProductName" AS "Value"
             FROM "Example"."Invoices" AS i
             INNER JOIN "Example"."InvoiceLines" AS line
                ON line."TenantId" = i."TenantId" AND line."InvoiceId" = i."Id"
             WHERE i."Id" = {salesInvoiceId} AND line."Id" = {salesLineId}
             """).SingleAsync();
        var purchaseSnapshots = await context.Database.SqlQuery<string>(
            $"""
             SELECT i."ProviderName" || '|' || line."ProductCode" || '|' || line."ProductName" AS "Value"
             FROM "Example"."ProdInvoices" AS i
             INNER JOIN "Example"."ProdInvoiceLines" AS line
                ON line."TenantId" = i."TenantId" AND line."ProdInvoiceId" = i."Id"
             WHERE i."Id" = {purchaseInvoiceId} AND line."Id" = {purchaseLineId}
             """).SingleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(visibleClient, Is.Null,
                "Ordinary client queries must hide a logically deleted client.");
            Assert.That(visibleProvider, Is.Null,
                "Ordinary provider queries must hide a logically deleted provider.");
            Assert.That(salesInvoiceCount, Is.EqualTo(1),
                "The sales invoice must remain stored after the client is logically deleted.");
            Assert.That(salesLineCount, Is.EqualTo(1),
                "The sales invoice line must remain stored after the client is logically deleted.");
            Assert.That(purchaseInvoiceCount, Is.EqualTo(1),
                "The purchase invoice must remain stored after the provider is logically deleted.");
            Assert.That(purchaseLineCount, Is.EqualTo(1),
                "The purchase invoice line must remain stored after the provider is logically deleted.");
            Assert.That(salesSnapshots,
                Is.EqualTo($"{salesClientSnapshot}|{productCodeSnapshot}|{productNameSnapshot}"),
                "The sales document and product snapshots must retain their original values.");
            Assert.That(purchaseSnapshots,
                Is.EqualTo($"{purchaseProviderSnapshot}|{productCodeSnapshot}|{productNameSnapshot}"),
                "The purchase document and product snapshots must retain their original values.");
        });
    }

    private static ExampleDbContext CreateContext(string connectionString, Guid tenantId)
        => new(
            Options.Create(new KukulcanDatabaseOptions
            {
                Provider = DatabaseProvider.PostgresSql,
                ConnectionString = connectionString,
                Migration = new KukulcanDatabaseOptions.MigrationOptions
                {
                    AutoMigrateOnStartup = false,
                    SeedDataOnStartup = false
                }
            }),
            new TestTenantContext(tenantId),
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

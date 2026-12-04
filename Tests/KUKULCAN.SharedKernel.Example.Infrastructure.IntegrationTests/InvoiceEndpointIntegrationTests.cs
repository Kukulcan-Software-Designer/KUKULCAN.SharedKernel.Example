using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KUKULCAN.SharedKernel.Abstractions;
using KUKULCAN.SharedKernel.Database.Configuration;
using KUKULCAN.SharedKernel.Example.Domain.Entities;
using KUKULCAN.SharedKernel.Example.Infrastructure;
using KUKULCAN.SharedKernel.Example.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace KUKULCAN.SharedKernel.Example.Infrastructure.IntegrationTests;

[TestFixture]
[NonParallelizable]
public sealed class InvoiceEndpointIntegrationTests : ExampleDatabaseTestFixture
{
    private static readonly string SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
    private const string Issuer = "issue-8-invoice-tests";
    private const string Audience = "issue-8-invoice-api";

    private static readonly DateTimeOffset I18_035FixedUtcNow =
        new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [TestCase("2026-12-02T10:00:00Z", true)]
    [TestCase("2026-12-03T00:30:00+02:00", true)]
    [TestCase("2026-12-01T23:30:00-02:00", true)]
    [TestCase("2026-12-02T00:30:00+02:00", false)]
    [TestCase("2026-12-02T23:30:00-02:00", false)]
    [TestCase("2026-12-01T23:59:59Z", false)]
    [TestCase("2026-12-03T00:00:00Z", false)]
    public async Task CreateInvoice_WithIssuedAtOffset_ValidatesUtcCalendarDate(
        string issuedAtText,
        bool expectedAccepted)
    {
        var tenantId = Guid.NewGuid();
        var clientName = "I18-035 UTC date client";
        var invoiceNumber = $"I18-035-{Guid.NewGuid():N}";
        var seeded = await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(
                null,
                $"I18-035-SEED-{Guid.NewGuid():N}",
                clientName,
                I18_035FixedUtcNow));
        var requestIssuedAt = DateTimeOffset.Parse(issuedAtText, CultureInfo.InvariantCulture);
        var expectedUtc = requestIssuedAt.ToUniversalTime();

        await using var factory = new InvoiceTestApplicationFactory(
            ConnectionString,
            ProviderName,
            tenantId,
            I18_035FixedUtcNow);
        using var client = CreateAuthenticatedClient(factory, tenantId);

        int invoiceCountBefore;
        int lineCountBefore;
        await using (var beforeContext = CreateDbContext(tenantId))
        {
            invoiceCountBefore = await beforeContext.Invoices.CountAsync(entity => entity.TenantId == tenantId);
            lineCountBefore = await beforeContext.InvoiceLines.CountAsync(entity => entity.TenantId == tenantId);
        }

        using var response = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId = seeded.ClientIds[clientName],
                invoiceNumber,
                issuedAt = requestIssuedAt,
                lines = new[]
                {
                    new
                    {
                        lineNumber = 1,
                        productId = seeded.ProductIds[0],
                        quantity = 2L,
                        unitPrice = 15.50m
                    }
                }
            });

        await using var verificationContext = CreateDbContext(tenantId);
        if (!expectedAccepted)
        {
            var invoiceCountAfter = await verificationContext.Invoices
                .CountAsync(entity => entity.TenantId == tenantId);
            var lineCountAfter = await verificationContext.InvoiceLines
                .CountAsync(entity => entity.TenantId == tenantId);

            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(response.Content.Headers.ContentType?.MediaType,
                    Is.EqualTo("application/problem+json"));
                Assert.That(invoiceCountAfter, Is.EqualTo(invoiceCountBefore),
                    "A rejected UTC date must not persist an Invoice header.");
                Assert.That(lineCountAfter, Is.EqualTo(lineCountBefore),
                    "A rejected UTC date must not persist InvoiceLine records.");
            });
            return;
        }

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var invoiceId = payload.GetProperty("id").GetGuid();
        var responseIssuedAt = payload.GetProperty("issuedAt").GetDateTimeOffset();
        var persistedInvoice = await verificationContext.Invoices
            .SingleAsync(entity => entity.Id == invoiceId && entity.TenantId == tenantId);
        var persistedLines = await verificationContext.InvoiceLines
            .Where(line => line.InvoiceId == invoiceId && line.TenantId == tenantId)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(responseIssuedAt.ToUniversalTime(), Is.EqualTo(expectedUtc));
            Assert.That(persistedInvoice.IssuedAt.ToUniversalTime(), Is.EqualTo(expectedUtc));
            Assert.That(persistedLines, Has.Count.EqualTo(1));
            Assert.That(persistedLines[0].ProductId, Is.EqualTo(seeded.ProductIds[0]));
        });
    }


    [Test]
    public async Task CreateInvoice_WithoutExplicitIssuedAtOffset_ReturnsBadRequestAndDoesNotPersistInvoiceOrLines()
    {
        var tenantId = Guid.NewGuid();
        const string clientName = "I18-035 Missing offset client";
        var invoiceNumber = $"I18-035-NO-OFFSET-{Guid.NewGuid():N}";
        var seeded = await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(
                null,
                $"I18-035-SEED-{Guid.NewGuid():N}",
                clientName,
                I18_035FixedUtcNow));

        await using var factory = new InvoiceTestApplicationFactory(
            ConnectionString,
            ProviderName,
            tenantId,
            I18_035FixedUtcNow);
        using var client = CreateAuthenticatedClient(factory, tenantId);

        int invoiceCountBefore;
        int lineCountBefore;
        await using (var beforeContext = CreateDbContext(tenantId))
        {
            invoiceCountBefore = await beforeContext.Invoices.CountAsync(entity => entity.TenantId == tenantId);
            lineCountBefore = await beforeContext.InvoiceLines.CountAsync(entity => entity.TenantId == tenantId);
        }

        var requestBody = JsonSerializer.Serialize(new
        {
            clientId = seeded.ClientIds[clientName],
            invoiceNumber,
            issuedAt = "2026-12-02T10:00:00",
            lines = new[]
            {
                new
                {
                    lineNumber = 1,
                    productId = seeded.ProductIds[0],
                    quantity = 2L,
                    unitPrice = 15.50m
                }
            }
        });

        using var response = await client.PostAsync(
            "/api/example/invoices",
            new StringContent(requestBody, Encoding.UTF8, "application/json"));

        await using var verificationContext = CreateDbContext(tenantId);
        var invoiceCountAfter = await verificationContext.Invoices
            .CountAsync(entity => entity.TenantId == tenantId);
        var lineCountAfter = await verificationContext.InvoiceLines
            .CountAsync(entity => entity.TenantId == tenantId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(response.Content.Headers.ContentType?.MediaType,
                Is.EqualTo("application/problem+json"));
            Assert.That(invoiceCountAfter, Is.EqualTo(invoiceCountBefore),
                "A request without an explicit IssuedAt offset must not persist an Invoice header.");
            Assert.That(lineCountAfter, Is.EqualTo(lineCountBefore),
                "A request without an explicit IssuedAt offset must not persist InvoiceLine records.");
        });
    }


    [Test]
    public async Task GetInvoices_ReturnsPagedSummariesOrderedByIssuedAtAndIdDescending()
    {
        var tenantId = Guid.NewGuid();
        var issuedAt = new DateTimeOffset(2026, 7, 5, 10, 0, 0, TimeSpan.Zero);
        var oldestId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var newestTieId = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var olderTieId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var seeded = await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(oldestId, "SALE-001", "Álvaro Núñez", issuedAt.AddDays(-1)),
            new InvoiceSeed(olderTieId, "SALE-002", "Beatriz García", issuedAt),
            new InvoiceSeed(newestTieId, "SALE-003", "Álvaro Núñez", issuedAt));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var response = await client.GetAsync("/api/example/invoices");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(payload.GetProperty("page").GetInt32(), Is.EqualTo(1));
            Assert.That(payload.GetProperty("pageSize").GetInt32(), Is.EqualTo(25));
            Assert.That(payload.GetProperty("totalCount").GetInt32(), Is.EqualTo(3));
            Assert.That(payload.GetProperty("totalPages").GetInt32(), Is.EqualTo(1));
            Assert.That(items.Select(item => item.GetProperty("id").GetGuid()),
                Is.EqualTo(new[] { newestTieId, olderTieId, oldestId }));
            Assert.That(items.All(item => !item.TryGetProperty("lines", out _)), Is.True);
            Assert.That(items.All(item => !item.TryGetProperty("tenantId", out _)), Is.True);
            Assert.That(items[0].GetProperty("clientName").GetString(), Is.EqualTo("Álvaro Núñez"));
            Assert.That(items[0].GetProperty("invoiceNumber").GetString(), Is.EqualTo("SALE-003"));
        });
    }


    [TestCase("invoiceNumber", "asc")]
    [TestCase("invoiceNumber", "desc")]
    [TestCase("issuedAt", "asc")]
    [TestCase("issuedAt", "desc")]
    [TestCase("clientName", "asc")]
    [TestCase("clientName", "desc")]
    public async Task GetInvoices_WithAllowedSortField_OrdersInRequestedDirectionWithStableIdTieBreaker(
        string sortBy, string sortDirection)
    {
        var tenantId = Guid.NewGuid();
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var thirdId = Guid.NewGuid();
        var issuedAt = new DateTimeOffset(2026, 7, 5, 10, 0, 0, TimeSpan.Zero);
        var seeded = await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(firstId, "SORT-SALE-B", "Bravo Client", issuedAt.AddDays(-1)),
            new InvoiceSeed(secondId, "SORT-SALE-A", "Alpha Client", issuedAt),
            new InvoiceSeed(thirdId, "SORT-SALE-C", "Alpha Client", issuedAt));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var response = await client.GetAsync(
            $"/api/example/invoices?sortBy={sortBy}&sortDirection={sortDirection}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var actualIds = payload.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid()).ToArray();
        var comparer = Comparer<IComparable>.Default;
        IOrderedEnumerable<Invoice> ordered = string.Equals(
            sortDirection, "desc", StringComparison.OrdinalIgnoreCase)
            ? seeded.Invoices.OrderByDescending(invoice => SortValue(invoice, sortBy), comparer)
            : seeded.Invoices.OrderBy(invoice => SortValue(invoice, sortBy), comparer);
        var expected = (string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase)
                ? ordered.ThenByDescending(invoice => invoice.Id)
                : ordered.ThenBy(invoice => invoice.Id))
            .Select(invoice => invoice.Id);

        Assert.That(actualIds, Is.EqualTo(expected));
    }

    [Test]
    public async Task GetInvoices_WithClientAndUtcDateRange_IncludesBothInclusiveBoundaries()
    {
        var tenantId = Guid.NewGuid();
        var lowerBoundary = new DateTimeOffset(2026, 7, 5, 10, 0, 0, TimeSpan.Zero);
        var upperBoundary = lowerBoundary.AddHours(2);
        var seeded = await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(null, "SALE-LOWER", "Álvaro Núñez", lowerBoundary),
            new InvoiceSeed(null, "SALE-UPPER", "Álvaro Núñez", upperBoundary),
            new InvoiceSeed(null, "SALE-AFTER", "Álvaro Núñez", upperBoundary.AddSeconds(1)),
            new InvoiceSeed(null, "SALE-OTHER-CLIENT", "Beatriz García", lowerBoundary));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        var query =
            $"clientId={seeded.ClientIds["Álvaro Núñez"]}" +
            $"&issuedFrom={Uri.EscapeDataString("2026-07-05T12:00:00+02:00")}" +
            $"&issuedTo={Uri.EscapeDataString("2026-07-05T07:00:00-05:00")}";
        using var response = await client.GetAsync($"/api/example/invoices?{query}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(items, Has.Length.EqualTo(2));
            Assert.That(items.Select(item => item.GetProperty("invoiceNumber").GetString()),
                Is.EquivalentTo(new[] { "SALE-LOWER", "SALE-UPPER" }));
            Assert.That(payload.GetProperty("totalCount").GetInt32(), Is.EqualTo(2));
        });
    }

    [Test]
    public async Task GetInvoices_WithClientAndIssuedFromOnly_IncludesInclusiveUtcLowerBoundary()
    {
        var tenantId = Guid.NewGuid();
        var issuedFrom = new DateTimeOffset(2026, 7, 5, 10, 0, 0, TimeSpan.Zero);
        var seeded = await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(null, "SALE-T43-LOWER", "Álvaro Núñez", issuedFrom),
            new InvoiceSeed(null, "SALE-T43-AFTER", "Álvaro Núñez", issuedFrom.AddHours(1)),
            new InvoiceSeed(null, "SALE-T43-BEFORE", "Álvaro Núñez", issuedFrom.AddSeconds(-1)),
            new InvoiceSeed(null, "SALE-T43-OTHER-CLIENT", "Beatriz García", issuedFrom.AddHours(1)));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        var query =
            $"clientId={seeded.ClientIds["Álvaro Núñez"]}" +
            $"&issuedFrom={Uri.EscapeDataString("2026-07-05T12:00:00+02:00")}";
        using var response = await client.GetAsync($"/api/example/invoices?{query}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(items, Has.Length.EqualTo(2));
            Assert.That(items.Select(item => item.GetProperty("invoiceNumber").GetString()),
                Is.EquivalentTo(new[] { "SALE-T43-LOWER", "SALE-T43-AFTER" }));
            Assert.That(payload.GetProperty("totalCount").GetInt32(), Is.EqualTo(2));
        });
    }

    [Test]
    public async Task GetInvoices_WithInvoiceNumber_UsesExactCaseAndAccentInsensitiveMatching()
    {
        var tenantId = Guid.NewGuid();
        await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(null, "FÁCT-001", "Álvaro Núñez", DateTimeOffset.UtcNow),
            new InvoiceSeed(null, "FACT-001-EXTRA", "Álvaro Núñez", DateTimeOffset.UtcNow));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var response = await client.GetAsync(
            $"/api/example/invoices?invoiceNumber={Uri.EscapeDataString("fact-001")}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(items, Has.Length.EqualTo(1));
            Assert.That(items[0].GetProperty("invoiceNumber").GetString(), Is.EqualTo("FÁCT-001"));
        });
    }

    [Test]
    public async Task GetInvoices_WithClientName_UsesContainsMatchingInsensitiveToCaseAndAccents()
    {
        var tenantId = Guid.NewGuid();
        await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(null, "SALE-ALVARO", "Álvaro Núñez Distribuciones", DateTimeOffset.UtcNow),
            new InvoiceSeed(null, "SALE-OTHER", "Beatriz García", DateTimeOffset.UtcNow));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var response = await client.GetAsync(
            $"/api/example/invoices?clientName={Uri.EscapeDataString("alvaro nunez")}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(items, Has.Length.EqualTo(1));
            Assert.That(items[0].GetProperty("invoiceNumber").GetString(), Is.EqualTo("SALE-ALVARO"));
            Assert.That(items[0].GetProperty("clientName").GetString(),
                Is.EqualTo("Álvaro Núñez Distribuciones"));
        });
    }

    [Test]
    public async Task GetInvoices_WithClientNameInternalSubstring_UsesContainsMatchingInsensitiveToCaseAndAccents()
    {
        var tenantId = Guid.NewGuid();
        await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(null, "SALE-CLIENT-INTERNAL", "Distribuciones ÁLVARO Núñez del Sur", DateTimeOffset.UtcNow),
            new InvoiceSeed(null, "SALE-CLIENT-OTHER", "Beatriz García", DateTimeOffset.UtcNow));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var response = await client.GetAsync(
            $"/api/example/invoices?clientName={Uri.EscapeDataString("vArO nUnEz")}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(items, Has.Length.EqualTo(1));
            Assert.That(items[0].GetProperty("invoiceNumber").GetString(), Is.EqualTo("SALE-CLIENT-INTERNAL"));
            Assert.That(items[0].GetProperty("clientName").GetString(),
                Is.EqualTo("Distribuciones ÁLVARO Núñez del Sur"));
            Assert.That(payload.GetProperty("totalCount").GetInt32(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetInvoices_WithEquivalentUtcAndOffsetDateRanges_ReturnsSameResults()
    {
        var tenantId = Guid.NewGuid();
        var lowerBoundary = new DateTimeOffset(2026, 7, 5, 10, 0, 0, TimeSpan.Zero);
        var upperBoundary = lowerBoundary.AddHours(2);
        var seeded = await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(null, "SALE-T50-LOWER", "Álvaro Núñez", lowerBoundary),
            new InvoiceSeed(null, "SALE-T50-MIDDLE", "Álvaro Núñez", lowerBoundary.AddHours(1)),
            new InvoiceSeed(null, "SALE-T50-UPPER", "Álvaro Núñez", upperBoundary),
            new InvoiceSeed(null, "SALE-T50-AFTER", "Álvaro Núñez", upperBoundary.AddSeconds(1)));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        var utcQuery =
            $"clientId={seeded.ClientIds["Álvaro Núñez"]}" +
            $"&issuedFrom={Uri.EscapeDataString("2026-07-05T10:00:00Z")}" +
            $"&issuedTo={Uri.EscapeDataString("2026-07-05T12:00:00Z")}";
        var offsetQuery =
            $"clientId={seeded.ClientIds["Álvaro Núñez"]}" +
            $"&issuedFrom={Uri.EscapeDataString("2026-07-05T12:00:00+02:00")}" +
            $"&issuedTo={Uri.EscapeDataString("2026-07-05T14:00:00+02:00")}";

        using var utcResponse = await client.GetAsync($"/api/example/invoices?{utcQuery}");
        using var offsetResponse = await client.GetAsync($"/api/example/invoices?{offsetQuery}");

        Assert.That(utcResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(offsetResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var utcPayload = await utcResponse.Content.ReadFromJsonAsync<JsonElement>();
        var offsetPayload = await offsetResponse.Content.ReadFromJsonAsync<JsonElement>();
        var utcIds = utcPayload.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid()).ToArray();
        var offsetIds = offsetPayload.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid()).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(utcIds, Is.EquivalentTo(offsetIds));
            Assert.That(utcIds, Is.EquivalentTo(seeded.Invoices.Select(invoice => invoice.Id).Take(3)));
            Assert.That(utcPayload.GetProperty("totalCount").GetInt32(), Is.EqualTo(3));
            Assert.That(offsetPayload.GetProperty("totalCount").GetInt32(), Is.EqualTo(3));
        });
    }

    [Test]
    public async Task GetInvoiceById_I18_025_ReturnsHistoricalLineSnapshotsWhenProductIsDeletedAndClientIsDeleted()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var firstProductId = Guid.NewGuid();
        var secondProductId = Guid.NewGuid();
        const string originalClientName = "Álvaro Núñez";
        const string invoiceNumber = "SALE-HISTORY-001";
        var issuedAt = new DateTimeOffset(2026, 7, 5, 10, 30, 0, TimeSpan.Zero);

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = originalClientName
            });
            seedContext.Products.AddRange(
                new Product
                {
                    Id = firstProductId,
                    TenantId = tenantId,
                    Code = "HIST-001",
                    Name = "Historical product one",
                    Description = "Invoice endpoint history test product one"
                },
                new Product
                {
                    Id = secondProductId,
                    TenantId = tenantId,
                    Code = "HIST-002",
                    Name = "Historical product two",
                    Description = "Invoice endpoint history test product two"
                });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(
            ConnectionString,
            ProviderName,
            tenantId,
            issuedAt);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var createResponse = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId,
                invoiceNumber,
                issuedAt,
                lines = new[]
                {
                    new { lineNumber = 1, productId = firstProductId, quantity = 2L, unitPrice = 15.50m },
                    new { lineNumber = 2, productId = secondProductId, quantity = 3L, unitPrice = 8.25m }
                }
            });

        Assert.That(createResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var createdPayload = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var invoiceId = createdPayload.GetProperty("id").GetGuid();

        await using (var updateContext = CreateDbContext(tenantId))
        {
            var clientEntity = await updateContext.Clients.SingleAsync(entity => entity.Id == clientId);
            clientEntity.Name = "Renamed live client";
            clientEntity.IsDeleted = true;
            clientEntity.DeletedOn = DateTimeOffset.UtcNow;

            var firstProduct = await updateContext.Products.SingleAsync(entity => entity.Id == firstProductId);
            firstProduct.Code = "LIVE-CHANGED-01";
            firstProduct.Name = "Changed live product";
            firstProduct.IsDeleted = true;
            firstProduct.DeletedOn = DateTimeOffset.UtcNow;

            await updateContext.SaveChangesAsync();
        }

        using var response = await client.GetAsync($"/api/example/invoices/{invoiceId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var lines = payload.GetProperty("lines").EnumerateArray().ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(payload.GetProperty("id").GetGuid(), Is.EqualTo(invoiceId));
            Assert.That(payload.GetProperty("invoiceNumber").GetString(), Is.EqualTo(invoiceNumber));
            Assert.That(DateTimeOffset.Parse(payload.GetProperty("issuedAt").GetString()!).ToUniversalTime(),
                Is.EqualTo(issuedAt));
            Assert.That(payload.GetProperty("clientId").GetGuid(), Is.EqualTo(clientId));
            Assert.That(payload.GetProperty("clientName").GetString(), Is.EqualTo(originalClientName));
            Assert.That(lines, Has.Length.EqualTo(2));
            Assert.That(lines[0].GetProperty("lineNumber").GetInt32(), Is.EqualTo(1));
            Assert.That(lines[0].GetProperty("productId").GetGuid(), Is.EqualTo(firstProductId));
            Assert.That(lines[0].GetProperty("productCode").GetString(), Is.EqualTo("HIST-001"));
            Assert.That(lines[0].GetProperty("productName").GetString(), Is.EqualTo("Historical product one"));
            Assert.That(lines[0].GetProperty("quantity").GetInt64(), Is.EqualTo(2L));
            Assert.That(lines[0].GetProperty("unitPrice").GetDecimal(), Is.EqualTo(15.50m));
            Assert.That(lines[1].GetProperty("lineNumber").GetInt32(), Is.EqualTo(2));
            Assert.That(lines[1].GetProperty("productId").GetGuid(), Is.EqualTo(secondProductId));
            Assert.That(lines[1].GetProperty("productCode").GetString(), Is.EqualTo("HIST-002"));
            Assert.That(lines[1].GetProperty("productName").GetString(), Is.EqualTo("Historical product two"));
            Assert.That(lines[1].GetProperty("quantity").GetInt64(), Is.EqualTo(3L));
            Assert.That(lines[1].GetProperty("unitPrice").GetDecimal(), Is.EqualTo(8.25m));
            Assert.That(payload.TryGetProperty("tenantId", out _), Is.False);
            Assert.That(lines.All(line => !line.TryGetProperty("tenantId", out _)), Is.True);
        });
    }

    [Test]
    public async Task GetInvoiceById_ReturnsNotFoundForUnknownAndOtherTenantIds()
    {
        var tenantId = Guid.NewGuid();
        var own = await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(null, "SALE-OWN", "Álvaro Núñez", DateTimeOffset.UtcNow));
        var foreign = await SeedInvoicesAsync(
            Guid.NewGuid(),
            new InvoiceSeed(null, "SALE-FOREIGN", "Foreign client", DateTimeOffset.UtcNow));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var unknownResponse = await client.GetAsync($"/api/example/invoices/{Guid.NewGuid()}");
        using var foreignResponse = await client.GetAsync(
            $"/api/example/invoices/{foreign.Invoices.Single().Id}");
        using var ownResponse = await client.GetAsync(
            $"/api/example/invoices/{own.Invoices.Single().Id}");

        Assert.Multiple(() =>
        {
            Assert.That(unknownResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(foreignResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(ownResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });
    }

    [Test]
    public async Task GetInvoices_RejectsDateFiltersWithoutAnExplicitOffset()
    {
        var tenantId = Guid.NewGuid();
        await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(null, "SALE-DATE", "Álvaro Núñez", DateTimeOffset.UtcNow));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var response = await client.GetAsync(
            "/api/example/invoices?issuedFrom=2026-07-05T10%3A00%3A00");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetInvoices_RejectsIssuedFromLaterThanIssuedToAfterUtcNormalization()
    {
        var tenantId = Guid.NewGuid();
        await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(null, "SALE-RANGE", "Álvaro Núñez", DateTimeOffset.UtcNow));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        var query =
            $"issuedFrom={Uri.EscapeDataString("2026-07-05T12:00:00+02:00")}" +
            $"&issuedTo={Uri.EscapeDataString("2026-07-05T09:59:59Z")}";
        using var response = await client.GetAsync($"/api/example/invoices?{query}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetInvoices_RejectsUnknownQueryParametersAndUnsupportedSortFields()
    {
        var tenantId = Guid.NewGuid();
        await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(null, "SALE-QUERY", "Álvaro Núñez", DateTimeOffset.UtcNow));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var unknownParameterResponse = await client.GetAsync(
            "/api/example/invoices?tenantId=" + Guid.NewGuid());
        using var unsupportedSortResponse = await client.GetAsync(
            "/api/example/invoices?sortBy=tenantId&sortDirection=desc");
        using var invalidDirectionResponse = await client.GetAsync(
            "/api/example/invoices?sortBy=issuedAt&sortDirection=sideways");

        Assert.Multiple(() =>
        {
            Assert.That(unknownParameterResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(unsupportedSortResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(invalidDirectionResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        });
    }

    [Test]
    public async Task GetInvoices_RequiresAuthenticatedUserAndReadyAccount()
    {
        var tenantId = Guid.NewGuid();
        await SeedInvoicesAsync(
            tenantId,
            new InvoiceSeed(null, "SALE-SECURITY", "Álvaro Núñez", DateTimeOffset.UtcNow));

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var anonymousClient = factory.CreateClient();
        using var anonymousResponse = await anonymousClient.GetAsync("/api/example/invoices");

        using var notReadyClient = CreateAuthenticatedClient(factory, tenantId, accountReady: false);
        using var notReadyResponse = await notReadyClient.GetAsync("/api/example/invoices");

        Assert.Multiple(() =>
        {
            Assert.That(anonymousResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(notReadyResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        });
    }

    [Test]
    public async Task PostInvoice_WithValidHeaderAndLines_CreatesInvoiceAndPersistsCompleteAggregate()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var firstProductId = Guid.NewGuid();
        var secondProductId = Guid.NewGuid();

        const string clientName = "I18-015 Customer";
        const string invoiceNumber = "SALE-I18-015-001";
        const string firstProductCode = "I18-015-P01";
        const string firstProductName = "I18-015 Product One";
        const string secondProductCode = "I18-015-P02";
        const string secondProductName = "I18-015 Product Two";

        var issuedAt = DateTimeOffset.UtcNow.AddMinutes(-5);
        issuedAt = issuedAt.AddTicks(-(issuedAt.Ticks % TimeSpan.TicksPerSecond));

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = clientName
            });
            seedContext.Products.AddRange(
                new Product
                {
                    Id = firstProductId,
                    TenantId = tenantId,
                    Code = firstProductCode,
                    Name = firstProductName
                },
                new Product
                {
                    Id = secondProductId,
                    TenantId = tenantId,
                    Code = secondProductCode,
                    Name = secondProductName
                });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);

        using var response = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId,
                invoiceNumber,
                issuedAt,
                lines = new[]
                {
                    new
                    {
                        lineNumber = 1,
                        productId = firstProductId,
                        quantity = 2L,
                        unitPrice = 15.50m
                    },
                    new
                    {
                        lineNumber = 2,
                        productId = secondProductId,
                        quantity = 3L,
                        unitPrice = 8.25m
                    }
                }
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(response.Headers.Location, Is.Not.Null);

        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var invoiceId = payload.GetProperty("id").GetGuid();
        var responseLines = payload.GetProperty("lines")
            .EnumerateArray()
            .OrderBy(line => line.GetProperty("lineNumber").GetInt32())
            .ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(invoiceId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(
                response.Headers.Location!.ToString(),
                Does.EndWith($"/api/example/invoices/{invoiceId}"));
            Assert.That(payload.GetProperty("invoiceNumber").GetString(), Is.EqualTo(invoiceNumber));
            Assert.That(payload.GetProperty("issuedAt").GetDateTimeOffset(), Is.EqualTo(issuedAt));
            Assert.That(payload.GetProperty("clientId").GetGuid(), Is.EqualTo(clientId));
            Assert.That(payload.GetProperty("clientName").GetString(), Is.EqualTo(clientName));
            Assert.That(responseLines, Has.Length.EqualTo(2));

            Assert.That(responseLines[0].GetProperty("id").GetGuid(), Is.Not.EqualTo(Guid.Empty));
            Assert.That(responseLines[0].GetProperty("lineNumber").GetInt32(), Is.EqualTo(1));
            Assert.That(responseLines[0].GetProperty("productId").GetGuid(), Is.EqualTo(firstProductId));
            Assert.That(responseLines[0].GetProperty("productCode").GetString(), Is.EqualTo(firstProductCode));
            Assert.That(responseLines[0].GetProperty("productName").GetString(), Is.EqualTo(firstProductName));
            Assert.That(responseLines[0].GetProperty("quantity").GetInt64(), Is.EqualTo(2L));
            Assert.That(responseLines[0].GetProperty("unitPrice").GetDecimal(), Is.EqualTo(15.50m));

            Assert.That(responseLines[1].GetProperty("id").GetGuid(), Is.Not.EqualTo(Guid.Empty));
            Assert.That(responseLines[1].GetProperty("lineNumber").GetInt32(), Is.EqualTo(2));
            Assert.That(responseLines[1].GetProperty("productId").GetGuid(), Is.EqualTo(secondProductId));
            Assert.That(responseLines[1].GetProperty("productCode").GetString(), Is.EqualTo(secondProductCode));
            Assert.That(responseLines[1].GetProperty("productName").GetString(), Is.EqualTo(secondProductName));
            Assert.That(responseLines[1].GetProperty("quantity").GetInt64(), Is.EqualTo(3L));
            Assert.That(responseLines[1].GetProperty("unitPrice").GetDecimal(), Is.EqualTo(8.25m));

            Assert.That(payload.TryGetProperty("tenantId", out _), Is.False);
            Assert.That(responseLines.All(line => !line.TryGetProperty("tenantId", out _)), Is.True);
        });

        await using var verificationContext = CreateDbContext(tenantId);
        var persistedInvoice = await verificationContext.Invoices
            .Include(invoice => invoice.Lines)
            .SingleAsync(invoice => invoice.Id == invoiceId);
        var persistedLines = persistedInvoice.Lines
            .OrderBy(line => line.LineNumber)
            .ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(persistedInvoice.TenantId, Is.EqualTo(tenantId));
            Assert.That(persistedInvoice.ClientId, Is.EqualTo(clientId));
            Assert.That(persistedInvoice.InvoiceNumber, Is.EqualTo(invoiceNumber));
            Assert.That(persistedInvoice.IssuedAt, Is.EqualTo(issuedAt));
            Assert.That(persistedInvoice.ClientName, Is.EqualTo(clientName));
            Assert.That(persistedLines, Has.Length.EqualTo(2));
            Assert.That(
                persistedLines.Select(line => line.Id),
                Is.EqualTo(responseLines.Select(line => line.GetProperty("id").GetGuid())));
            Assert.That(persistedLines.All(line => line.TenantId == tenantId), Is.True);
            Assert.That(persistedLines.All(line => line.InvoiceId == invoiceId), Is.True);

            Assert.That(persistedLines[0].ProductId, Is.EqualTo(firstProductId));
            Assert.That(persistedLines[0].ProductCode, Is.EqualTo(firstProductCode));
            Assert.That(persistedLines[0].ProductName, Is.EqualTo(firstProductName));
            Assert.That(persistedLines[0].Quantity, Is.EqualTo(2L));
            Assert.That(persistedLines[0].UnitPrice, Is.EqualTo(15.50m));

            Assert.That(persistedLines[1].ProductId, Is.EqualTo(secondProductId));
            Assert.That(persistedLines[1].ProductCode, Is.EqualTo(secondProductCode));
            Assert.That(persistedLines[1].ProductName, Is.EqualTo(secondProductName));
            Assert.That(persistedLines[1].Quantity, Is.EqualTo(3L));
            Assert.That(persistedLines[1].UnitPrice, Is.EqualTo(8.25m));
        });
    }

    [Test]
    public async Task PostInvoice_I18_021_PreservesMasterDataSnapshotsAfterClientAndProductChanges()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var invoiceNumber = $"SALE-I18-021-{Guid.NewGuid():N}";
        const string originalClientName = "I18-021 Original Customer";
        const string updatedClientName = "I18-021 Updated Customer";
        const string originalProductCode = "I18-021-P01";
        const string updatedProductCode = "I18-021-P99";
        const string originalProductName = "I18-021 Original Product";
        const string updatedProductName = "I18-021 Updated Product";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = originalClientName
            });
            seedContext.Products.Add(new Product
            {
                Id = productId,
                TenantId = tenantId,
                Code = originalProductCode,
                Name = originalProductName
            });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var createResponse = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId,
                invoiceNumber,
                issuedAt = DateTimeOffset.UtcNow,
                lines = new[]
                {
                    new
                    {
                        lineNumber = 1,
                        productId,
                        quantity = 4L,
                        unitPrice = 19.75m
                    }
                }
            });

        Assert.That(createResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var createdPayload = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var invoiceId = createdPayload.GetProperty("id").GetGuid();

        await using (var updateContext = CreateDbContext(tenantId))
        {
            var persistedClient = await updateContext.Clients.SingleAsync(entity => entity.Id == clientId);
            var persistedProduct = await updateContext.Products.SingleAsync(entity => entity.Id == productId);
            persistedClient.Name = updatedClientName;
            persistedProduct.Code = updatedProductCode;
            persistedProduct.Name = updatedProductName;
            await updateContext.SaveChangesAsync();
        }

        using var getResponse = await client.GetAsync($"/api/example/invoices/{invoiceId}");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var invoicePayload = await getResponse.Content.ReadFromJsonAsync<JsonElement>();
        var line = invoicePayload.GetProperty("lines").EnumerateArray().Single();

        Assert.Multiple(() =>
        {
            Assert.That(invoicePayload.GetProperty("id").GetGuid(), Is.EqualTo(invoiceId));
            Assert.That(invoicePayload.GetProperty("clientId").GetGuid(), Is.EqualTo(clientId));
            Assert.That(invoicePayload.GetProperty("clientName").GetString(), Is.EqualTo(originalClientName));
            Assert.That(invoicePayload.GetProperty("invoiceNumber").GetString(), Is.EqualTo(invoiceNumber));
            Assert.That(line.GetProperty("productId").GetGuid(), Is.EqualTo(productId));
            Assert.That(line.GetProperty("productCode").GetString(), Is.EqualTo(originalProductCode));
            Assert.That(line.GetProperty("productName").GetString(), Is.EqualTo(originalProductName));
            Assert.That(line.GetProperty("quantity").GetInt64(), Is.EqualTo(4L));
            Assert.That(line.GetProperty("unitPrice").GetDecimal(), Is.EqualTo(19.75m));
        });

        await using var verificationContext = CreateDbContext(tenantId);
        var updatedClient = await verificationContext.Clients.SingleAsync(entity => entity.Id == clientId);
        var updatedProduct = await verificationContext.Products.SingleAsync(entity => entity.Id == productId);
        Assert.Multiple(() =>
        {
            Assert.That(updatedClient.Name, Is.EqualTo(updatedClientName));
            Assert.That(updatedProduct.Code, Is.EqualTo(updatedProductCode));
            Assert.That(updatedProduct.Name, Is.EqualTo(updatedProductName));
        });
    }

    [Test]
    public async Task PostInvoice_I18_020_WhenLineInsertFails_ReturnsSanitizedProblemAndDoesNotPersistAggregate()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var blockedQuantity = Convert.ToInt32(Guid.NewGuid().ToString("N")[..7], 16) + 1;
        var invoiceNumber = $"SALE-I18-020-{Guid.NewGuid():N}";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = "I18-020 Customer"
            });
            seedContext.Products.Add(new Product
            {
                Id = productId,
                TenantId = tenantId,
                Code = $"I18-020-{Guid.NewGuid():N}"[..13],
                Name = "I18-020 Product"
            });
            await seedContext.SaveChangesAsync();
        }

        await using var constraintContext = CreateDbContext(tenantId);
        var failureConstraint = await DocumentLinePersistenceFailureConstraint.AddAsync(
            constraintContext,
            ProviderName,
            "InvoiceLines",
            blockedQuantity);

        try
        {
            await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
            using var client = CreateAuthenticatedClient(factory, tenantId);
            using var response = await client.PostAsJsonAsync(
                "/api/example/invoices",
                new
                {
                    clientId,
                    invoiceNumber,
                    issuedAt = DateTimeOffset.UtcNow,
                    lines = new[]
                    {
                        new
                        {
                            lineNumber = 1,
                            productId,
                            quantity = blockedQuantity,
                            unitPrice = 10m
                        }
                    }
                });

            var responseBody = await response.Content.ReadAsStringAsync();

            await using var verificationContext = CreateDbContext(tenantId);
            var persistedInvoiceCount = await verificationContext.Invoices
                .CountAsync(invoice =>
                    invoice.TenantId == tenantId &&
                    invoice.InvoiceNumber == invoiceNumber);
            var persistedLineCount = await verificationContext.InvoiceLines
                .CountAsync(line =>
                    line.TenantId == tenantId &&
                    line.ProductId == productId);

            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
                Assert.That(response.Content.Headers.ContentType?.MediaType,
                    Is.EqualTo("application/problem+json"));
                Assert.That(responseBody, Does.Not.Contain(failureConstraint.Name),
                    "The database constraint name must not leak in the HTTP response.");
                Assert.That(persistedInvoiceCount, Is.Zero,
                    "The invoice header must be rolled back when line persistence fails.");
                Assert.That(persistedLineCount, Is.Zero,
                    "No invoice line may remain persisted after the aggregate failure.");
            });
        }
        finally
        {
            await DocumentLinePersistenceFailureConstraint.DropAsync(
                constraintContext,
                failureConstraint);
        }
    }

    [Test]
    public async Task PostInvoice_I18_024_WithForeignTenantClientReference_ReturnsNotFoundAndDoesNotPersistInvoiceOrLines()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var foreignClientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        const string invoiceNumber = "SALE-I18-024-FOREIGN-CLIENT";

        await using (var tenantAContext = CreateDbContext(tenantA))
        {
            tenantAContext.Products.Add(new Product
            {
                Id = productId,
                TenantId = tenantA,
                Code = "I18-024-P01",
                Name = "I18-024 Product"
            });
            await tenantAContext.SaveChangesAsync();
        }

        await using (var tenantBContext = CreateDbContext(tenantB))
        {
            tenantBContext.Clients.Add(new Client
            {
                Id = foreignClientId,
                TenantId = tenantB,
                Name = "I18-024 Foreign Tenant Client"
            });
            await tenantBContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantA);
        using var client = CreateAuthenticatedClient(factory, tenantA);
        using var response = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId = foreignClientId,
                invoiceNumber,
                issuedAt = DateTimeOffset.UtcNow,
                lines = new[]
                {
                    new
                    {
                        lineNumber = 1,
                        productId,
                        quantity = 2L,
                        unitPrice = 10.00m
                    }
                }
            });

        await using var tenantAVerificationContext = CreateDbContext(tenantA);
        await using var tenantBVerificationContext = CreateDbContext(tenantB);
        var persistedInvoiceCount = await tenantAVerificationContext.Invoices
            .CountAsync(invoice => invoice.TenantId == tenantA);
        var persistedLineCount = await tenantAVerificationContext.InvoiceLines
            .CountAsync(line => line.TenantId == tenantA);
        var foreignClient = await tenantBVerificationContext.Clients
            .SingleOrDefaultAsync(entity => entity.Id == foreignClientId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound),
                "A Client owned by another tenant must be hidden from the authenticated tenant.");
            Assert.That(persistedInvoiceCount, Is.Zero,
                "A foreign-tenant Client reference must not persist an Invoice header.");
            Assert.That(persistedLineCount, Is.Zero,
                "A foreign-tenant Client reference must not persist any InvoiceLine.");
            Assert.That(foreignClient, Is.Not.Null,
                "The foreign Client must remain present in its owning tenant.");
            Assert.That(foreignClient!.TenantId, Is.EqualTo(tenantB));
        });
    }


    [Test]
    public async Task PostInvoice_I18_034_WithForeignTenantProductReference_ReturnsNotFoundAndDoesNotPersistInvoiceOrLines()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var foreignProductId = Guid.NewGuid();
        const string invoiceNumber = "SALE-I18-034-FOREIGN-PRODUCT";

        await using (var tenantAContext = CreateDbContext(tenantA))
        {
            tenantAContext.Clients.Add(new Client { Id = clientId, TenantId = tenantA, Name = "I18-034 Customer" });
            await tenantAContext.SaveChangesAsync();
        }
        await using (var tenantBContext = CreateDbContext(tenantB))
        {
            tenantBContext.Products.Add(new Product
            {
                Id = foreignProductId, TenantId = tenantB, Code = "I18-034-FOREIGN", Name = "Foreign tenant product"
            });
            await tenantBContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantA);
        using var client = CreateAuthenticatedClient(factory, tenantA);
        using var response = await client.PostAsJsonAsync("/api/example/invoices", new
        {
            clientId, invoiceNumber, issuedAt = DateTimeOffset.UtcNow,
            lines = new[] { new { lineNumber = 1, productId = foreignProductId, quantity = 2L, unitPrice = 10.00m } }
        });

        await using var tenantAContextAfter = CreateDbContext(tenantA);
        await using var tenantBContextAfter = CreateDbContext(tenantB);
        var invoiceCount = await tenantAContextAfter.Invoices.CountAsync(x => x.TenantId == tenantA);
        var lineCount = await tenantAContextAfter.InvoiceLines.CountAsync(x => x.TenantId == tenantA);
        var foreignProduct = await tenantBContextAfter.Products.SingleAsync(x => x.Id == foreignProductId);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(invoiceCount, Is.Zero);
            Assert.That(lineCount, Is.Zero);
            Assert.That(foreignProduct.TenantId, Is.EqualTo(tenantB));
            Assert.That(foreignProduct.IsDeleted, Is.False);
            Assert.That(foreignProduct.Code, Is.EqualTo("I18-034-FOREIGN"));
            Assert.That(foreignProduct.Name, Is.EqualTo("Foreign tenant product"));
        });
    }



    [Test]
    public async Task PostInvoice_I18_025_WithDeletedClientReference_ReturnsNotFoundAndDoesNotPersistInvoiceOrLines()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        const string invoiceNumber = "SALE-I18-025-DELETED-CLIENT";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = "I18-025 Deleted Client",
                IsDeleted = true,
                DeletedOn = DateTimeOffset.UtcNow
            });
            seedContext.Products.Add(new Product
            {
                Id = productId,
                TenantId = tenantId,
                Code = "I18-025-CLIENT-P01",
                Name = "I18-025 Client Product"
            });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var response = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId,
                invoiceNumber,
                issuedAt = DateTimeOffset.UtcNow,
                lines = new[]
                {
                    new { lineNumber = 1, productId, quantity = 2L, unitPrice = 10.00m }
                }
            });

        await using var verificationContext = CreateDbContext(tenantId);
        var invoiceCount = await verificationContext.Invoices.CountAsync(entity => entity.TenantId == tenantId);
        var lineCount = await verificationContext.InvoiceLines.CountAsync(entity => entity.TenantId == tenantId);
        var persistedClient = await verificationContext.Clients
            .IgnoreQueryFilters()
            .SingleAsync(entity => entity.Id == clientId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound),
                "A deleted Client reference must be hidden in the same way as a nonexistent reference.");
            Assert.That(invoiceCount, Is.Zero, "A deleted Client reference must not persist an Invoice header.");
            Assert.That(lineCount, Is.Zero, "A deleted Client reference must not persist InvoiceLines.");
            Assert.That(persistedClient.IsDeleted, Is.True, "The Client deletion state must remain unchanged.");
        });
    }

    [Test]
    public async Task PostInvoice_I18_025_WithDeletedProductReference_ReturnsNotFoundAndDoesNotPersistInvoiceOrLines()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        const string invoiceNumber = "SALE-I18-025-DELETED-PRODUCT";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = "I18-025 Product Client"
            });
            seedContext.Products.Add(new Product
            {
                Id = productId,
                TenantId = tenantId,
                Code = "I18-025-INVOICE-P01",
                Name = "I18-025 Deleted Invoice Product"
            });
            await seedContext.SaveChangesAsync();

            Product product = await seedContext.Products.SingleAsync(entity => entity.Id == productId);
            MarkProductAsDeletedForI18_025(seedContext, product);
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var response = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId,
                invoiceNumber,
                issuedAt = DateTimeOffset.UtcNow,
                lines = new[]
                {
                    new { lineNumber = 1, productId, quantity = 2L, unitPrice = 10.00m }
                }
            });

        await using var verificationContext = CreateDbContext(tenantId);
        var invoiceCount = await verificationContext.Invoices.CountAsync(entity => entity.TenantId == tenantId);
        var lineCount = await verificationContext.InvoiceLines.CountAsync(entity => entity.TenantId == tenantId);
        var persistedProduct = await verificationContext.Products
            .IgnoreQueryFilters(["SoftDeleteFilter"])
            .SingleAsync(entity => entity.Id == productId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound),
                "A deleted Product reference must be hidden in the same way as a nonexistent reference.");
            Assert.That(invoiceCount, Is.Zero, "A deleted Product reference must not persist an Invoice header.");
            Assert.That(lineCount, Is.Zero, "A deleted Product reference must not persist InvoiceLines.");
            Assert.That(IsProductDeletedForI18_025(verificationContext, persistedProduct), Is.True,
                "The Product deletion state must remain unchanged.");
        });
    }

    private static void MarkProductAsDeletedForI18_025(ExampleDbContext context, Product product)
    {
        var property = context.Model.FindEntityType(typeof(Product))?.FindProperty("IsDeleted");
        Assert.That(property, Is.Not.Null,
            "I18-025 runtime RED: Product must expose a mapped IsDeleted property; this is a contract assertion, not a compilation failure.");
        context.Entry(product).Property("IsDeleted").CurrentValue = true;
    }

    private static bool IsProductDeletedForI18_025(ExampleDbContext context, Product product)
    {
        var property = context.Model.FindEntityType(typeof(Product))?.FindProperty("IsDeleted");
        Assert.That(property, Is.Not.Null,
            "I18-025 requires Product.IsDeleted to be mapped in the EF model.");
        return (bool)context.Entry(product).Property("IsDeleted").CurrentValue!;
    }

    [TestCase("client")]
    [TestCase("product")]
    public async Task PostInvoice_I18_019_WithNonexistentClientOrProductReference_ReturnsNotFoundAndDoesNotPersistInvoiceOrLines(
        string invalidReference)
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var nonexistentReferenceId = Guid.NewGuid();
        const string invoiceNumber = "SALE-I18-019-NONEXISTENT-REFERENCE";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = "I18-019 Customer"
            });
            seedContext.Products.Add(new Product
            {
                Id = productId,
                TenantId = tenantId,
                Code = "I18-019-P01",
                Name = "I18-019 Product"
            });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);

        using var response = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId = invalidReference == "client" ? nonexistentReferenceId : clientId,
                invoiceNumber,
                issuedAt = DateTimeOffset.UtcNow,
                lines = new[]
                {
                    new
                    {
                        lineNumber = 1,
                        productId = invalidReference == "product" ? nonexistentReferenceId : productId,
                        quantity = 2L,
                        unitPrice = 10.00m
                    }
                }
            });

        await using var verificationContext = CreateDbContext(tenantId);
        var persistedInvoiceCount = await verificationContext.Invoices
            .CountAsync(invoice => invoice.TenantId == tenantId);
        var persistedLineCount = await verificationContext.InvoiceLines
            .CountAsync(line => line.TenantId == tenantId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(persistedInvoiceCount, Is.Zero,
                "An Invoice with a nonexistent Client or Product reference must not persist its header.");
            Assert.That(persistedLineCount, Is.Zero,
                "An Invoice with a nonexistent Client or Product reference must not persist any lines.");
        });
    }

    [Test]
    public async Task PostInvoice_WithZeroLineNumber_ReturnsBadRequestAndDoesNotPersistInvoiceOrLines()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        const string invoiceNumber = "SALE-I18-017-ZERO-LINE-NUMBER";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = "I18-017 Customer"
            });
            seedContext.Products.Add(new Product
            {
                Id = productId,
                TenantId = tenantId,
                Code = "I18-017-P01",
                Name = "I18-017 Product"
            });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);

        using var response = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId,
                invoiceNumber,
                issuedAt = DateTimeOffset.UtcNow,
                lines = new[]
                {
                    new
                    {
                        lineNumber = 0,
                        productId,
                        quantity = 2L,
                        unitPrice = 10.00m
                    }
                }
            });

        await using var verificationContext = CreateDbContext(tenantId);
        var persistedInvoiceCount = await verificationContext.Invoices
            .CountAsync(invoice => invoice.TenantId == tenantId);
        var persistedLineCount = await verificationContext.InvoiceLines
            .CountAsync(line => line.TenantId == tenantId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(
                response.Content.Headers.ContentType?.MediaType,
                Is.EqualTo("application/problem+json"));
            Assert.That(persistedInvoiceCount, Is.Zero,
                "An invoice with an invalid line number must not leave an Invoice header persisted.");
            Assert.That(persistedLineCount, Is.Zero,
                "An invoice with an invalid line number must not leave any InvoiceLine persisted.");
        });
    }

    [Test]
    public async Task PostInvoice_WithNoLines_ReturnsBadRequestAndDoesNotPersistInvoice()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        const string invoiceNumber = "SALE-I18-017-NO-LINES";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = "I18-017 Customer"
            });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);

        using var response = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId,
                invoiceNumber,
                issuedAt = DateTimeOffset.UtcNow,
                lines = Array.Empty<object>()
            });

        await using var verificationContext = CreateDbContext(tenantId);
        var persistedInvoiceCount = await verificationContext.Invoices
            .CountAsync(invoice => invoice.TenantId == tenantId);
        var persistedLineCount = await verificationContext.InvoiceLines
            .CountAsync(line => line.TenantId == tenantId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(
                response.Content.Headers.ContentType?.MediaType,
                Is.EqualTo("application/problem+json"));
            Assert.That(persistedInvoiceCount, Is.Zero,
                "An invoice without lines must not leave an Invoice header persisted.");
            Assert.That(persistedLineCount, Is.Zero,
                "An invoice without lines must not leave any InvoiceLine persisted.");
        });
    }

    [Test]
    public async Task PostInvoice_WithZeroQuantity_ReturnsBadRequestAndDoesNotPersistInvoiceOrLines()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        const string invoiceNumber = "SALE-I18-017-ZERO-QUANTITY";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = "I18-017 Customer"
            });
            seedContext.Products.Add(new Product
            {
                Id = productId,
                TenantId = tenantId,
                Code = "I18-017-P01",
                Name = "I18-017 Product"
            });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);

        using var response = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId,
                invoiceNumber,
                issuedAt = DateTimeOffset.UtcNow,
                lines = new[]
                {
                    new
                    {
                        lineNumber = 1,
                        productId,
                        quantity = 0L,
                        unitPrice = 10.00m
                    }
                }
            });

        await using var verificationContext = CreateDbContext(tenantId);
        var persistedInvoiceCount = await verificationContext.Invoices
            .CountAsync(invoice => invoice.TenantId == tenantId);
        var persistedLineCount = await verificationContext.InvoiceLines
            .CountAsync(line => line.TenantId == tenantId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(
                response.Content.Headers.ContentType?.MediaType,
                Is.EqualTo("application/problem+json"));
            Assert.That(persistedInvoiceCount, Is.Zero,
                "An invalid line must not leave an Invoice header persisted.");
            Assert.That(persistedLineCount, Is.Zero,
                "An invalid line must not leave any InvoiceLine persisted.");
        });
    }

    [Test]
    public async Task PostInvoice_WithFractionalQuantity_ReturnsBadRequestAndDoesNotPersistInvoiceOrLines()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        const string invoiceNumber = "SALE-I18-017-FRACTIONAL-QUANTITY";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = "I18-017 Customer"
            });
            seedContext.Products.Add(new Product
            {
                Id = productId,
                TenantId = tenantId,
                Code = "I18-017-P01",
                Name = "I18-017 Product"
            });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);

        using var response = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId,
                invoiceNumber,
                issuedAt = DateTimeOffset.UtcNow,
                lines = new[]
                {
                    new
                    {
                        lineNumber = 1,
                        productId,
                        quantity = 1.5m,
                        unitPrice = 10.00m
                    }
                }
            });

        await using var verificationContext = CreateDbContext(tenantId);
        var persistedInvoiceCount = await verificationContext.Invoices
            .CountAsync(invoice => invoice.TenantId == tenantId);
        var persistedLineCount = await verificationContext.InvoiceLines
            .CountAsync(line => line.TenantId == tenantId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(
                response.Content.Headers.ContentType?.MediaType,
                Is.EqualTo("application/problem+json"));
            Assert.That(persistedInvoiceCount, Is.Zero,
                "An invoice with a fractional line quantity must not leave an Invoice header persisted.");
            Assert.That(persistedLineCount, Is.Zero,
                "An invoice with a fractional line quantity must not leave any InvoiceLine persisted.");
        });
    }

    [Test]
    public async Task PostInvoice_I18_029_WithZeroUnitPrice_ReturnsBadRequestAndDoesNotPersistInvoiceOrLines()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        const string invoiceNumber = "SALE-I18-029-ZERO-UNIT-PRICE";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId,
                TenantId = tenantId,
                Name = "I18-029 Customer"
            });
            seedContext.Products.Add(new Product
            {
                Id = productId,
                TenantId = tenantId,
                Code = "I18-029-P01",
                Name = "I18-029 Product"
            });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);

        using var response = await client.PostAsJsonAsync(
            "/api/example/invoices",
            new
            {
                clientId,
                invoiceNumber,
                issuedAt = DateTimeOffset.UtcNow,
                lines = new[]
                {
                    new
                    {
                        lineNumber = 1,
                        productId,
                        quantity = 2L,
                        unitPrice = 0m
                    }
                }
            });

        using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        await using var verificationContext = CreateDbContext(tenantId);
        var persistedInvoiceCount = await verificationContext.Invoices
            .CountAsync(invoice => invoice.TenantId == tenantId);
        var persistedLineCount = await verificationContext.InvoiceLines
            .CountAsync(line => line.TenantId == tenantId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(
                response.Content.Headers.ContentType?.MediaType,
                Is.EqualTo("application/problem+json"));
            Assert.That(problem.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(400));
            Assert.That(problem.RootElement.GetProperty("type").GetString(), Is.Not.Null.And.Not.Empty);
            Assert.That(problem.RootElement.GetProperty("title").GetString(), Is.Not.Null.And.Not.Empty);
            Assert.That(persistedInvoiceCount, Is.Zero,
                "An invalid line must not leave an Invoice header persisted.");
            Assert.That(persistedLineCount, Is.Zero,
                "An invalid line must not leave any InvoiceLine persisted.");
        });
    }


    [TestCase("1.0")]
    [TestCase("1.5")]
    public async Task PostInvoice_WithDecimalJsonQuantity_ReturnsBadRequestAndDoesNotPersistHeaderOrLines(
        string quantityJson)
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var invoiceNumber = $"D16-QTY-HTTP-{Guid.NewGuid():N}";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId, TenantId = tenantId, Name = "D16 quantity contract customer"
            });
            seedContext.Products.Add(new Product
            {
                Id = productId, TenantId = tenantId, Code = $"D16-{Guid.NewGuid():N}"[..20],
                Name = "D16 quantity contract product"
            });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        var json = "{\"clientId\":\"" + clientId
            + "\",\"invoiceNumber\":\"" + invoiceNumber
            + "\",\"issuedAt\":\"" + DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)
            + "\",\"lines\":[{\"lineNumber\":1,\"productId\":\"" + productId
            + "\",\"quantity\":" + quantityJson + ",\"unitPrice\":10.00}]}";

        using var response = await client.PostAsync(
            "/api/example/invoices",
            new StringContent(json, Encoding.UTF8, "application/json"));

        await using var verificationContext = CreateDbContext(tenantId);
        var persistedInvoiceCount = await verificationContext.Invoices.CountAsync(
            invoice => invoice.TenantId == tenantId && invoice.InvoiceNumber == invoiceNumber);
        var persistedLineCount = await verificationContext.InvoiceLines.CountAsync(
            line => line.TenantId == tenantId);

        Assert.That(response.Content.Headers.ContentType?.MediaType,
            Is.EqualTo("application/problem+json"),
            "HTTP 400 validation errors must use the ProblemDetails media type.");

        using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var root = problem.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.ValueKind, Is.EqualTo(JsonValueKind.Object));
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)HttpStatusCode.BadRequest));
            Assert.That(root.GetProperty("type").GetString(), Is.Not.Null.And.Not.Empty);
            Assert.That(root.GetProperty("title").GetString(), Is.Not.Null.And.Not.Empty);
        });

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest),
                $"Invoice quantity {quantityJson} must be rejected.");
            Assert.That(persistedInvoiceCount, Is.Zero, "A rejected quantity must not persist the invoice header.");
            Assert.That(persistedLineCount, Is.Zero, "A rejected quantity must not persist invoice lines.");
        });
    }

    [Test]
    public async Task PostInvoice_I18_028_WithUnitPriceBeyondThreeDecimals_ReturnsBadRequestAndDoesNotPersistAggregate()
    {
        var tenantId = Guid.NewGuid(); var clientId = Guid.NewGuid(); var productId = Guid.NewGuid();
        var invoiceNumber = $"I18-028-{Guid.NewGuid():N}";
        await using (var seed = CreateDbContext(tenantId))
        {
            seed.Clients.Add(new Client { Id = clientId, TenantId = tenantId, Name = "I18-028 customer" });
            seed.Products.Add(new Product { Id = productId, TenantId = tenantId, Code = $"I28-{Guid.NewGuid():N}"[..12], Name = "I18-028 product" });
            await seed.SaveChangesAsync();
        }
        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        var json = "{\"clientId\":\"" + clientId + "\",\"invoiceNumber\":\"" + invoiceNumber
            + "\",\"issuedAt\":\"" + DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)
            + "\",\"lines\":[{\"lineNumber\":1,\"productId\":\"" + productId
            + "\",\"quantity\":1,\"unitPrice\":12.3456}]}";
        using var response = await client.PostAsync("/api/example/invoices", new StringContent(json, Encoding.UTF8, "application/json"));
        await using var verify = CreateDbContext(tenantId);
        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            Assert.Multiple(() =>
            {
                Assert.That(problem.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(400));
                Assert.That(problem.RootElement.GetProperty("type").GetString(), Is.Not.Null.And.Not.Empty);
                Assert.That(problem.RootElement.GetProperty("title").GetString(), Is.Not.Null.And.Not.Empty);
            });
        }
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(verify.Invoices.Count(x => x.TenantId == tenantId && x.InvoiceNumber == invoiceNumber), Is.Zero);
            Assert.That(verify.InvoiceLines.Count(x => x.TenantId == tenantId), Is.Zero);
        });
    }

    [TestCase("-1", "10.00", "Quantity")]
    [TestCase("1", "-1.00", "UnitPrice")]
    public async Task PostInvoice_I18_029_WithNegativeQuantityOrUnitPrice_ReturnsBadRequestAndDoesNotPersistAggregate(
        string quantityJson, string unitPriceJson, string field)
    {
        var tenantId = Guid.NewGuid(); var clientId = Guid.NewGuid(); var productId = Guid.NewGuid();
        var invoiceNumber = $"I18-029-{Guid.NewGuid():N}";
        await using (var seed = CreateDbContext(tenantId))
        {
            seed.Clients.Add(new Client { Id = clientId, TenantId = tenantId, Name = "I18-029 customer" });
            seed.Products.Add(new Product { Id = productId, TenantId = tenantId, Code = $"I29-{Guid.NewGuid():N}"[..12], Name = "I18-029 product" });
            await seed.SaveChangesAsync();
        }
        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        var json = "{\"clientId\":\"" + clientId + "\",\"invoiceNumber\":\"" + invoiceNumber
            + "\",\"issuedAt\":\"" + DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)
            + "\",\"lines\":[{\"lineNumber\":1,\"productId\":\"" + productId
            + "\",\"quantity\":" + quantityJson + ",\"unitPrice\":" + unitPriceJson + "}]}";
        using var response = await client.PostAsync("/api/example/invoices", new StringContent(json, Encoding.UTF8, "application/json"));
        using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        await using var verify = CreateDbContext(tenantId);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), field);
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(problem.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(400));
            Assert.That(problem.RootElement.GetProperty("type").GetString(), Is.Not.Null.And.Not.Empty);
            Assert.That(problem.RootElement.GetProperty("title").GetString(), Is.Not.Null.And.Not.Empty);
            Assert.That(verify.Invoices.Count(x => x.TenantId == tenantId && x.InvoiceNumber == invoiceNumber), Is.Zero);
            Assert.That(verify.InvoiceLines.Count(x => x.TenantId == tenantId), Is.Zero);
        });
    }

    [Test]
    public async Task PostInvoice_I18_029_WithUnitPriceBeyondPrecision_ReturnsBadRequestAndDoesNotPersistAggregate()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var invoiceNumber = $"I18-029-PRECISION-{Guid.NewGuid():N}";

        await using (var seedContext = CreateDbContext(tenantId))
        {
            seedContext.Clients.Add(new Client
            {
                Id = clientId, TenantId = tenantId, Name = "I18-029 precision customer"
            });
            seedContext.Products.Add(new Product
            {
                Id = productId, TenantId = tenantId, Code = $"I29P-{Guid.NewGuid():N}"[..12],
                Name = "I18-029 precision product"
            });
            await seedContext.SaveChangesAsync();
        }

        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        var json = "{\"clientId\":\"" + clientId
            + "\",\"invoiceNumber\":\"" + invoiceNumber
            + "\",\"issuedAt\":\"" + DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)
            + "\",\"lines\":[{\"lineNumber\":1,\"productId\":\"" + productId
            + "\",\"quantity\":1,\"unitPrice\":1000000000000000.000}]}";

        using var response = await client.PostAsync(
            "/api/example/invoices",
            new StringContent(json, Encoding.UTF8, "application/json"));
        using var problem = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        await using var verificationContext = CreateDbContext(tenantId);
        var invoiceCount = await verificationContext.Invoices.CountAsync(
            invoice => invoice.TenantId == tenantId && invoice.InvoiceNumber == invoiceNumber);
        var lineCount = await verificationContext.InvoiceLines.CountAsync(line => line.TenantId == tenantId);

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest),
                "A UnitPrice with 19 total digits must be rejected by the HTTP boundary.");
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(problem.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(400));
            Assert.That(problem.RootElement.GetProperty("type").GetString(), Is.Not.Null.And.Not.Empty);
            Assert.That(problem.RootElement.GetProperty("title").GetString(), Is.Not.Null.And.Not.Empty);
            Assert.That(invoiceCount, Is.Zero, "An out-of-precision price must not persist the Invoice header.");
            Assert.That(lineCount, Is.Zero, "An out-of-precision price must not persist any InvoiceLine.");
        });
    }

    [TestCase("9876.543")]
    [TestCase("999999999999999.999")]
    public async Task PostInvoice_I18_027_WithMaximumUnitPrice_PreservesExactValueOnPostAndGet(string unitPriceText)
    {
        var unitPrice = decimal.Parse(unitPriceText, CultureInfo.InvariantCulture);
        var tenantId = Guid.NewGuid(); var clientId = Guid.NewGuid(); var productId = Guid.NewGuid();
        var invoiceNumber = $"I18-027-MAX-{Guid.NewGuid():N}";
        await using (var seed = CreateDbContext(tenantId))
        {
            seed.Clients.Add(new Client { Id = clientId, TenantId = tenantId, Name = "I18-027 customer" });
            seed.Products.Add(new Product { Id = productId, TenantId = tenantId, Code = $"I27-{Guid.NewGuid():N}"[..12], Name = "I18-027 product" });
            await seed.SaveChangesAsync();
        }
        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var post = await client.PostAsJsonAsync("/api/example/invoices", new
        {
            clientId, invoiceNumber, issuedAt = DateTimeOffset.UtcNow,
            lines = new[] { new { lineNumber = 1, productId, quantity = 1L, unitPrice } }
        });
        Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await post.Content.ReadFromJsonAsync<JsonElement>(); var id = created.GetProperty("id").GetGuid();
        using var get = await client.GetAsync($"/api/example/invoices/{id}");
        Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payload = await get.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(payload.GetProperty("lines")[0].GetProperty("unitPrice").GetDecimal(), Is.EqualTo(unitPrice));
        await using var verify = CreateDbContext(tenantId);
        var persisted = await verify.InvoiceLines.SingleAsync(x => x.InvoiceId == id);
        Assert.That(persisted.UnitPrice, Is.EqualTo(unitPrice));
    }

    [Test]
    public async Task PostInvoice_I18_031_WithDuplicateLineNumber_ReturnsConflictAndRollsBackAggregate()
    {
        var tenantId = Guid.NewGuid(); var clientId = Guid.NewGuid(); var productId = Guid.NewGuid();
        var invoiceNumber = $"I18-031-DUP-{Guid.NewGuid():N}";
        await using (var seed = CreateDbContext(tenantId))
        {
            seed.Clients.Add(new Client { Id = clientId, TenantId = tenantId, Name = "I18-031 customer" });
            seed.Products.Add(new Product { Id = productId, TenantId = tenantId, Code = $"I31-{Guid.NewGuid():N}"[..12], Name = "I18-031 product" });
            await seed.SaveChangesAsync();
        }
        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var response = await client.PostAsJsonAsync("/api/example/invoices", new
        {
            clientId, invoiceNumber, issuedAt = DateTimeOffset.UtcNow,
            lines = new[]
            {
                new { lineNumber = 1, productId, quantity = 1L, unitPrice = 10m },
                new { lineNumber = 1, productId, quantity = 2L, unitPrice = 20m }
            }
        });
        await using var verify = CreateDbContext(tenantId);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(verify.Invoices.Count(x => x.TenantId == tenantId && x.InvoiceNumber == invoiceNumber), Is.Zero);
            Assert.That(verify.InvoiceLines.Count(x => x.TenantId == tenantId), Is.Zero);
        });
    }

    [Test]
    public async Task PostInvoice_I18_031_AllowsSameLineNumberInDifferentDocuments()
    {
        var tenantId = Guid.NewGuid(); var clientId = Guid.NewGuid(); var productId = Guid.NewGuid();
        await using (var seed = CreateDbContext(tenantId))
        {
            seed.Clients.Add(new Client { Id = clientId, TenantId = tenantId, Name = "I18-031 customer" });
            seed.Products.Add(new Product { Id = productId, TenantId = tenantId, Code = $"I31-{Guid.NewGuid():N}"[..12], Name = "I18-031 product" });
            await seed.SaveChangesAsync();
        }
        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        var firstNumber = $"I18-031-DOC-A-{Guid.NewGuid():N}";
        var secondNumber = $"I18-031-DOC-B-{Guid.NewGuid():N}";
        using var first = await client.PostAsJsonAsync("/api/example/invoices", new
        {
            clientId, invoiceNumber = firstNumber, issuedAt = DateTimeOffset.UtcNow,
            lines = new[] { new { lineNumber = 1, productId, quantity = 1L, unitPrice = 10m } }
        });
        using var second = await client.PostAsJsonAsync("/api/example/invoices", new
        {
            clientId, invoiceNumber = secondNumber, issuedAt = DateTimeOffset.UtcNow,
            lines = new[] { new { lineNumber = 1, productId, quantity = 2L, unitPrice = 20m } }
        });
        Assert.Multiple(() =>
        {
            Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        });
    }

    [Test]
    public async Task PostInvoice_I18_032_WithRepeatedProductId_PersistsIndependentLines()
    {
        var tenantId = Guid.NewGuid(); var clientId = Guid.NewGuid(); var productId = Guid.NewGuid();
        var invoiceNumber = $"I18-032-REPEATED-PRODUCT-{Guid.NewGuid():N}";
        await using (var seed = CreateDbContext(tenantId))
        {
            seed.Clients.Add(new Client { Id = clientId, TenantId = tenantId, Name = "I18-032 customer" });
            seed.Products.Add(new Product { Id = productId, TenantId = tenantId, Code = "I18-032-P01", Name = "Repeated product" });
            await seed.SaveChangesAsync();
        }
        await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
        using var client = CreateAuthenticatedClient(factory, tenantId);
        using var post = await client.PostAsJsonAsync("/api/example/invoices", new
        {
            clientId, invoiceNumber, issuedAt = DateTimeOffset.UtcNow,
            lines = new[]
            {
                new { lineNumber = 1, productId, quantity = 2L, unitPrice = 10.25m },
                new { lineNumber = 2, productId, quantity = 5L, unitPrice = 12.75m }
            }
        });
        Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await post.Content.ReadFromJsonAsync<JsonElement>(); var id = created.GetProperty("id").GetGuid();
        using var get = await client.GetAsync($"/api/example/invoices/{id}");
        Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payload = await get.Content.ReadFromJsonAsync<JsonElement>(); var lines = payload.GetProperty("lines").EnumerateArray().ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(lines, Has.Length.EqualTo(2));
            Assert.That(lines[0].GetProperty("productId").GetGuid(), Is.EqualTo(productId));
            Assert.That(lines[1].GetProperty("productId").GetGuid(), Is.EqualTo(productId));
            Assert.That(lines[0].GetProperty("lineNumber").GetInt32(), Is.EqualTo(1));
            Assert.That(lines[1].GetProperty("lineNumber").GetInt32(), Is.EqualTo(2));
            Assert.That(lines[0].GetProperty("quantity").GetInt64(), Is.EqualTo(2L));
            Assert.That(lines[1].GetProperty("quantity").GetInt64(), Is.EqualTo(5L));
            Assert.That(lines[0].GetProperty("unitPrice").GetDecimal(), Is.EqualTo(10.25m));
            Assert.That(lines[1].GetProperty("unitPrice").GetDecimal(), Is.EqualTo(12.75m));
            Assert.That(lines.All(x => x.GetProperty("productCode").GetString() == "I18-032-P01"), Is.True);
            Assert.That(lines.All(x => x.GetProperty("productName").GetString() == "Repeated product"), Is.True);
        });
    }

    [Test]
    public async Task PostInvoice_I18_037_WhenSecondLineFails_RollsBackWholeAggregate()
    {
        var tenantId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        const string originalClientName = "I18-037 customer";
        const string originalProductCode = "I18-037-EXISTING";
        const string originalProductName = "I18-037 existing product";
        var existingInvoiceId = Guid.NewGuid();
        var existingLineId = Guid.NewGuid();
        var existingInvoiceNumber = $"I18-037-PREEXISTING-{Guid.NewGuid():N}";
        var blockedQuantity = 1_000_000_000 + Convert.ToInt32(Guid.NewGuid().ToString("N")[..7], 16);
        var invoiceNumber = $"I18-037-FAILED-{Guid.NewGuid():N}";

        await using (var seed = CreateDbContext(tenantId))
        {
            var customer = new Client { Id = clientId, TenantId = tenantId, Name = originalClientName };
            var product = new Product
            {
                Id = productId, TenantId = tenantId, Code = originalProductCode, Name = originalProductName
            };
            var existingInvoice = new Invoice
            {
                Id = existingInvoiceId, TenantId = tenantId, ClientId = clientId,
                InvoiceNumber = existingInvoiceNumber, IssuedAt = DateTimeOffset.UtcNow.AddDays(-1),
                ClientName = originalClientName
            };
            var existingLine = new InvoiceLine
            {
                Id = existingLineId, TenantId = tenantId, InvoiceId = existingInvoiceId,
                LineNumber = 1, ProductId = productId, ProductCode = originalProductCode,
                ProductName = originalProductName, Quantity = 3L, UnitPrice = 12.34m
            };
            seed.AddRange(customer, product, existingInvoice, existingLine);
            await seed.SaveChangesAsync();
        }

        await using var constraintContext = CreateDbContext(tenantId);
        var constraint = await DocumentLinePersistenceFailureConstraint.AddAsync(
            constraintContext, ProviderName, "InvoiceLines", blockedQuantity);
        try
        {
            await using var factory = new InvoiceTestApplicationFactory(ConnectionString, ProviderName, tenantId);
            using var client = CreateAuthenticatedClient(factory, tenantId);
            using var response = await client.PostAsJsonAsync("/api/example/invoices", new
            {
                clientId, invoiceNumber, issuedAt = DateTimeOffset.UtcNow,
                lines = new[]
                {
                    new { lineNumber = 1, productId, quantity = 1L, unitPrice = 10m },
                    new { lineNumber = 2, productId, quantity = (long)blockedQuantity, unitPrice = 20m }
                }
            });
            var body = await response.Content.ReadAsStringAsync();
            using var problem = JsonDocument.Parse(body);
            await using var verify = CreateDbContext(tenantId);
            var failedInvoiceCount = await verify.Invoices.CountAsync(
                x => x.TenantId == tenantId && x.InvoiceNumber == invoiceNumber);
            var totalInvoiceCount = await verify.Invoices.CountAsync(x => x.TenantId == tenantId);
            var totalLineCount = await verify.InvoiceLines.CountAsync(x => x.TenantId == tenantId);
            var retainedInvoice = await verify.Invoices.AsNoTracking().SingleAsync(x => x.Id == existingInvoiceId);
            var retainedLine = await verify.InvoiceLines.AsNoTracking().SingleAsync(x => x.Id == existingLineId);
            var retainedClient = await verify.Clients.AsNoTracking().SingleAsync(x => x.Id == clientId);
            var retainedProduct = await verify.Products.AsNoTracking().SingleAsync(x => x.Id == productId);

            Assert.Multiple(() =>
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
                Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
                Assert.That(problem.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(500));
                Assert.That(problem.RootElement.GetProperty("type").GetString(), Is.Not.Null.And.Not.Empty);
                Assert.That(problem.RootElement.GetProperty("title").GetString(), Is.Not.Null.And.Not.Empty);
                Assert.That(body, Does.Not.Contain(constraint.Name));
                Assert.That(body, Does.Not.Contain("Exception").IgnoreCase);
                Assert.That(body, Does.Not.Contain("InvoiceLines").IgnoreCase);
                Assert.That(failedInvoiceCount, Is.Zero, "The failed Invoice header must be rolled back.");
                Assert.That(totalInvoiceCount, Is.EqualTo(1), "The pre-existing Invoice must remain persisted.");
                Assert.That(totalLineCount, Is.EqualTo(1), "The pre-existing InvoiceLine must remain persisted.");
                Assert.That(retainedInvoice.InvoiceNumber, Is.EqualTo(existingInvoiceNumber));
                Assert.That(retainedInvoice.ClientName, Is.EqualTo(originalClientName));
                Assert.That(retainedLine.InvoiceId, Is.EqualTo(existingInvoiceId));
                Assert.That(retainedLine.ProductId, Is.EqualTo(productId));
                Assert.That(retainedLine.ProductCode, Is.EqualTo(originalProductCode));
                Assert.That(retainedLine.ProductName, Is.EqualTo(originalProductName));
                Assert.That(retainedLine.Quantity, Is.EqualTo(3L));
                Assert.That(retainedLine.UnitPrice, Is.EqualTo(12.34m));
                Assert.That(retainedClient.Name, Is.EqualTo(originalClientName));
                Assert.That(retainedClient.IsDeleted, Is.False);
                Assert.That(retainedProduct.Code, Is.EqualTo(originalProductCode));
                Assert.That(retainedProduct.Name, Is.EqualTo(originalProductName));
                Assert.That(retainedProduct.IsDeleted, Is.False);
            });
        }
        finally
        {
            await DocumentLinePersistenceFailureConstraint.DropAsync(constraintContext, constraint);
        }
    }



    private async Task<SeededInvoices> SeedInvoicesAsync(Guid tenantId, params InvoiceSeed[] invoiceSeeds)
    {
        if (invoiceSeeds.Length == 0)
        {
            throw new ArgumentException("At least one invoice seed is required.", nameof(invoiceSeeds));
        }

        var clients = invoiceSeeds
            .Select(seed => seed.ClientName)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(
                name => name,
                name => new Client
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    Name = name
                },
                StringComparer.Ordinal);

        var products = new[]
        {
            new Product
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                Code = "HIST-001",
                Name = "Historical product one",
                Description = "Invoice endpoint test product one"
            },
            new Product
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                Code = "HIST-002",
                Name = "Historical product two",
                Description = "Invoice endpoint test product two"
            }
        };

        var invoices = new List<Invoice>();
        var lines = new List<InvoiceLine>();
        foreach (var seed in invoiceSeeds)
        {
            var invoice = new Invoice
            {
                Id = seed.Id ?? Guid.NewGuid(),
                TenantId = tenantId,
                ClientId = clients[seed.ClientName].Id,
                InvoiceNumber = seed.InvoiceNumber,
                IssuedAt = seed.IssuedAt,
                ClientName = seed.ClientName
            };
            invoices.Add(invoice);
            lines.AddRange(
            [
                new InvoiceLine
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    InvoiceId = invoice.Id,
                    LineNumber = 1,
                    ProductId = products[0].Id,
                    ProductCode = products[0].Code,
                    ProductName = products[0].Name,
                    Quantity = 2L,
                    UnitPrice = 15.50m
                },
                new InvoiceLine
                {
                    Id = Guid.NewGuid(),
                    TenantId = tenantId,
                    InvoiceId = invoice.Id,
                    LineNumber = 2,
                    ProductId = products[1].Id,
                    ProductCode = products[1].Code,
                    ProductName = products[1].Name,
                    Quantity = 3L,
                    UnitPrice = 20m
                }
            ]);
        }

        await using var context = CreateDbContext(tenantId);
        context.Clients.AddRange(clients.Values);
        context.Products.AddRange(products);
        context.Invoices.AddRange(invoices);
        context.InvoiceLines.AddRange(lines);
        await context.SaveChangesAsync();

        return new SeededInvoices(
            clients.ToDictionary(pair => pair.Key, pair => pair.Value.Id, StringComparer.Ordinal),
            products.Select(product => product.Id).ToArray(),
            invoices);
    }


    private static IComparable SortValue(Invoice invoice, string sortBy) => sortBy switch
    {
        "invoiceNumber" => invoice.InvoiceNumber,
        "issuedAt" => invoice.IssuedAt,
        "clientName" => invoice.ClientName,
        _ => throw new ArgumentOutOfRangeException(nameof(sortBy))
    };

    private static HttpClient CreateAuthenticatedClient(
        WebApplicationFactory<Program> factory,
        Guid tenantId,
        bool accountReady = true)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateAccessToken(tenantId, accountReady));
        return client;
    }

    private static string CreateAccessToken(Guid tenantId, bool accountReady)
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
            SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString()),
            new("tenant_id", tenantId.ToString())
        };
        if (accountReady)
        {
            claims.Add(new Claim("account_ready", "true"));
        }

        var token = new JwtSecurityToken(
            Issuer,
            Audience,
            claims,
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed record InvoiceSeed(
        Guid? Id,
        string InvoiceNumber,
        string ClientName,
        DateTimeOffset IssuedAt);

    private sealed record SeededInvoices(
        IReadOnlyDictionary<string, Guid> ClientIds,
        IReadOnlyList<Guid> ProductIds,
        IReadOnlyList<Invoice> Invoices);

    private sealed class InvoiceTestApplicationFactory(
        string connectionString,
        string providerName,
        Guid tenantId,
        DateTimeOffset? fixedUtcNow = null)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            var settings = new Dictionary<string, string?>
            {
                [$"{KukulcanDatabaseOptions.SectionKey}:Provider"] = providerName,
                [$"{KukulcanDatabaseOptions.SectionKey}:ConnectionString"] = connectionString,
                [$"{KukulcanDatabaseOptions.SectionKey}:Migration:AutoMigrateOnStartup"] = "false",
                [$"{KukulcanDatabaseOptions.SectionKey}:Migration:SeedDataOnStartup"] = "false",
                ["Kukulcan:Auth:DefaultTenantId"] = tenantId.ToString(),
                ["Kukulcan:Auth:Jwt:SigningKey"] = SigningKey,
                ["Kukulcan:Auth:Jwt:Issuer"] = Issuer,
                ["Kukulcan:Auth:Jwt:Audience"] = Audience
            };
            IConfiguration testConfiguration = new ConfigurationBuilder()
                .AddInMemoryCollection(settings)
                .Build();

            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddConfiguration(testConfiguration));
            builder.ConfigureServices(services =>
            {
                services.AddExampleDatabase(testConfiguration);
                if (fixedUtcNow is { } utcNow)
                {
                    services.RemoveAll<IClock>();
                    services.AddSingleton<IClock>(new FixedTestClock(utcNow));
                }
            });
        }
    }
}
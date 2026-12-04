using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using KUKULCAN.SharedKernel.Abstractions;
using KUKULCAN.SharedKernel.Database.Abstractions;
using KUKULCAN.SharedKernel.Example.Domain.Entities;
using KUKULCAN.SharedKernel.Example.Infrastructure.Persistence;
using KUKULCAN.SharedKernel.Example.WebApi.Pagination;
using KUKULCAN.SharedKernel.Example.WebApi.Persistence;
using Microsoft.EntityFrameworkCore;
using HttpResults = Microsoft.AspNetCore.Http.Results;

namespace KUKULCAN.SharedKernel.Example.WebApi.Invoices;

/// <summary>Provides route mappings for the invoice API.</summary>
public static class InvoiceEndpoints
{
    private const decimal MaximumUnitPrice = 999_999_999_999_999.999m;

    private static readonly HashSet<string> AllowedQueryParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "clientId",
        "clientName",
        "invoiceNumber",
        "issuedFrom",
        "issuedTo",
        "page",
        "pageSize",
        "sortBy",
        "sortDirection"
    };

    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "invoiceNumber",
        "issuedAt",
        "clientName"
    };

    /// <summary>Maps the invoice endpoints HTTP endpoints.</summary>
    /// <param name="endpoints">The route builder to extend.</param>
    /// <returns>The route builder, allowing additional endpoint mappings to be chained.</returns>
    public static IEndpointRouteBuilder MapInvoiceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/example/invoices", GetInvoicesAsync)
            .WithName("GetInvoices")
            .WithTags("Invoices")
            .Produces<InvoicePagedResponse<InvoiceListItemResponse>>(StatusCodes.Status200OK)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden);

        endpoints.MapGet("/api/example/invoices/{id}", GetInvoiceByIdAsync)
            .WithName("GetInvoiceById")
            .WithTags("Invoices")
            .Produces<InvoiceDetailsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapPost("/api/example/invoices", CreateInvoiceAsync)
            .WithName("CreateInvoice")
            .WithTags("Invoices")
            .Produces<InvoiceDetailsResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static async Task<IResult> CreateInvoiceAsync(
        InvoiceCreateRequest request,
        [Microsoft.AspNetCore.Mvc.FromServices] ExampleDbContext context,
        ITenantContext tenantContext,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (request.Lines is null || request.Lines.Count == 0)
        {
            return HttpResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(InvoiceCreateRequest.Lines)] = ["An invoice must contain at least one line."]
            });
        }

        if (request.Lines.Any(line =>
                line.Quantity <= 0))
        {
            return HttpResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(InvoiceLineCreateRequest.Quantity)] = ["Quantity must be a positive whole number."]
            });
        }

        if (request.Lines.Any(line => line.UnitPrice <= 0m))
        {
            return HttpResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(InvoiceLineCreateRequest.UnitPrice)] = ["UnitPrice must be greater than zero."]
            });
        }

        if (request.Lines.Any(line =>
                line.UnitPrice != decimal.Round(line.UnitPrice, 3) || line.UnitPrice > MaximumUnitPrice))
        {
            return HttpResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(InvoiceLineCreateRequest.UnitPrice)] =
                    ["UnitPrice must fit decimal(18,3) without rounding or truncation."]
            });
        }

        if (request.Lines.Any(line => line.LineNumber <= 0))
        {
            return HttpResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(InvoiceLineCreateRequest.LineNumber)] = ["LineNumber must be greater than zero."]
            });
        }

        if (!TryParseExplicitDateTimeOffset(request.IssuedAt, out DateTimeOffset parsedIssuedAt))
        {
            return HttpResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(InvoiceCreateRequest.IssuedAt)] = ["IssuedAt must be an ISO 8601 instant with an explicit UTC offset."]
            });
        }

        DateTimeOffset issuedAtUtc = parsedIssuedAt.ToUniversalTime();
        if (DateOnly.FromDateTime(issuedAtUtc.UtcDateTime)
            != DateOnly.FromDateTime(clock.UtcNow.UtcDateTime))
        {
            return HttpResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(InvoiceCreateRequest.IssuedAt)] = ["IssuedAt must belong to the current UTC calendar day."]
            });
        }

        if (tenantContext.TenantId == Guid.Empty)
        {
            return HttpResults.Forbid();
        }

        Client? client = await context.Clients
            .AsNoTracking()
            .SingleOrDefaultAsync(
                entity =>
                    entity.Id == request.ClientId
                    && entity.TenantId == tenantContext.TenantId
                    && !entity.IsDeleted,
                cancellationToken);

        if (client is null)
        {
            return HttpResults.NotFound();
        }

        Guid[] productIds = request.Lines
            .Select(line => line.ProductId)
            .Distinct()
            .ToArray();

        Dictionary<Guid, Product> products = await context.Products
            .AsNoTracking()
            .Where(product =>
                product.TenantId == tenantContext.TenantId
                && productIds.Contains(product.Id)
                && !product.IsDeleted)
            .ToDictionaryAsync(product => product.Id, cancellationToken);

        if (products.Count != productIds.Length)
        {
            return HttpResults.NotFound();
        }

        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            TenantId = tenantContext.TenantId,
            ClientId = client.Id,
            InvoiceNumber = request.InvoiceNumber,
            IssuedAt = issuedAtUtc,
            ClientName = client.Name
        };

        invoice.Lines = request.Lines
            .Select(line =>
            {
                Product product = products[line.ProductId];

                return new InvoiceLine
                {
                    Id = Guid.NewGuid(),
                    TenantId = invoice.TenantId,
                    InvoiceId = invoice.Id,
                    Invoice = invoice,
                    LineNumber = line.LineNumber,
                    ProductId = product.Id,
                    ProductCode = product.Code,
                    ProductName = product.Name,
                    Quantity = line.Quantity,
                    UnitPrice = line.UnitPrice
                };
            })
            .ToList();

        context.Invoices.Add(invoice);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            DocumentLineConstraintException.IsViolationOf(exception, "IX_InvoiceLines_TenantId_InvoiceId_LineNumber"))
        {
            return HttpResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Duplicate invoice line number.",
                detail: "Invoice line numbers must be unique within the invoice.");
        }

        InvoiceLineResponse[] lines =
        [
            .. invoice.Lines
                .OrderBy(line => line.LineNumber)
                .ThenBy(line => line.Id)
                .Select(line => new InvoiceLineResponse(
                    line.Id,
                    line.LineNumber,
                    line.ProductId,
                    line.ProductCode,
                    line.ProductName,
                    line.Quantity,
                    line.UnitPrice))
        ];

        var response = new InvoiceDetailsResponse(
            invoice.Id,
            invoice.InvoiceNumber,
            invoice.IssuedAt,
            invoice.ClientId,
            invoice.ClientName,
            lines);

        return HttpResults.Created(
            $"/api/example/invoices/{invoice.Id}",
            response);
    }

    private static async Task<IResult> GetInvoiceByIdAsync(string id,
        [Microsoft.AspNetCore.Mvc.FromServices] ExampleDbContext context, ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out Guid parsedId))
        {
            return HttpResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid route parameter",
                detail: "The identifier must be a valid GUID.");
        }

        if (tenantContext.TenantId == Guid.Empty)
        {
            return HttpResults.Forbid();
        }

        Invoice? invoice = await context.Invoices
            .AsNoTracking()
            .Include(entity => entity.Lines)
            .SingleOrDefaultAsync(
                entity => entity.Id == parsedId && entity.TenantId == tenantContext.TenantId,
                cancellationToken);

        if (invoice is null)
        {
            return HttpResults.NotFound();
        }

        InvoiceLineResponse[] lines =
        [
            .. invoice.Lines
                .OrderBy(line => line.LineNumber)
                .ThenBy(line => line.Id)
                .Select(line => new InvoiceLineResponse(
                    line.Id,
                    line.LineNumber,
                    line.ProductId,
                    line.ProductCode,
                    line.ProductName,
                    line.Quantity,
                    line.UnitPrice))
        ];

        return HttpResults.Ok(new InvoiceDetailsResponse(
            invoice.Id,
            invoice.InvoiceNumber,
            invoice.IssuedAt,
            invoice.ClientId,
            invoice.ClientName,
            lines));
    }

    private static async Task<IResult> GetInvoicesAsync(HttpRequest request, Guid? clientId, string? clientName,
        string? invoiceNumber, string? issuedFrom, string? issuedTo, string? sortBy,
        string? sortDirection, [Microsoft.AspNetCore.Mvc.FromServices] ExampleDbContext context,
        ITenantContext tenantContext, CancellationToken cancellationToken)
    {
        string[] unsupportedParameters = request.Query.Keys
            .Where(key => !AllowedQueryParameters.Contains(key))
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (unsupportedParameters.Length > 0)
        {
            return HttpResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["query"] = [$"Unsupported query parameter(s): {string.Join(", ", unsupportedParameters)}."]
            });
        }

        var validationErrors = PaginationQueryValidator.Validate(
            request, out int requestedPage, out int requestedPageSize);

        DateTimeOffset? issuedFromUtc = null;
        if (!string.IsNullOrWhiteSpace(issuedFrom))
        {
            if (!TryParseExplicitDateTimeOffset(issuedFrom, out DateTimeOffset parsedFrom))
            {
                validationErrors[nameof(issuedFrom)] = ["IssuedFrom must be an ISO 8601 instant with an explicit UTC offset."];
            }
            else
            {
                issuedFromUtc = parsedFrom.ToUniversalTime();
            }
        }

        DateTimeOffset? issuedToUtc = null;
        if (!string.IsNullOrWhiteSpace(issuedTo))
        {
            if (!TryParseExplicitDateTimeOffset(issuedTo, out DateTimeOffset parsedTo))
            {
                validationErrors[nameof(issuedTo)] = ["IssuedTo must be an ISO 8601 instant with an explicit UTC offset."];
            }
            else
            {
                issuedToUtc = parsedTo.ToUniversalTime();
            }
        }

        if (issuedFromUtc.HasValue && issuedToUtc.HasValue && issuedFromUtc > issuedToUtc)
        {
            validationErrors[nameof(issuedTo)] = ["IssuedTo must be greater than or equal to IssuedFrom after UTC normalization."];
        }

        string? normalizedSortBy = string.IsNullOrWhiteSpace(sortBy) ? null : sortBy.Trim();
        string? normalizedSortDirection = string.IsNullOrWhiteSpace(sortDirection)
            ? null
            : sortDirection.Trim().ToLowerInvariant();

        if (normalizedSortBy is not null && !AllowedSortFields.Contains(normalizedSortBy))
        {
            validationErrors[nameof(sortBy)] = ["SortBy must be one of: invoiceNumber, issuedAt, clientName."];
        }

        if (normalizedSortDirection is not null && normalizedSortDirection is not ("asc" or "desc"))
        {
            validationErrors[nameof(sortDirection)] = ["SortDirection must be either 'asc' or 'desc'."];
        }

        if (validationErrors.Count > 0)
        {
            return HttpResults.ValidationProblem(validationErrors);
        }

        if (tenantContext.TenantId == Guid.Empty)
        {
            return HttpResults.Forbid();
        }

        IQueryable<Invoice> invoicesQuery = context.Invoices
            .AsNoTracking()
            .Where(invoice => invoice.TenantId == tenantContext.TenantId);

        if (clientId.HasValue)
        {
            invoicesQuery = invoicesQuery.Where(invoice => invoice.ClientId == clientId.Value);
        }

        if (issuedFromUtc.HasValue)
        {
            invoicesQuery = invoicesQuery.Where(invoice => invoice.IssuedAt >= issuedFromUtc.Value);
        }

        if (issuedToUtc.HasValue)
        {
            invoicesQuery = invoicesQuery.Where(invoice => invoice.IssuedAt <= issuedToUtc.Value);
        }

        // Text normalization is performed in application code so matching remains
        // identical on PostgreSQL, SQL Server and MySQL. The tenant and date/id
        // predicates above remain provider-backed database queries.
        List<InvoiceListItemResponse> matchingInvoices = await invoicesQuery
            .Select(invoice => new InvoiceListItemResponse(
                invoice.Id,
                invoice.InvoiceNumber,
                invoice.IssuedAt,
                invoice.ClientId,
                invoice.ClientName))
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(clientName))
        {
            string normalizedClientName = NormalizeSearchText(clientName.Trim());
            matchingInvoices =
            [
                .. matchingInvoices.Where(invoice =>
                    NormalizeSearchText(invoice.ClientName)
                        .Contains(normalizedClientName, StringComparison.Ordinal))
            ];
        }

        if (!string.IsNullOrWhiteSpace(invoiceNumber))
        {
            string normalizedInvoiceNumber = NormalizeSearchText(invoiceNumber.Trim());
            matchingInvoices =
            [
                .. matchingInvoices.Where(invoice =>
                    NormalizeSearchText(invoice.InvoiceNumber)
                        .Equals(normalizedInvoiceNumber, StringComparison.Ordinal))
            ];
        }

        bool descending = normalizedSortBy is null
            ? normalizedSortDirection is null or "desc"
            : normalizedSortDirection == "desc";

        IOrderedEnumerable<InvoiceListItemResponse> orderedInvoices =
            (normalizedSortBy?.ToLowerInvariant(), descending) switch
            {
                ("invoicenumber", true) => matchingInvoices
                    .OrderByDescending(invoice => NormalizeSearchText(invoice.InvoiceNumber), StringComparer.Ordinal)
                    .ThenByDescending(invoice => invoice.Id),
                ("invoicenumber", false) => matchingInvoices
                    .OrderBy(invoice => NormalizeSearchText(invoice.InvoiceNumber), StringComparer.Ordinal)
                    .ThenBy(invoice => invoice.Id),
                ("clientname", true) => matchingInvoices
                    .OrderByDescending(invoice => NormalizeSearchText(invoice.ClientName), StringComparer.Ordinal)
                    .ThenByDescending(invoice => invoice.Id),
                ("clientname", false) => matchingInvoices
                    .OrderBy(invoice => NormalizeSearchText(invoice.ClientName), StringComparer.Ordinal)
                    .ThenBy(invoice => invoice.Id),
                ("issuedat", true) => matchingInvoices
                    .OrderByDescending(invoice => invoice.IssuedAt)
                    .ThenByDescending(invoice => invoice.Id),
                ("issuedat", false) => matchingInvoices
                    .OrderBy(invoice => invoice.IssuedAt)
                    .ThenBy(invoice => invoice.Id),
                (_, true) => matchingInvoices
                    .OrderByDescending(invoice => invoice.IssuedAt)
                    .ThenByDescending(invoice => invoice.Id),
                _ => matchingInvoices
                    .OrderBy(invoice => invoice.IssuedAt)
                    .ThenBy(invoice => invoice.Id)
            };

        int totalCount = matchingInvoices.Count;
        long offset = (long)(requestedPage - 1) * requestedPageSize;
        InvoiceListItemResponse[] items = offset > int.MaxValue
            ? []
            : [.. orderedInvoices.Skip((int)offset).Take(requestedPageSize)];

        int totalPages = totalCount == 0
            ? 0
            : (int)Math.Ceiling(totalCount / (double)requestedPageSize);

        return HttpResults.Ok(new InvoicePagedResponse<InvoiceListItemResponse>(
            items,
            requestedPage,
            requestedPageSize,
            totalCount,
            totalPages));
    }

    private static bool TryParseExplicitDateTimeOffset(string? value, out DateTimeOffset result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        string trimmed = value.Trim();
        bool hasExplicitOffset = trimmed.EndsWith("Z", StringComparison.OrdinalIgnoreCase)
            || Regex.IsMatch(trimmed, @"[+-]\d{2}:\d{2}$", RegexOptions.CultureInvariant);

        return hasExplicitOffset
            && DateTimeOffset.TryParse(
                trimmed,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out result);
    }

    private static string NormalizeSearchText(string value)
    {
        string decomposed = value.Normalize(NormalizationForm.FormD);
        var normalized = new StringBuilder(decomposed.Length);

        foreach (Rune rune in decomposed.EnumerateRunes()
                     .Where(rune => Rune.GetUnicodeCategory(rune) != UnicodeCategory.NonSpacingMark))
        {
            normalized.Append(rune);
        }

        return normalized
            .ToString()
            .Normalize(NormalizationForm.FormC)
            .ToUpperInvariant();
    }
}

/// <summary>Represents invoice creation request data.</summary>
public sealed record InvoiceCreateRequest(
    Guid ClientId,
    string InvoiceNumber,
    string IssuedAt,
    IReadOnlyList<InvoiceLineCreateRequest> Lines);

/// <summary>Represents an invoice line creation request.</summary>
public sealed record InvoiceLineCreateRequest(
    int LineNumber,
    Guid ProductId,
    long Quantity,
    decimal UnitPrice);

/// <summary>Represents invoice list item response data.</summary>
/// <param name="Id">The id value.</param>
/// <param name="InvoiceNumber">The invoice number value.</param>
/// <param name="IssuedAt">The issued at value.</param>
/// <param name="ClientId">The client id value.</param>
/// <param name="ClientName">The client name value.</param>
public sealed record InvoiceListItemResponse(Guid Id, string InvoiceNumber, DateTimeOffset IssuedAt, Guid ClientId,
    string ClientName);

/// <summary>Represents invoice details response data.</summary>
/// <param name="Id">The id value.</param>
/// <param name="InvoiceNumber">The invoice number value.</param>
/// <param name="IssuedAt">The issued at value.</param>
/// <param name="ClientId">The client id value.</param>
/// <param name="ClientName">The client name value.</param>
/// <param name="Lines">The lines value.</param>
public sealed record InvoiceDetailsResponse(Guid Id, string InvoiceNumber, DateTimeOffset IssuedAt, Guid ClientId,
    string ClientName, IReadOnlyList<InvoiceLineResponse> Lines);

/// <summary>Represents invoice line response data.</summary>
/// <param name="Id">The id value.</param>
/// <param name="LineNumber">The line number value.</param>
/// <param name="ProductId">The product id value.</param>
/// <param name="ProductCode">The product code value.</param>
/// <param name="ProductName">The product name value.</param>
/// <param name="Quantity">The quantity value.</param>
/// <param name="UnitPrice">The unit price value.</param>
public sealed record InvoiceLineResponse(Guid Id, int LineNumber, Guid ProductId, string ProductCode, string ProductName,
    long Quantity, decimal UnitPrice);

/// <summary>Represents invoice paged response data.</summary>
/// <param name="Items">The items value.</param>
/// <param name="Page">The page value.</param>
/// <param name="PageSize">The page size value.</param>
/// <param name="TotalCount">The total count value.</param>
/// <param name="TotalPages">The total pages value.</param>
public sealed record InvoicePagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount,
    int TotalPages);

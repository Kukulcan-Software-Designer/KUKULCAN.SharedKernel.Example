using System.Globalization;
using System.Text;
using KUKULCAN.SharedKernel.Database.Abstractions;
using KUKULCAN.SharedKernel.Example.Domain.Entities;
using KUKULCAN.SharedKernel.Example.Infrastructure.Persistence;
using KUKULCAN.SharedKernel.Example.WebApi.Pagination;
using KUKULCAN.SharedKernel.Example.WebApi.Concurrency;
using Microsoft.EntityFrameworkCore;
using HttpResults = Microsoft.AspNetCore.Http.Results;

namespace KUKULCAN.SharedKernel.Example.WebApi.Providers;

/// <summary>Provides route mappings for the provider API.</summary>
public static class ProviderEndpoints
{
    private static readonly HashSet<string> AllowedQueryParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "page",
        "pageSize",
        "name",
        "city",
        "state",
        "postalCode",
        "sortBy",
        "sortDirection"
    };

    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "name",
        "city",
        "state",
        "postalCode"
    };

    /// <summary>Maps the provider endpoints HTTP endpoints.</summary>
    /// <param name="endpoints">The route builder to extend.</param>
    /// <returns>The route builder, allowing additional endpoint mappings to be chained.</returns>
    public static IEndpointRouteBuilder MapProviderEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/example/providers", GetProvidersAsync)
            .WithName("GetProviders")
            .WithTags("Providers")
            .Produces<ProviderPagedResponse<ProviderListItemResponse>>(StatusCodes.Status200OK)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden);

        endpoints.MapGet("/api/example/providers/{id}", GetProviderByIdAsync)
            .WithName("GetProviderById")
            .WithTags("Providers")
            .Produces<ProviderListItemResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapPost("/api/example/providers", CreateProviderAsync)
            .WithName("CreateProvider")
            .WithTags("Providers")
            .Produces<ProviderListItemResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden);

        endpoints.MapPut("/api/example/providers/{id}", UpdateProviderAsync)
            .WithName("UpdateProvider")
            .WithTags("Providers")
            .Produces<ProviderListItemResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static async Task<IResult> CreateProviderAsync(
        ProviderCreateRequest request,
        [Microsoft.AspNetCore.Mvc.FromServices] ExampleDbContext context,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        string name = request.Name?.Trim() ?? string.Empty;
        string? city = string.IsNullOrWhiteSpace(request.City) ? null : request.City.Trim();
        string? state = string.IsNullOrWhiteSpace(request.State) ? null : request.State.Trim();
        string? postalCode = string.IsNullOrWhiteSpace(request.PostalCode) ? null : request.PostalCode.Trim();

        var validationErrors = new Dictionary<string, string[]>();
        if (name.Length == 0)
            validationErrors[nameof(request.Name)] = ["Name is required."];
        else if (name.Length > 200)
            validationErrors[nameof(request.Name)] = ["Name must not exceed 200 characters."];
        if (city?.Length > 120)
            validationErrors[nameof(request.City)] = ["City must not exceed 120 characters."];
        if (state?.Length > 120)
            validationErrors[nameof(request.State)] = ["State must not exceed 120 characters."];
        if (postalCode?.Length > 32)
            validationErrors[nameof(request.PostalCode)] = ["PostalCode must not exceed 32 characters."];

        if (validationErrors.Count > 0)
            return HttpResults.ValidationProblem(validationErrors);
        if (tenantContext.TenantId == Guid.Empty)
            return HttpResults.Forbid();

        var entity = new Provider
        {
            Id = Guid.NewGuid(),
            TenantId = tenantContext.TenantId,
            Name = name,
            City = city,
            State = state,
            PostalCode = postalCode,
            IsDeleted = false,
            DeletedOn = null
        };

        context.Providers.Add(entity);
        await context.SaveChangesAsync(cancellationToken);

        var response = new ProviderListItemResponse(
            entity.Id, entity.Name, entity.City, entity.State, entity.PostalCode, entity.IsDeleted);
        return HttpResults.Created($"/api/example/providers/{entity.Id}", response);
    }

    private static async Task<IResult> GetProviderByIdAsync(string id,
        [Microsoft.AspNetCore.Mvc.FromServices] ExampleDbContext context, ITenantContext tenantContext,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out Guid parsedId))
            return HttpResults.Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid route parameter", detail: "The identifier must be a valid GUID.");

        if (tenantContext.TenantId == Guid.Empty)
            return HttpResults.Forbid();

        Provider? provider = await context.Providers
            .AsNoTracking()
            .SingleOrDefaultAsync(entity =>
                entity.Id == parsedId
                && entity.TenantId == tenantContext.TenantId && !provider.IsDeleted,
                cancellationToken);

        if (provider is null)
            return HttpResults.NotFound();

        httpContext.Response.Headers["ETag"] = EntityVersionEtag.Format(provider.Version);
        return HttpResults.Ok(new ProviderListItemResponse(provider.Id, provider.Name, provider.City, provider.State, provider.PostalCode, provider.IsDeleted));
    }

    private static string NormalizeSearchText(string value)
    {
        string decomposed = value.Normalize(NormalizationForm.FormD);
        var normalized = new StringBuilder(decomposed.Length);

        foreach (Rune rune in decomposed.EnumerateRunes().Where(rune => Rune.GetUnicodeCategory(rune) != UnicodeCategory.NonSpacingMark))
        {
            normalized.Append(rune);
        }

        return normalized
            .ToString()
            .Normalize(NormalizationForm.FormC)
            .ToUpperInvariant();
    }

    private static async Task<IResult> GetProvidersAsync(HttpRequest request, string? name, string? city,
        string? state, string? postalCode, string? sortBy, string? sortDirection,
        [Microsoft.AspNetCore.Mvc.FromServices] ExampleDbContext context,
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

        string? normalizedSortBy = string.IsNullOrWhiteSpace(sortBy) ? null : sortBy.Trim();
        string? normalizedSortDirection = string.IsNullOrWhiteSpace(sortDirection)
            ? null
            : sortDirection.Trim().ToLowerInvariant();

        if (normalizedSortBy is not null && !AllowedSortFields.Contains(normalizedSortBy))
        {
            validationErrors[nameof(sortBy)] = ["SortBy must be one of: name, city, state, postalCode."];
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

        var providersQuery = context.Providers
            .AsNoTracking()
            .Where(provider =>
                provider.TenantId == tenantContext.TenantId
                && !provider.IsDeleted);

        // Normalize optional text filters in application code to guarantee
        // identical case- and accent-insensitive behavior across all providers.
        // Tenant and soft-delete restrictions remain in SQL.
        List<ProviderListItemResponse> matchingProviders = await providersQuery
            .Select(provider => new ProviderListItemResponse(provider.Id, provider.Name, provider.City,
                provider.State, provider.PostalCode, provider.IsDeleted))
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(name))
        {
            string normalizedName = NormalizeSearchText(name);
            matchingProviders =
            [
                .. matchingProviders
                    .Where(provider => NormalizeSearchText(provider.Name)
                        .Contains(normalizedName, StringComparison.Ordinal))
            ];
        }

        if (!string.IsNullOrWhiteSpace(city))
        {
            string normalizedCity = NormalizeSearchText(city.Trim());
            matchingProviders =
            [
                .. matchingProviders
                    .Where(provider => provider.City is not null
                        && NormalizeSearchText(provider.City.Trim())
                            .Equals(normalizedCity, StringComparison.Ordinal))
            ];
        }

        if (!string.IsNullOrWhiteSpace(state))
        {
            string normalizedState = NormalizeSearchText(state.Trim());
            matchingProviders =
            [
                .. matchingProviders
                    .Where(provider => provider.State is not null
                        && NormalizeSearchText(provider.State.Trim())
                            .Equals(normalizedState, StringComparison.Ordinal))
            ];
        }

        if (!string.IsNullOrWhiteSpace(postalCode))
        {
            string normalizedPostalCode = postalCode.Trim();
            matchingProviders =
            [
                .. matchingProviders
                    .Where(provider => provider.PostalCode is not null
                        && provider.PostalCode.Trim()
                            .Equals(normalizedPostalCode, StringComparison.Ordinal))
            ];
        }

        bool descending = normalizedSortDirection == "desc";
        string sortField = normalizedSortBy?.ToLowerInvariant() ?? "name";
        IOrderedEnumerable<ProviderListItemResponse> orderedProviders = (sortField, descending) switch
        {
            ("city", true) => matchingProviders.OrderByDescending(provider => NormalizeSearchText(provider.City ?? string.Empty), StringComparer.Ordinal).ThenByDescending(provider => provider.Id),
            ("city", false) => matchingProviders.OrderBy(provider => NormalizeSearchText(provider.City ?? string.Empty), StringComparer.Ordinal).ThenBy(provider => provider.Id),
            ("state", true) => matchingProviders.OrderByDescending(provider => NormalizeSearchText(provider.State ?? string.Empty), StringComparer.Ordinal).ThenByDescending(provider => provider.Id),
            ("state", false) => matchingProviders.OrderBy(provider => NormalizeSearchText(provider.State ?? string.Empty), StringComparer.Ordinal).ThenBy(provider => provider.Id),
            ("postalcode", true) => matchingProviders.OrderByDescending(provider => provider.PostalCode ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenByDescending(provider => provider.Id),
            ("postalcode", false) => matchingProviders.OrderBy(provider => provider.PostalCode ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(provider => provider.Id),
            ("name", true) => matchingProviders.OrderByDescending(provider => NormalizeSearchText(provider.Name), StringComparer.Ordinal).ThenByDescending(provider => provider.Id),
            _ => matchingProviders.OrderBy(provider => NormalizeSearchText(provider.Name), StringComparer.Ordinal).ThenBy(provider => provider.Id)
        };

        int totalCount = matchingProviders.Count;
        long offset = (long)(requestedPage - 1) * requestedPageSize;
        ProviderListItemResponse[] items = offset > int.MaxValue
            ? []
            : [.. orderedProviders.Skip((int)offset).Take(requestedPageSize)];

        int totalPages = totalCount == 0
            ? 0
            : (int)Math.Ceiling(totalCount / (double)requestedPageSize);

        return HttpResults.Ok(new ProviderPagedResponse<ProviderListItemResponse>(items, requestedPage,
            requestedPageSize, totalCount, totalPages));
    }
    private static async Task<IResult> UpdateProviderAsync(
        string id,
        ProviderCreateRequest request,
        HttpRequest httpRequest,
        HttpContext httpContext,
        [Microsoft.AspNetCore.Mvc.FromServices] ExampleDbContext context,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out Guid parsedId))
            return HttpResults.Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid route parameter", detail: "The identifier must be a valid GUID.");

        string name = request.Name?.Trim() ?? string.Empty;
        string? city = string.IsNullOrWhiteSpace(request.City) ? null : request.City.Trim();
        string? state = string.IsNullOrWhiteSpace(request.State) ? null : request.State.Trim();
        string? postalCode = string.IsNullOrWhiteSpace(request.PostalCode) ? null : request.PostalCode.Trim();

        var validationErrors = new Dictionary<string, string[]>();
        if (name.Length == 0)
            validationErrors[nameof(request.Name)] = ["Name is required."];
        else if (name.Length > 200)
            validationErrors[nameof(request.Name)] = ["Name must not exceed 200 characters."];
        if (city?.Length > 120)
            validationErrors[nameof(request.City)] = ["City must not exceed 120 characters."];
        if (state?.Length > 120)
            validationErrors[nameof(request.State)] = ["State must not exceed 120 characters."];
        if (postalCode?.Length > 32)
            validationErrors[nameof(request.PostalCode)] = ["PostalCode must not exceed 32 characters."];
        if (validationErrors.Count > 0)
            return HttpResults.ValidationProblem(validationErrors);
        if (tenantContext.TenantId == Guid.Empty)
            return HttpResults.Forbid();

        Provider? entity = await context.Providers.AsNoTracking().SingleOrDefaultAsync(provider =>
            provider.Id == parsedId && provider.TenantId == tenantContext.TenantId && !provider.IsDeleted,
            cancellationToken);
        if (entity is null)
            return HttpResults.NotFound();

        string ifMatch = httpRequest.Headers["If-Match"].ToString();
        int expectedVersion = entity.Version;
        if (!string.IsNullOrWhiteSpace(ifMatch)
            && !EntityVersionEtag.TryParseStrong(ifMatch, out expectedVersion))
            return HttpResults.Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid If-Match header",
                detail: "If-Match must contain one strong ETag with a positive integer version.");

        int updated = await context.Providers
            .Where(provider => provider.Id == parsedId && provider.TenantId == tenantContext.TenantId && !provider.IsDeleted && provider.Version == expectedVersion)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(provider => provider.Name, name)
                .SetProperty(provider => provider.City, city)
                .SetProperty(provider => provider.State, state)
                .SetProperty(provider => provider.PostalCode, postalCode)
                .SetProperty(provider => provider.Version, provider => provider.Version + 1),
                cancellationToken);

        if (updated == 0)
        {
            bool stillExists = await context.Providers.AnyAsync(provider =>
                provider.Id == parsedId && provider.TenantId == tenantContext.TenantId && !provider.IsDeleted,
                cancellationToken);
            return stillExists ? HttpResults.Conflict() : HttpResults.NotFound();
        }

        httpContext.Response.Headers["ETag"] = EntityVersionEtag.Format(expectedVersion + 1);
        return HttpResults.Ok(new ProviderListItemResponse(entity.Id, name, city, state, postalCode, entity.IsDeleted));
    }

}

/// <summary>Represents provider creation request data.</summary>
public sealed record ProviderCreateRequest(string? Name, string? City, string? State, string? PostalCode);

/// <summary>Represents provider list item response data.</summary>
/// <param name="Id">The id value.</param>
/// <param name="Name">The name value.</param>
/// <param name="City">The city value.</param>
/// <param name="State">The state value.</param>
/// <param name="PostalCode">The postal code value.</param>
/// <param name="IsDeleted">The is deleted value.</param>
public sealed record ProviderListItemResponse(Guid Id, string Name, string? City, string? State, string? PostalCode,
    bool IsDeleted);

/// <summary>Represents provider paged response data.</summary>
/// <param name="Items">The items value.</param>
/// <param name="Page">The page value.</param>
/// <param name="PageSize">The page size value.</param>
/// <param name="TotalCount">The total count value.</param>
/// <param name="TotalPages">The total pages value.</param>
public sealed record ProviderPagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount,
    int TotalPages);

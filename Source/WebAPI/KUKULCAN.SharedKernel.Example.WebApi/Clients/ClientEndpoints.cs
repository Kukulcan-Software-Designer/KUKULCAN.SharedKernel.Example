using System.Globalization;
using System.Text;
using KUKULCAN.SharedKernel.Database.Abstractions;
using KUKULCAN.SharedKernel.Example.Domain.Entities;
using KUKULCAN.SharedKernel.Example.Infrastructure.Persistence;
using KUKULCAN.SharedKernel.Example.WebApi.Pagination;
using KUKULCAN.SharedKernel.Example.WebApi.Concurrency;
using Microsoft.EntityFrameworkCore;
using HttpResults = Microsoft.AspNetCore.Http.Results;

namespace KUKULCAN.SharedKernel.Example.WebApi.Clients;

/// <summary>Provides route mappings for the client API.</summary>
public static class ClientEndpoints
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

    /// <summary>Maps the client endpoints HTTP endpoints.</summary>
    /// <param name="endpoints">The route builder to extend.</param>
    /// <returns>The route builder, allowing additional endpoint mappings to be chained.</returns>
    public static IEndpointRouteBuilder MapClientEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/example/clients", GetClientsAsync)
            .WithName("GetClients")
            .WithTags("Clients")
            .Produces<PagedResponse<ClientListItemResponse>>(StatusCodes.Status200OK)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden);

        endpoints.MapGet("/api/example/clients/{id}", GetClientByIdAsync)
            .WithName("GetClientById")
            .WithTags("Clients")
            .Produces<ClientListItemResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapPost("/api/example/clients", CreateClientAsync)
            .WithName("CreateClient")
            .WithTags("Clients")
            .Produces<ClientListItemResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden);

        endpoints.MapPut("/api/example/clients/{id}", UpdateClientAsync)
            .WithName("UpdateClient")
            .WithTags("Clients")
            .Produces<ClientListItemResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static async Task<IResult> CreateClientAsync(
        ClientCreateRequest request,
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

        var entity = new Client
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

        context.Clients.Add(entity);
        await context.SaveChangesAsync(cancellationToken);

        var response = new ClientListItemResponse(
            entity.Id, entity.Name, entity.City, entity.State, entity.PostalCode, entity.IsDeleted);
        return HttpResults.Created($"/api/example/clients/{entity.Id}", response);
    }

    private static async Task<IResult> GetClientByIdAsync(string id,
        [Microsoft.AspNetCore.Mvc.FromServices] ExampleDbContext context, ITenantContext tenantContext,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(id, out Guid parsedId))
            return HttpResults.Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid route parameter", detail: "The identifier must be a valid GUID.");

        if (tenantContext.TenantId == Guid.Empty)
            return HttpResults.Forbid();

        Client? client = await context.Clients
            .AsNoTracking()
            .SingleOrDefaultAsync(entity =>
                entity.Id == parsedId
                && entity.TenantId == tenantContext.TenantId && !client.IsDeleted,
                cancellationToken);

        if (client is null)
            return HttpResults.NotFound();

        httpContext.Response.Headers["ETag"] = EntityVersionEtag.Format(client.Version);
        return HttpResults.Ok(new ClientListItemResponse(client.Id, client.Name, client.City, client.State, client.PostalCode, client.IsDeleted));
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

    private static async Task<IResult> GetClientsAsync(HttpRequest request, string? name, string? city,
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

        var clientsQuery = context.Clients
            .AsNoTracking()
            .Where(client =>
                client.TenantId == tenantContext.TenantId
                && !client.IsDeleted);

        // Normalize the optional name filter in application code so its
        // case- and accent-insensitive behavior is identical across all supported
        // database providers. Tenant and soft-delete restrictions remain in SQL.
        List<ClientListItemResponse> matchingClients = await clientsQuery
            .Select(client => new ClientListItemResponse(client.Id, client.Name, client.City, client.State,
                client.PostalCode, client.IsDeleted))
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(name))
        {
            string normalizedName = NormalizeSearchText(name);
            matchingClients =
            [
                .. matchingClients
                    .Where(client => NormalizeSearchText(client.Name)
                        .Contains(normalizedName, StringComparison.Ordinal))
            ];
        }

        if (!string.IsNullOrWhiteSpace(city))
        {
            string normalizedCity = NormalizeSearchText(city.Trim());
            matchingClients =
            [
                .. matchingClients
                    .Where(client => client.City is not null
                        && NormalizeSearchText(client.City.Trim())
                            .Equals(normalizedCity, StringComparison.Ordinal))
            ];
        }

        if (!string.IsNullOrWhiteSpace(state))
        {
            string normalizedState = NormalizeSearchText(state.Trim());
            matchingClients =
            [
                .. matchingClients
                    .Where(client => client.State is not null
                        && NormalizeSearchText(client.State.Trim())
                            .Equals(normalizedState, StringComparison.Ordinal))
            ];
        }

        if (!string.IsNullOrWhiteSpace(postalCode))
        {
            string normalizedPostalCode = postalCode.Trim();
            matchingClients =
            [
                .. matchingClients
                    .Where(client => client.PostalCode is not null
                        && client.PostalCode.Trim()
                            .Equals(normalizedPostalCode, StringComparison.Ordinal))
            ];
        }

        bool descending = normalizedSortDirection == "desc";
        string sortField = normalizedSortBy?.ToLowerInvariant() ?? "name";
        IOrderedEnumerable<ClientListItemResponse> orderedClients = (sortField, descending) switch
        {
            ("city", true) => matchingClients.OrderByDescending(client => NormalizeSearchText(client.City ?? string.Empty), StringComparer.Ordinal).ThenByDescending(client => client.Id),
            ("city", false) => matchingClients.OrderBy(client => NormalizeSearchText(client.City ?? string.Empty), StringComparer.Ordinal).ThenBy(client => client.Id),
            ("state", true) => matchingClients.OrderByDescending(client => NormalizeSearchText(client.State ?? string.Empty), StringComparer.Ordinal).ThenByDescending(client => client.Id),
            ("state", false) => matchingClients.OrderBy(client => NormalizeSearchText(client.State ?? string.Empty), StringComparer.Ordinal).ThenBy(client => client.Id),
            ("postalcode", true) => matchingClients.OrderByDescending(client => client.PostalCode ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenByDescending(client => client.Id),
            ("postalcode", false) => matchingClients.OrderBy(client => client.PostalCode ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(client => client.Id),
            ("name", true) => matchingClients.OrderByDescending(client => NormalizeSearchText(client.Name), StringComparer.Ordinal).ThenByDescending(client => client.Id),
            _ => matchingClients.OrderBy(client => NormalizeSearchText(client.Name), StringComparer.Ordinal).ThenBy(client => client.Id)
        };

        int totalCount = matchingClients.Count;
        long offset = (long)(requestedPage - 1) * requestedPageSize;
        ClientListItemResponse[] items = offset > int.MaxValue
            ? []
            : [.. orderedClients.Skip((int)offset).Take(requestedPageSize)];

        int totalPages = totalCount == 0
            ? 0
            : (int)Math.Ceiling(totalCount / (double)requestedPageSize);

        return HttpResults.Ok(new PagedResponse<ClientListItemResponse>(items, requestedPage, requestedPageSize,
            totalCount, totalPages));
    }
    private static async Task<IResult> UpdateClientAsync(
        string id,
        ClientCreateRequest request,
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

        Client? entity = await context.Clients.AsNoTracking().SingleOrDefaultAsync(client =>
            client.Id == parsedId && client.TenantId == tenantContext.TenantId && !client.IsDeleted,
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

        int updated = await context.Clients
            .Where(client => client.Id == parsedId && client.TenantId == tenantContext.TenantId && !client.IsDeleted && client.Version == expectedVersion)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(client => client.Name, name)
                .SetProperty(client => client.City, city)
                .SetProperty(client => client.State, state)
                .SetProperty(client => client.PostalCode, postalCode)
                .SetProperty(client => client.Version, client => client.Version + 1),
                cancellationToken);

        if (updated == 0)
        {
            bool stillExists = await context.Clients.AnyAsync(client =>
                client.Id == parsedId && client.TenantId == tenantContext.TenantId && !client.IsDeleted,
                cancellationToken);
            return stillExists ? HttpResults.Conflict() : HttpResults.NotFound();
        }

        httpContext.Response.Headers["ETag"] = EntityVersionEtag.Format(expectedVersion + 1);
        return HttpResults.Ok(new ClientListItemResponse(entity.Id, name, city, state, postalCode, entity.IsDeleted));
    }

}

/// <summary>Represents client creation request data.</summary>
public sealed record ClientCreateRequest(string? Name, string? City, string? State, string? PostalCode);

/// <summary>Represents client list item response data.</summary>
/// <param name="Id">The id value.</param>
/// <param name="Name">The name value.</param>
/// <param name="City">The city value.</param>
/// <param name="State">The state value.</param>
/// <param name="PostalCode">The postal code value.</param>
/// <param name="IsDeleted">The is deleted value.</param>
public sealed record ClientListItemResponse(Guid Id, string Name, string? City, string? State, string? PostalCode,
    bool IsDeleted);

/// <summary>Represents paged response data.</summary>
/// <param name="Items">The items value.</param>
/// <param name="Page">The page value.</param>
/// <param name="PageSize">The page size value.</param>
/// <param name="TotalCount">The total count value.</param>
/// <param name="TotalPages">The total pages value.</param>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);

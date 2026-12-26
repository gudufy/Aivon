using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;

namespace Aivon.Client.Services;

public sealed class AntiforgeryTokenService(HttpClient httpClient)
{
    private string? _requestToken;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(_requestToken))
            return _requestToken;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrWhiteSpace(_requestToken))
                return _requestToken;

            var response = await httpClient.GetFromJsonAsync<AntiforgeryResponse>(
                "/auth/antiforgery", cancellationToken);
            _requestToken = response?.RequestToken;
            if (string.IsNullOrWhiteSpace(_requestToken))
                throw new InvalidOperationException("The server did not return an antiforgery token.");
            return _requestToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed record AntiforgeryResponse(string RequestToken, string HeaderName);
}

public sealed class BffAuthenticationStateProvider(HttpClient httpClient)
    : AuthenticationStateProvider
{
    public override Task<AuthenticationState> GetAuthenticationStateAsync() => FetchAuthenticationStateAsync();

    private async Task<AuthenticationState> FetchAuthenticationStateAsync()
    {
        try
        {
            using var response = await httpClient.GetAsync("/api/bff/session");
            if (!response.IsSuccessStatusCode)
                return Anonymous();

            var session = await response.Content.ReadFromJsonAsync<BffSession>();
            if (session is null || !session.Authenticated)
                return Anonymous();

            var claims = new List<Claim>();
            if (!string.IsNullOrWhiteSpace(session.UserId))
                claims.Add(new Claim(ClaimTypes.NameIdentifier, session.UserId));
            if (!string.IsNullOrWhiteSpace(session.UserName))
                claims.Add(new Claim(ClaimTypes.Name, session.UserName));
            if (!string.IsNullOrWhiteSpace(session.TenantId))
                claims.Add(new Claim("tenant_id", session.TenantId));
            if (!string.IsNullOrWhiteSpace(session.OrganizationId))
                claims.Add(new Claim("organization_id", session.OrganizationId));
            var identity = new ClaimsIdentity(claims, "Aivon.BFF");
            return new AuthenticationState(new ClaimsPrincipal(identity));
        }
        catch (HttpRequestException)
        {
            return Anonymous();
        }
        catch (JsonException)
        {
            return Anonymous();
        }
    }

    public Task RefreshAsync()
    {
        NotifyAuthenticationStateChanged(FetchAuthenticationStateAsync());
        return Task.CompletedTask;
    }

    private static AuthenticationState Anonymous() =>
        new(new ClaimsPrincipal(new ClaimsIdentity()));

    private sealed record BffSession(
        bool Authenticated,
        string? UserId,
        string? UserName,
        string? TenantId,
        string? OrganizationId,
        string? SessionId);
}

public sealed class AuthApiClient(
    HttpClient httpClient,
    AntiforgeryTokenService antiforgery,
    BffAuthenticationStateProvider authenticationState)
{
    public async Task LoginAsync(string userName, string password, bool rememberMe)
    {
        await PostAsync("/auth/login", new { userName, password, rememberMe });
        await authenticationState.RefreshAsync();
    }

    public async Task LogoutAsync()
    {
        await PostAsync("/api/bff/session/logout", new { });
        await authenticationState.RefreshAsync();
    }

    public async Task<IReadOnlyList<TenantOption>> GetTenantsAsync(
        CancellationToken cancellationToken = default)
    {
        return await httpClient.GetFromJsonAsync<List<TenantOption>>(
                   "/auth/tenants", cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<TenantMemberOption>> GetTenantMembersAsync(
        CancellationToken cancellationToken = default)
    {
        return await httpClient.GetFromJsonAsync<List<TenantMemberOption>>(
                   "/api/bff/tenant-members", cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<OrganizationOption>> GetOrganizationsAsync(
        CancellationToken cancellationToken = default)
    {
        return await httpClient.GetFromJsonAsync<List<OrganizationOption>>(
                   "/auth/organizations", cancellationToken) ?? [];
    }

    public async Task SwitchTenantAsync(Guid tenantId)
    {
        await PostAsync("/api/bff/session/tenant", new { tenantId });
        await authenticationState.RefreshAsync();
    }

    public async Task SwitchOrganizationAsync(Guid? organizationId)
    {
        await PostAsync("/api/bff/session/organization", new { organizationId });
        await authenticationState.RefreshAsync();
    }

    private async Task PostAsync<T>(string url, T body)
    {
        var token = await antiforgery.GetTokenAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", token);
        using var response = await httpClient.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw await CreateExceptionAsync(response);
    }

    private static async Task<InvalidOperationException> CreateExceptionAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return new InvalidOperationException(
            string.IsNullOrWhiteSpace(body)
                ? $"The request failed with HTTP {(int)response.StatusCode}."
                : body);
    }
}

public sealed record TenantOption(Guid Id, string Key, string Name);
public sealed record OrganizationOption(Guid Id, string Name, string Code, string? Position, bool IsPrimary);
public sealed record TenantMemberOption(Guid Id, string DisplayName, string? UserName);

public sealed class CustomerApiClient(
    HttpClient httpClient,
    AntiforgeryTokenService antiforgery)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<CustomerSearchResult> SearchAsync(
        string? keyword, int pageNumber = 1, int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<CustomerSearchResult>(
            "crm.customer.search",
            new { keyword, pageNumber, pageSize },
            requiresIdempotency: false,
            cancellationToken);

    public Task<CustomerDetail> CreateAsync(
        CreateCustomerRequest input,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<CustomerDetail>(
            "crm.customer.create", input, requiresIdempotency: true, cancellationToken);

    public Task<CustomerDetail> GetAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        ExecuteAsync<CustomerDetail>(
            "crm.customer.get", new { customerId }, requiresIdempotency: false, cancellationToken);

    public Task<CustomerDetail> UpdateAsync(
        UpdateCustomerRequest input,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<CustomerDetail>(
            "crm.customer.update", input, requiresIdempotency: false, cancellationToken);

    public async Task DisableAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        await ExecuteAsync<bool>(
            "crm.customer.disable", new { customerId }, requiresIdempotency: false, cancellationToken);
    }

    private async Task<T> ExecuteAsync<T>(
        string capabilityId,
        object arguments,
        bool requiresIdempotency,
        CancellationToken cancellationToken)
    {
        var token = await antiforgery.GetTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/bff/capabilities/{Uri.EscapeDataString(capabilityId)}/execute")
        {
            Content = JsonContent.Create(new { contractVersion = 1, arguments }, options: JsonOptions)
        };
        request.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", token);
        if (requiresIdempotency)
            request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString("N"));

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var result = await response.Content.ReadFromJsonAsync<CapabilityResultDto>(
            JsonOptions, cancellationToken);
        if (!response.IsSuccessStatusCode ||
            result is null ||
            !IsSucceeded(result.Status))
        {
            var message = result?.Errors?.FirstOrDefault()?.Message;
            if (string.IsNullOrWhiteSpace(message))
                message = $"Capability '{capabilityId}' failed with HTTP {(int)response.StatusCode}.";
            throw new InvalidOperationException(message);
        }

        if (result.Data is null || result.Data.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return default!;
        return result.Data.Value.Deserialize<T>(JsonOptions)
               ?? throw new InvalidOperationException("The capability returned an empty result.");
    }

    private static bool IsSucceeded(JsonElement status) =>
        status.ValueKind switch
        {
            JsonValueKind.Number => status.TryGetInt32(out var value) && value == 0,
            JsonValueKind.String => string.Equals(status.GetString(), "Succeeded", StringComparison.OrdinalIgnoreCase),
            _ => false
        };

    private sealed record CapabilityResultDto(
        JsonElement Status,
        JsonElement? Data,
        IReadOnlyList<CapabilityErrorDto>? Errors);

    private sealed record CapabilityErrorDto(string Code, string Message, string? Field);
}

public sealed record CustomerSearchResult(
    IReadOnlyList<CustomerListItem> Items,
    int TotalCount,
    int PageNumber,
    int PageSize);

public sealed record CustomerListItem(
    Guid Id,
    string Code,
    string Name,
    string? ShortName,
    int Type,
    int Status,
    Guid? OwnerUserId,
    Guid? OrganizationId,
    DateTimeOffset CreatedAt);

public sealed record CustomerDetail(
    Guid Id,
    string Code,
    string Name,
    string? ShortName,
    int Type,
    int Status,
    string? ContactPhone,
    string? Email,
    string? Address,
    Guid? OwnerUserId,
    Guid? OrganizationId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    string? RowVersion = null);

public sealed record CreateCustomerRequest(
    string Name,
    string? ShortName,
    int Type,
    string? ContactPhone,
    string? Email,
    string? Address);

public sealed record UpdateCustomerRequest(
    Guid CustomerId,
    string Name,
    string? ShortName,
    string? ContactPhone,
    string? Email,
    string? Address,
    string RowVersion);

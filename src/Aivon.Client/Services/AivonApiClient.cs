using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Aivon.Client.Services;

public sealed class AivonApiClient(HttpClient http)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private string? _requestToken;

    public async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync(path, cancellationToken);
        return await ReadRequiredAsync<T>(response, cancellationToken);
    }

    public async Task<T?> TryGetAsync<T>(string path, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync(path, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized ||
            response.StatusCode == HttpStatusCode.Forbidden)
            return default;
        return await ReadRequiredAsync<T>(response, cancellationToken);
    }

    public async Task<T> PostAsync<T>(
        string path,
        object payload,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendPostAsync(path, payload, idempotencyKey, cancellationToken);
        return await ReadRequiredAsync<T>(response, cancellationToken);
    }

    public async Task PostAsync(
        string path,
        object payload,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendPostAsync(path, payload, null, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw await CreateExceptionAsync(response, cancellationToken);
    }

    public async Task<T?> ExecuteCapabilityAsync<T>(
        string capabilityId,
        object arguments,
        bool requiresIdempotencyKey = false,
        CancellationToken cancellationToken = default,
        string? idempotencyKey = null)
    {
        var payload = new { contractVersion = 1, arguments };
        using var response = await SendPostAsync(
            $"/api/bff/capabilities/{Uri.EscapeDataString(capabilityId)}/execute",
            payload,
            idempotencyKey ?? (requiresIdempotencyKey ? Guid.NewGuid().ToString("N") : null),
            cancellationToken);

        var result = await response.Content.ReadFromJsonAsync<CapabilityResultDto>(JsonOptions, cancellationToken);
        if (result is null)
            throw new AivonApiException((int)response.StatusCode, "The server returned an empty capability result.");
        if (!response.IsSuccessStatusCode || result.Status != 0)
        {
            var message = result.Errors.FirstOrDefault()?.Message ?? $"Capability execution failed ({response.StatusCode}).";
            throw new AivonApiException((int)response.StatusCode, message);
        }

        if (result.Data is null || result.Data.Value.ValueKind == JsonValueKind.Null)
            return default;
        return result.Data.Value.Deserialize<T>(JsonOptions);
    }

    private async Task<HttpResponseMessage> SendPostAsync(
        string path,
        object payload,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var token = await GetRequestTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(payload, options: JsonOptions)
        };
        request.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", token);
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        return await http.SendAsync(request, cancellationToken);
    }

    private async Task<string> GetRequestTokenAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_requestToken))
            return _requestToken;

        var token = await http.GetFromJsonAsync<AntiforgeryTokenDto>(
            "/auth/antiforgery", JsonOptions, cancellationToken);
        _requestToken = token?.RequestToken;
        return !string.IsNullOrWhiteSpace(_requestToken)
            ? _requestToken
            : throw new InvalidOperationException("The server did not issue an antiforgery request token.");
    }

    private static async Task<T> ReadRequiredAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
            throw await CreateExceptionAsync(response, cancellationToken);
        var value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
        return value ?? throw new AivonApiException((int)response.StatusCode, "The server returned an empty response.");
    }

    private static async Task<AivonApiException> CreateExceptionAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "登录状态已失效，请重新登录。",
            HttpStatusCode.Forbidden => "当前账号没有执行此操作的权限。",
            _ => string.IsNullOrWhiteSpace(body) ? response.ReasonPhrase ?? "请求失败。" : body
        };
        return new AivonApiException((int)response.StatusCode, message);
    }

    private sealed record AntiforgeryTokenDto(string RequestToken);
    private sealed record CapabilityErrorDto(string Code, string Message, string? Field);
    private sealed record CapabilityResultDto(
        int Status,
        Guid OperationId,
        Guid? ApprovalId,
        JsonElement? Data,
        IReadOnlyList<CapabilityErrorDto> Errors,
        Guid CorrelationId);
}

public sealed class AivonApiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

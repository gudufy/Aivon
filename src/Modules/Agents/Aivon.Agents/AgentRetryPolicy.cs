using System.Net;
using System.Net.Http;

namespace Aivon.Agents.Runtime;

/// <summary>Conservative retry classification for model-provider failures before any tool executes.</summary>
public static class AgentRetryPolicy
{
    public static bool IsTransientModelFailure(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (exception is TimeoutException)
            return true;

        if (exception is not HttpRequestException httpException)
            return false;

        if (httpException.StatusCode is null)
            return true;

        var statusCode = (int)httpException.StatusCode.Value;
        return httpException.StatusCode == HttpStatusCode.RequestTimeout ||
               httpException.StatusCode == HttpStatusCode.TooManyRequests ||
               statusCode >= 500;
    }

    public static TimeSpan GetBackoff(int retryCount)
    {
        if (retryCount < 1)
            throw new ArgumentOutOfRangeException(nameof(retryCount));
        var seconds = Math.Min(30, Math.Pow(2, Math.Min(retryCount - 1, 5)));
        return TimeSpan.FromSeconds(seconds);
    }
}

namespace Aivon.Api.Http;

/// <summary>Encodes SQL Server rowversion values as opaque strong HTTP entity tags.</summary>
public static class ETagCodec
{
    private const int SqlServerRowVersionLength = 8;

    public static string Format(byte[] rowVersion)
    {
        ArgumentNullException.ThrowIfNull(rowVersion);
        if (rowVersion.Length != SqlServerRowVersionLength)
            throw new ArgumentException("SQL Server rowversion must contain exactly 8 bytes.", nameof(rowVersion));

        var token = Convert.ToBase64String(rowVersion)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        return $"\"{token}\"";
    }

    /// <summary>Parses exactly one strong If-Match token. Wildcards, weak tags and tag lists are rejected.</summary>
    public static bool TryParseIfMatch(string? headerValue, out byte[] rowVersion)
    {
        rowVersion = [];
        if (string.IsNullOrWhiteSpace(headerValue))
            return false;

        var value = headerValue.Trim();
        if (value.Length < 2 || value[0] != '"' || value[^1] != '"' ||
            value.StartsWith("W/", StringComparison.OrdinalIgnoreCase) ||
            value.Contains(',') || value == "*")
            return false;

        var token = value[1..^1];
        if (token.Length == 0 || token.Any(c =>
                !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
            return false;

        var base64 = token.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight((base64.Length + 3) / 4 * 4, '=');
        try
        {
            var decoded = Convert.FromBase64String(base64);
            if (decoded.Length != SqlServerRowVersionLength)
                return false;
            rowVersion = decoded;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

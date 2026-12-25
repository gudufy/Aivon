using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Aivon.Agents.Runtime;

public sealed class AgentDataProtector(IDataProtectionProvider provider)
{
    public string Protect(Guid tenantId, string purpose, Guid resourceId, string plaintext) =>
        CreateProtector(tenantId, purpose, resourceId).Protect(plaintext);

    public string Unprotect(Guid tenantId, string purpose, Guid resourceId, string protectedText)
    {
        try
        {
            return CreateProtector(tenantId, purpose, resourceId).Unprotect(protectedText);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException(
                $"The stored agent {purpose} payload could not be decrypted.", exception);
        }
    }

    private IDataProtector CreateProtector(Guid tenantId, string purpose, Guid resourceId) =>
        provider.CreateProtector(
            "Aivon.Agents.v1",
            tenantId.ToString("N"),
            purpose,
            resourceId.ToString("N"));
}

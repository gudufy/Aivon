using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Aivon.Abstractions.Authorization;
using Aivon.Forms;
using Aivon.Metadata;
using Microsoft.AspNetCore.DataProtection;

namespace Aivon.Forms.Application;

public sealed class FormInstanceDataProtector(
    IDataProtectionProvider dataProtectionProvider,
    IEntityMetadataRegistry metadataRegistry,
    IFieldPermissionResolver fieldPermissionResolver)
{
    private const int MaxJsonLength = 1_048_576;

    public async Task<string> ProtectAsync(
        Guid tenantId,
        Guid userId,
        Guid? organizationId,
        FormDefinition definition,
        string? formDataJson,
        CancellationToken cancellationToken)
    {
        var source = string.IsNullOrWhiteSpace(formDataJson) ? "{}" : formDataJson;
        if (source.Length > MaxJsonLength)
            throw new System.ComponentModel.DataAnnotations.ValidationException(
                "Form data exceeds the 1 MB draft limit.");

        using var document = ParseObject(source);
        var metadata = metadataRegistry.Get(definition.EntityType)
            ?? throw new InvalidOperationException(
                $"Entity metadata '{definition.EntityType}' is not registered.");

        var permissions = await fieldPermissionResolver.ResolveAsync(
            tenantId, userId, organizationId, definition.EntityType, cancellationToken);
        var allowedFields = definition.Fields
            .Where(field => field.Visible && !field.ReadOnly &&
                metadata.Fields.Any(meta =>
                    string.Equals(meta.Name, field.Name, StringComparison.OrdinalIgnoreCase) &&
                    meta.IsVisible &&
                    !meta.IsReadOnly &&
                    permissions.CanWrite(
                        meta.Name,
                        meta.DataClassification != MetadataDataClassification.Normal)))
            .Select(field => field.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var filtered = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (allowedFields.Contains(property.Name))
                filtered[property.Name] = property.Value.Clone();
        }

        var normalizedJson = JsonSerializer.Serialize(filtered);
        var protector = CreateProtector(tenantId, definition.Id, definition.Version);
        return protector.Protect(normalizedJson);
    }

    public string Unprotect(
        Guid tenantId,
        string formDefinitionId,
        int formVersion,
        string protectedJson)
    {
        try
        {
            return CreateProtector(tenantId, formDefinitionId, formVersion).Unprotect(protectedJson);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException("The saved form draft could not be decrypted.", exception);
        }
    }

    public async Task<string> UnprotectAsync(
        Guid tenantId,
        Guid userId,
        Guid? organizationId,
        FormDefinition definition,
        string protectedJson,
        CancellationToken cancellationToken)
    {
        var plaintext = Unprotect(tenantId, definition.Id, definition.Version, protectedJson);
        using var document = ParseObject(plaintext);
        var metadata = metadataRegistry.Get(definition.EntityType)
            ?? throw new InvalidOperationException(
                $"Entity metadata '{definition.EntityType}' is not registered.");
        var permissions = await fieldPermissionResolver.ResolveAsync(
            tenantId, userId, organizationId, definition.EntityType, cancellationToken);
        var readableFields = definition.Fields
            .Where(field => field.Visible && metadata.Fields.Any(meta =>
                string.Equals(meta.Name, field.Name, StringComparison.OrdinalIgnoreCase) &&
                meta.IsVisible &&
                permissions.CanRead(
                    meta.Name,
                    meta.DataClassification != MetadataDataClassification.Normal)))
            .Select(field => field.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var filtered = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (readableFields.Contains(property.Name))
                filtered[property.Name] = property.Value.Clone();
        }
        return JsonSerializer.Serialize(filtered);
    }

    private IDataProtector CreateProtector(Guid tenantId, string formDefinitionId, int formVersion) =>
        dataProtectionProvider.CreateProtector(
            "Aivon.Forms.FormInstance.v1",
            tenantId.ToString("N"),
            formDefinitionId,
            formVersion.ToString(CultureInfo.InvariantCulture));

    private static JsonDocument ParseObject(string json)
    {
        try
        {
            var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                throw new System.ComponentModel.DataAnnotations.ValidationException(
                    "Form data must be a JSON object.");
            }
            return document;
        }
        catch (JsonException exception)
        {
            throw new System.ComponentModel.DataAnnotations.ValidationException(
                $"Form data is not valid JSON: {exception.Message}");
        }
    }
}

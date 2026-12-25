using System.ComponentModel.DataAnnotations;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Aivon.Forms;
using Aivon.Metadata;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Forms.Application;

public sealed class CreateFormInstanceHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IFormDefinitionRegistry formRegistry,
    FormInstanceDataProtector dataProtector,
    TimeProvider timeProvider)
    : ICapabilityHandler<CreateFormInstanceInput, FormInstanceDetail>
{
    public async ValueTask<FormInstanceDetail> HandleAsync(
        CreateFormInstanceInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        var ownerUserId = RequireUser(context);
        var definition = formRegistry.Get(input.FormDefinitionId)
            ?? throw new ValidationException("The requested form definition is not available.");
        if (definition.Version != input.FormVersion)
            throw new ValidationException("The form definition version is no longer current.");
        if (input.ExpiresInHours is < 1 or > 720)
            throw new ValidationException("Form draft expiration must be between 1 and 720 hours.");

        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var protectedJson = await dataProtector.ProtectAsync(
            context.TenantId, ownerUserId, context.OrganizationId,
            definition, input.FormDataJson, cancellationToken);

        var instance = new FormInstance
        {
            TenantId = context.TenantId,
            FormDefinitionId = definition.Id,
            FormVersion = definition.Version,
            OwnerUserId = ownerUserId,
            ConversationId = input.ConversationId,
            AgentRunId = input.AgentRunId,
            ArtifactId = input.ArtifactId,
            BusinessObjectId = input.BusinessObjectId,
            Status = FormInstanceStatus.Draft,
            FormDataJson = protectedJson,
            DataVersion = 1,
            CreatedAt = now,
            UpdatedAt = now,
            ExpiresAt = now.AddHours(input.ExpiresInHours)
        };

        db.FormInstances.Add(instance);
        await db.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(instance, dataProtector, definition, context, cancellationToken);
    }

    internal static Guid RequireUser(CapabilityExecutionContext context) =>
        context.Actor.UserId is Guid userId && userId != Guid.Empty
            ? userId
            : throw new UnauthorizedAccessException("A signed-in user is required for form drafts.");

    internal static async Task<FormInstanceDetail> ToDetailAsync(
        FormInstance instance,
        FormInstanceDataProtector dataProtector,
        FormDefinition definition,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken) =>
        new(
            instance.Id,
            instance.FormDefinitionId,
            instance.FormVersion,
            instance.OwnerUserId,
            instance.ConversationId,
            instance.AgentRunId,
            instance.ArtifactId,
            instance.BusinessObjectId,
            (int)instance.Status,
            await dataProtector.UnprotectAsync(
                context.TenantId,
                RequireUser(context),
                context.OrganizationId,
                definition,
                instance.FormDataJson,
                cancellationToken),
            instance.DataVersion,
            instance.CreatedAt,
            instance.UpdatedAt,
            instance.ExpiresAt,
            Convert.ToBase64String(instance.RowVersion));
}

public sealed class SaveFormInstanceHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IFormDefinitionRegistry formRegistry,
    FormInstanceDataProtector dataProtector,
    TimeProvider timeProvider)
    : ICapabilityHandler<SaveFormInstanceInput, FormInstanceDetail>
{
    public async ValueTask<FormInstanceDetail> HandleAsync(
        SaveFormInstanceInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        var ownerUserId = CreateFormInstanceHandler.RequireUser(context);
        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var instance = await db.FormInstances.SingleOrDefaultAsync(
            x => x.Id == input.FormInstanceId, cancellationToken);
        if (instance is null || instance.OwnerUserId != ownerUserId)
            throw new UnauthorizedAccessException("The form draft is not available to this user.");
        if (instance.ExpiresAt <= timeProvider.GetUtcNow())
            throw new ValidationException("This form draft has expired.");
        if (instance.Status is not (FormInstanceStatus.Draft or FormInstanceStatus.Editing or FormInstanceStatus.Invalid))
            throw new ValidationException("Only an editable draft can be changed.");
        if (input.DataVersion != instance.DataVersion)
            throw new CapabilityConcurrencyException(
                "This form draft was changed in another session. Reload it before saving.");

        var definition = formRegistry.Get(instance.FormDefinitionId);
        if (definition is null || definition.Version != instance.FormVersion)
            throw new ValidationException("The form definition version required by this draft is unavailable.");

        var expectedRowVersion = ParseRowVersion(input.RowVersion);
        db.Entry(instance).Property(x => x.RowVersion).OriginalValue = expectedRowVersion;
        instance.FormDataJson = await dataProtector.ProtectAsync(
            context.TenantId, ownerUserId, context.OrganizationId,
            definition, input.FormDataJson, cancellationToken);
        instance.DataVersion++;
        instance.Status = FormInstanceStatus.Draft;
        instance.UpdatedAt = timeProvider.GetUtcNow();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new CapabilityConcurrencyException(
                "This form draft was changed in another session. Reload it before saving.");
        }

        return await CreateFormInstanceHandler.ToDetailAsync(
            instance, dataProtector, definition, context, cancellationToken);
    }

    internal static byte[] ParseRowVersion(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ValidationException("A form draft rowversion is required.");
        try
        {
            var version = Convert.FromBase64String(value);
            return version.Length == 8
                ? version
                : throw new ValidationException("The form draft rowversion is invalid.");
        }
        catch (FormatException)
        {
            throw new ValidationException("The form draft rowversion is invalid.");
        }
    }
}

public sealed class GetFormInstanceHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IFormDefinitionRegistry formRegistry,
    FormInstanceDataProtector dataProtector,
    TimeProvider timeProvider)
    : ICapabilityHandler<GetFormInstanceInput, FormInstanceDetail?>
{
    public async ValueTask<FormInstanceDetail?> HandleAsync(
        GetFormInstanceInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        var ownerUserId = CreateFormInstanceHandler.RequireUser(context);
        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var instance = await db.FormInstances.AsNoTracking().SingleOrDefaultAsync(
            x => x.Id == input.FormInstanceId && x.OwnerUserId == ownerUserId,
            cancellationToken);
        if (instance is null)
            return null;
        if (instance.ExpiresAt <= timeProvider.GetUtcNow() &&
            instance.Status is not (FormInstanceStatus.Submitted or FormInstanceStatus.Cancelled))
            throw new ValidationException("This form draft has expired.");

        var definition = formRegistry.Get(instance.FormDefinitionId);
        if (definition is null || definition.Version != instance.FormVersion)
            throw new ValidationException("The form definition version required by this draft is unavailable.");
        return await CreateFormInstanceHandler.ToDetailAsync(
            instance, dataProtector, definition, context, cancellationToken);
    }
}

public sealed class CancelFormInstanceHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    TimeProvider timeProvider)
    : ICapabilityHandler<CancelFormInstanceInput, bool>
{
    public async ValueTask<bool> HandleAsync(
        CancelFormInstanceInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        var ownerUserId = CreateFormInstanceHandler.RequireUser(context);
        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var instance = await db.FormInstances.SingleOrDefaultAsync(
            x => x.Id == input.FormInstanceId, cancellationToken);
        if (instance is null || instance.OwnerUserId != ownerUserId)
            throw new UnauthorizedAccessException("The form draft is not available to this user.");
        if (instance.Status is FormInstanceStatus.Submitted or FormInstanceStatus.Cancelled or FormInstanceStatus.Expired)
            return false;
        if (instance.DataVersion != input.DataVersion)
            throw new CapabilityConcurrencyException(
                "This form draft was changed in another session. Reload it before cancelling.");

        db.Entry(instance).Property(x => x.RowVersion).OriginalValue =
            SaveFormInstanceHandler.ParseRowVersion(input.RowVersion);
        instance.Status = FormInstanceStatus.Cancelled;
        instance.DataVersion++;
        instance.UpdatedAt = timeProvider.GetUtcNow();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new CapabilityConcurrencyException(
                "This form draft was changed in another session. Reload it before cancelling.");
        }
        return true;
    }
}


public sealed class ListFormInstancesHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    TimeProvider timeProvider)
    : ICapabilityHandler<ListFormInstancesInput, FormInstanceListResult>
{
    public async ValueTask<FormInstanceListResult> HandleAsync(
        ListFormInstancesInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        var ownerUserId = CreateFormInstanceHandler.RequireUser(context);
        if (input.PageNumber is < 1 or > 10000 || input.PageSize is < 1 or > 100)
            throw new ValidationException("Invalid form draft page request.");

        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var query = db.FormInstances.AsNoTracking()
            .Where(x => x.OwnerUserId == ownerUserId &&
                        x.ExpiresAt > now &&
                        x.Status != FormInstanceStatus.Submitted &&
                        x.Status != FormInstanceStatus.Cancelled &&
                        x.Status != FormInstanceStatus.Expired);
        if (!string.IsNullOrWhiteSpace(input.FormDefinitionId))
            query = query.Where(x => x.FormDefinitionId == input.FormDefinitionId);

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(x => x.UpdatedAt)
            .ThenBy(x => x.Id)
            .Skip((input.PageNumber - 1) * input.PageSize)
            .Take(input.PageSize)
            .Select(x => new
            {
                x.Id,
                x.FormDefinitionId,
                x.FormVersion,
                x.Status,
                x.DataVersion,
                x.UpdatedAt,
                x.ExpiresAt,
                x.RowVersion
            })
            .ToListAsync(cancellationToken);
        var items = rows.Select(x => new FormInstanceSummary(
            x.Id,
            x.FormDefinitionId,
            x.FormVersion,
            (int)x.Status,
            x.DataVersion,
            x.UpdatedAt,
            x.ExpiresAt,
            Convert.ToBase64String(x.RowVersion))).ToArray();

        return new FormInstanceListResult(items, totalCount, input.PageNumber, input.PageSize);
    }
}


public sealed class CompleteFormInstanceHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    TimeProvider timeProvider)
    : ICapabilityHandler<CompleteFormInstanceInput, bool>
{
    public async ValueTask<bool> HandleAsync(
        CompleteFormInstanceInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        var ownerUserId = CreateFormInstanceHandler.RequireUser(context);
        if (input.BusinessObjectId == Guid.Empty)
            throw new ValidationException("A valid business object ID is required to complete a form draft.");
        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var instance = await db.FormInstances.SingleOrDefaultAsync(
            x => x.Id == input.FormInstanceId, cancellationToken);
        if (instance is null || instance.OwnerUserId != ownerUserId)
            throw new UnauthorizedAccessException("The form draft is not available to this user.");
        if (instance.Status == FormInstanceStatus.Submitted)
            return instance.BusinessObjectId == input.BusinessObjectId;
        if (instance.Status is FormInstanceStatus.Cancelled or FormInstanceStatus.Expired)
            throw new ValidationException("A cancelled or expired draft cannot be completed.");
        if (instance.ExpiresAt <= timeProvider.GetUtcNow())
            throw new ValidationException("This form draft has expired.");
        if (instance.DataVersion != input.DataVersion)
            throw new CapabilityConcurrencyException(
                "This form draft was changed in another session. Reload it before completing.");

        db.Entry(instance).Property(x => x.RowVersion).OriginalValue =
            SaveFormInstanceHandler.ParseRowVersion(input.RowVersion);
        instance.Status = FormInstanceStatus.Submitted;
        instance.BusinessObjectId = input.BusinessObjectId;
        instance.DataVersion++;
        instance.UpdatedAt = timeProvider.GetUtcNow();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new CapabilityConcurrencyException(
                "This form draft was changed in another session. Reload it before completing.");
        }
        return true;
    }
}

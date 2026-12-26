using Aivon.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.Metadata;

public sealed class DefaultFormDefinitionGenerator : IFormDefinitionGenerator
{
    public FormDefinition Generate(
        EntityDefinition entity,
        FormPurpose purpose,
        string? submissionCapability = null)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (string.IsNullOrWhiteSpace(entity.Name))
            throw new ArgumentException("Entity metadata must have an ID.", nameof(entity));
        if (!Enum.IsDefined(purpose))
            throw new ArgumentOutOfRangeException(nameof(purpose));

        var fields = entity.Fields
            .Where(field => field.IsVisible &&
                            !IsFrameworkField(field.Name) &&
                            !(purpose == FormPurpose.Create && field.IsReadOnly))
            .Select((field, index) => ToFormField(field, purpose, index))
            .ToArray();

        FormActionDefinition[] actions = purpose switch
        {
            FormPurpose.Create or FormPurpose.Edit or FormPurpose.QuickCreate =>
                submissionCapability is null
                    ? Array.Empty<FormActionDefinition>()
                    : new[] { new FormActionDefinition("submit", "保存", "capability", submissionCapability) },
            FormPurpose.Approval =>
                new[]
                {
                    new FormActionDefinition("approve", "通过", "approval", null, true),
                    new FormActionDefinition("reject", "驳回", "approval", null, true)
                },
            _ => Array.Empty<FormActionDefinition>()
        };

        var purposeName = purpose.ToString().ToLowerInvariant();
        var id = $"{entity.Name}.{purposeName}";
        return new FormDefinition(
            id,
            id,
            purpose switch
            {
                FormPurpose.Create => $"新增{entity.DisplayName}",
                FormPurpose.Edit => $"编辑{entity.DisplayName}",
                FormPurpose.View => $"{entity.DisplayName}详情",
                FormPurpose.QuickCreate => $"快速新增{entity.DisplayName}",
                FormPurpose.Supplement => $"补充{entity.DisplayName}信息",
                FormPurpose.Approval => $"{entity.DisplayName}审批",
                FormPurpose.WorkflowStep => $"{entity.DisplayName}流程表单",
                _ => entity.DisplayName
            },
            entity.Version,
            entity.Name,
            purpose,
            new FormLayoutDefinition(2),
            [new FormSectionDefinition("main", "基本信息", 0, fields.Select(x => x.Name).ToArray())],
            fields,
            actions,
            submissionCapability)
        {
            Relationships = purpose == FormPurpose.View
                ? entity.Relationships.Where(relationship => relationship.IsVisible)
                    .OrderBy(relationship => relationship.Order)
                    .ToArray()
                : []
        };
    }

    private static FormFieldDefinition ToFormField(
        EntityFieldDefinition field,
        FormPurpose purpose,
        int order)
    {
        var type = ResolveType(field);
        var readOnly = field.IsReadOnly || purpose == FormPurpose.View;
        var required = field.IsRequired && purpose is not FormPurpose.View and not FormPurpose.Approval;
        var rules = new List<FormValidationRule>();
        if (required)
            rules.Add(new FormValidationRule("required", null, $"{field.DisplayName}不能为空。"));
        if (field.MaxLength is int maxLength)
            rules.Add(new FormValidationRule("maxLength", maxLength.ToString(), $"{field.DisplayName}不能超过{maxLength}个字符。"));

        return new FormFieldDefinition(
            field.Name,
            field.DisplayName,
            type,
            ResolveComponent(type),
            required,
            readOnly,
            true,
            readOnly,
            order,
            field.MaxLength,
            $"请输入{field.DisplayName}",
            field.ReferenceEntityId,
            rules,
            field.Options?.Select(option => new FormFieldOption(option.Value, option.Label)).ToArray());
    }

    private static FormFieldType ResolveType(EntityFieldDefinition field)
    {
        if (field.Options is { Count: > 0 })
            return FormFieldType.Select;
        if (string.Equals(field.Name, "Email", StringComparison.OrdinalIgnoreCase))
            return FormFieldType.Email;
        if (string.Equals(field.Name, "Phone", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(field.Name, "ContactPhone", StringComparison.OrdinalIgnoreCase))
            return FormFieldType.Phone;
        return field.Kind switch
        {
            MetadataFieldKind.String => field.MaxLength is > 200 ? FormFieldType.TextArea : FormFieldType.Text,
            MetadataFieldKind.Integer => FormFieldType.Number,
            MetadataFieldKind.Decimal => FormFieldType.Decimal,
            MetadataFieldKind.Boolean => FormFieldType.Boolean,
            MetadataFieldKind.Date => FormFieldType.Date,
            MetadataFieldKind.DateTime => FormFieldType.DateTime,
            MetadataFieldKind.Guid => FormFieldType.Text,
            MetadataFieldKind.Enum => FormFieldType.Select,
            MetadataFieldKind.Reference => FormFieldType.EntitySelect,
            _ => FormFieldType.Custom
        };
    }

    private static string ResolveComponent(FormFieldType type) => type switch
    {
        FormFieldType.Text or FormFieldType.Email or FormFieldType.Phone => "text",
        FormFieldType.TextArea => "textarea",
        FormFieldType.Number => "number",
        FormFieldType.Decimal or FormFieldType.Currency => "numeric",
        FormFieldType.Boolean => "checkbox",
        FormFieldType.Date => "date",
        FormFieldType.DateTime => "datetime",
        FormFieldType.Select => "select",
        FormFieldType.EntitySelect => "entity-select",
        _ => "custom"
    };

    private static bool IsFrameworkField(string name) =>
        name.Equals("Id", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("TenantId", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("RowVersion", StringComparison.OrdinalIgnoreCase);
}

public sealed class FormDefinitionRegistry : IFormDefinitionRegistry
{
    private readonly IReadOnlyDictionary<string, FormDefinition> _byId;
    private readonly IEntityMetadataRegistry? _entityMetadataRegistry;
    private readonly IFormDefinitionGenerator? _generator;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, FormDefinition> _generated =
        new(StringComparer.OrdinalIgnoreCase);

    public FormDefinitionRegistry(
        IEnumerable<FormDefinition> definitions,
        IEntityMetadataRegistry? entityMetadataRegistry = null,
        IFormDefinitionGenerator? generator = null)
    {
        _byId = Build(definitions);
        _entityMetadataRegistry = entityMetadataRegistry;
        _generator = generator;
    }

    public FormDefinition? Get(string formId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formId);
        if (_byId.TryGetValue(formId, out var registered))
            return registered;

        var metadataRegistry = _entityMetadataRegistry;
        var generator = _generator;
        if (metadataRegistry is null || generator is null)
            return null;

        foreach (var entity in metadataRegistry.GetAll().Where(x => x.IsEnabled))
        {
            foreach (var purpose in GetGeneratedPurposes(entity))
            {
                var generatedId = $"{entity.Name}.{purpose.ToString().ToLowerInvariant()}";
                if (!string.Equals(generatedId, formId, StringComparison.OrdinalIgnoreCase))
                    continue;

                // Generated write actions are exposed only for explicitly declared entity capabilities.
                // The BFF performs the final UI-exposure and authorization check before returning the form.
                return _generated.GetOrAdd(
                    generatedId,
                    _ => generator.Generate(entity, purpose, GetSubmissionCapability(entity, purpose)));
            }
        }

        return null;
    }

    public FormDefinition? Get(string entityType, FormPurpose purpose) =>
        Get($"{entityType}.{purpose.ToString().ToLowerInvariant()}");

    public IReadOnlyCollection<FormDefinition> GetAll()
    {
        var result = _byId.Values.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        var metadataRegistry = _entityMetadataRegistry;
        var generator = _generator;
        if (metadataRegistry is not null && generator is not null)
        {
            foreach (var entity in metadataRegistry.GetAll().Where(x => x.IsEnabled))
            {
                foreach (var purpose in GetGeneratedPurposes(entity))
                {
                    var id = $"{entity.Name}.{purpose.ToString().ToLowerInvariant()}";
                    if (_byId.ContainsKey(id))
                        continue;
                    result[id] = _generated.GetOrAdd(id, _ => generator.Generate(entity, purpose, GetSubmissionCapability(entity, purpose)));
                }
            }
        }
        return result.Values.ToArray();
    }

    private static string? GetSubmissionCapability(EntityDefinition entity, FormPurpose purpose) =>
        purpose switch
        {
            FormPurpose.Create or FormPurpose.QuickCreate => entity.CreateCapabilityId,
            FormPurpose.Edit or FormPurpose.Supplement => entity.UpdateCapabilityId,
            _ => null
        };

    private static IReadOnlyList<FormPurpose> GetGeneratedPurposes(EntityDefinition entity) =>
        entity.CrudStrategy == EntityCrudStrategy.ReadOnly
            ? [FormPurpose.View]
            : [FormPurpose.Create, FormPurpose.Edit, FormPurpose.View];

    private static IReadOnlyDictionary<string, FormDefinition> Build(IEnumerable<FormDefinition> definitions)
    {
        var result = new Dictionary<string, FormDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in definitions)
        {
            if (string.IsNullOrWhiteSpace(definition.Id) || definition.Version < 1)
                throw new InvalidOperationException("A form definition requires an ID and a positive version.");
            if (!result.TryAdd(definition.Id, definition))
                throw new InvalidOperationException($"Form definition '{definition.Id}' is registered more than once.");
        }
        return result;
    }
}

public static class FormEngineServiceCollectionExtensions
{
    public static IServiceCollection AddFormEngine(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IFormDefinitionGenerator, DefaultFormDefinitionGenerator>();
        services.TryAddSingleton<IFormDefinitionRegistry, FormDefinitionRegistry>();
        services.TryAddSingleton<FormDefinitionPermissionFilter>();
        return services;
    }

    public static IServiceCollection AddFormDefinition(
        this IServiceCollection services,
        FormDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(definition);
        services.AddSingleton(definition);
        services.AddFormEngine();
        return services;
    }
}

namespace Aivon.Forms;

public enum FormPurpose
{
    Create = 1,
    Edit = 2,
    View = 3,
    QuickCreate = 4,
    Supplement = 5,
    Approval = 6,
    WorkflowStep = 7
}

public enum FormFieldType
{
    Text = 1,
    TextArea = 2,
    Number = 3,
    Decimal = 4,
    Currency = 5,
    Boolean = 6,
    Date = 7,
    DateTime = 8,
    Email = 9,
    Phone = 10,
    Password = 11,
    Select = 12,
    MultiSelect = 13,
    Radio = 14,
    CheckboxGroup = 15,
    EntitySelect = 16,
    TreeSelect = 17,
    DictionarySelect = 18,
    RichText = 19,
    FileUpload = 20,
    ImageUpload = 21,
    Address = 22,
    Location = 23,
    Color = 24,
    Json = 25,
    Custom = 26,
    Label = 27,
    Tag = 28,
    Status = 29,
    Link = 30,
    ImagePreview = 31,
    EntityReference = 32
}

public sealed record FormLayoutDefinition(int Columns = 2);

public sealed record FormSectionDefinition(
    string Id,
    string Title,
    int Order,
    IReadOnlyList<string> FieldNames);

public sealed record FormValidationRule(
    string Rule,
    string? Value,
    string Message);

public sealed record FormFieldOption(string Value, string Label);

public sealed record FormFieldDefinition(
    string Name,
    string Label,
    FormFieldType Type,
    string Component,
    bool Required,
    bool ReadOnly,
    bool Visible,
    bool Disabled,
    int Order,
    int? MaxLength = null,
    string? Placeholder = null,
    string? DataSource = null,
    IReadOnlyList<FormValidationRule>? ValidationRules = null,
    IReadOnlyList<FormFieldOption>? Options = null);

public sealed record FormActionDefinition(
    string Id,
    string Label,
    string ActionType,
    string? CapabilityId,
    bool RequiresConfirmation = false);

public sealed record FormDefinition(
    string Id,
    string Name,
    string Title,
    int Version,
    string EntityType,
    FormPurpose Purpose,
    FormLayoutDefinition Layout,
    IReadOnlyList<FormSectionDefinition> Sections,
    IReadOnlyList<FormFieldDefinition> Fields,
    IReadOnlyList<FormActionDefinition> Actions,
    string? SubmissionCapability = null)
{
    /// <summary>Related entity collections rendered on the entity detail view.</summary>
    public IReadOnlyList<Aivon.Metadata.EntityRelationshipDefinition> Relationships { get; init; } = [];
}

public interface IFormDefinitionGenerator
{
    FormDefinition Generate(
        Aivon.Metadata.EntityDefinition entity,
        FormPurpose purpose,
        string? submissionCapability = null);
}

public interface IFormDefinitionRegistry
{
    FormDefinition? Get(string formId);
    FormDefinition? Get(string entityType, FormPurpose purpose);
    IReadOnlyCollection<FormDefinition> GetAll();
}

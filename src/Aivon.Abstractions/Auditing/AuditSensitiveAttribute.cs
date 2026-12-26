namespace Aivon.Abstractions.Auditing;

/// <summary>
/// Prevents a property value from being persisted in row-level audit diffs.
/// The field name and the fact that it changed are still recorded.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class AuditSensitiveAttribute : Attribute;

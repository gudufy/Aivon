using Aivon.Metadata;

namespace Aivon.Crm.Metadata;

public static class CustomerMetadata
{
    public static EntityDefinition Create() => new(
        "crm.customer", "客户", 1,
        [
            new("Code", "客户编号", MetadataFieldKind.String, IsRequired: true, IsSearchable: true, MaxLength: 50),
            new("Name", "客户名称", MetadataFieldKind.String, IsRequired: true, IsSearchable: true, MaxLength: 200),
            new("ShortName", "客户简称", MetadataFieldKind.String, MaxLength: 100),
            new("Type", "客户类型", MetadataFieldKind.Enum),
            new("ContactPhone", "联系电话", MetadataFieldKind.String, MaxLength: 50),
            new("Email", "电子邮箱", MetadataFieldKind.String, MaxLength: 254),
            new("OwnerUserId", "负责人", MetadataFieldKind.Reference),
            new("Status", "状态", MetadataFieldKind.Enum)
        ]);
}

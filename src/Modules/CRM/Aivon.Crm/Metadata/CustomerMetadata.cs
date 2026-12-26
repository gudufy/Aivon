using Aivon.Metadata;

namespace Aivon.Crm.Metadata;

public static class CustomerMetadata
{
    public static EntityDefinition Create() => new(
        Name: "crm.customer",
        DisplayName: "客户",
        Version: 1,
        Fields:
        [
            new("Code", "客户编号", MetadataFieldKind.String, IsRequired: true, IsSearchable: true, IsFilterable: true, IsSortable: true, IsReadOnly: true, MaxLength: 50),
            new("Name", "客户名称", MetadataFieldKind.String, IsRequired: true, IsSearchable: true, IsFilterable: true, IsSortable: true, MaxLength: 200),
            new("ShortName", "客户简称", MetadataFieldKind.String, MaxLength: 100),
            new("Type", "客户类型", MetadataFieldKind.Enum, IsRequired: true, IsFilterable: true, IsSortable: true,
                Options: [new("1", "企业客户"), new("2", "个人客户")]),
            new("ContactPhone", "联系电话", MetadataFieldKind.String, MaxLength: 50, DataClassification: MetadataDataClassification.PersonalInformation),
            new("Email", "电子邮箱", MetadataFieldKind.String, MaxLength: 254, DataClassification: MetadataDataClassification.PersonalInformation),
            new("Address", "联系地址", MetadataFieldKind.String, MaxLength: 500, DataClassification: MetadataDataClassification.PersonalInformation),
            new("OwnerUserId", "负责人", MetadataFieldKind.Reference, ReferenceEntityId: "identity.user"),
            new("OrganizationId", "所属组织", MetadataFieldKind.Reference, ReferenceEntityId: "identity.organization"),
            new("Contacts.Name", "联系人姓名", MetadataFieldKind.String, DataClassification: MetadataDataClassification.PersonalInformation),
            new("Contacts.Phone", "联系人电话", MetadataFieldKind.String, DataClassification: MetadataDataClassification.PersonalInformation),
            new("Contacts.Email", "联系人邮箱", MetadataFieldKind.String, DataClassification: MetadataDataClassification.PersonalInformation),
            new("FollowUps.Content", "跟进内容", MetadataFieldKind.String, DataClassification: MetadataDataClassification.PersonalInformation),
            new("Status", "状态", MetadataFieldKind.Enum, IsFilterable: true, IsSortable: true,
                Options: [new("1", "正常"), new("2", "已停用")])
        ],
        Description: "CRM 客户基础资料",
        RequiredPermission: "crm.customer.view");
}

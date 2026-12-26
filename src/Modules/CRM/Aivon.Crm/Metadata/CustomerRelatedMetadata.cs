using Aivon.Metadata;

namespace Aivon.Crm.Metadata;

/// <summary>Metadata for the CRM collections exposed from a customer detail view.</summary>
public static class CustomerRelatedMetadata
{
    public static IReadOnlyList<EntityDefinition> Create() =>
    [
        new EntityDefinition(
            "crm.customer-contact",
            "客户联系人",
            1,
            [
                new("Name", "姓名", MetadataFieldKind.String, IsRequired: true, IsSearchable: true, IsFilterable: true, IsSortable: true, MaxLength: 160,
                    DataClassification: MetadataDataClassification.PersonalInformation) { IsListVisible = true },
                new("CustomerId", "所属客户", MetadataFieldKind.Reference, IsFilterable: true, IsReadOnly: true, ReferenceEntityId: "crm.customer") { IsListVisible = false },
                new("Position", "职位", MetadataFieldKind.String, MaxLength: 100),
                new("Phone", "电话", MetadataFieldKind.String, MaxLength: 50, DataClassification: MetadataDataClassification.PersonalInformation) { IsListVisible = true },
                new("Email", "邮箱", MetadataFieldKind.String, MaxLength: 254, DataClassification: MetadataDataClassification.PersonalInformation) { IsListVisible = true },
                new("IsPrimary", "主要联系人", MetadataFieldKind.Boolean, IsFilterable: true, IsSortable: true),
                new("Status", "状态", MetadataFieldKind.Enum, IsFilterable: true, IsSortable: true, IsReadOnly: true,
                    Options: [new("1", "正常"), new("2", "停用")])
            ],
            RequiredPermission: "crm.customer.view")
        {
            CrudStrategy = EntityCrudStrategy.CustomCapabilities,
            CreateCapabilityId = "crm.customer-contact.create",
            UpdateCapabilityId = "crm.customer-contact.update",
            DefaultSearchCapabilityId = "crm.customer-contact.search",
            SearchArgumentMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Name"] = "keyword",
                ["IsPrimary"] = "isPrimary",
                ["Status"] = "status",
                ["CustomerId"] = "customerId"
            }
        },
        new EntityDefinition(
            "crm.customer-follow-up",
            "客户跟进记录",
            1,
            [
                new("CustomerId", "所属客户", MetadataFieldKind.Reference, IsFilterable: true, IsReadOnly: true, ReferenceEntityId: "crm.customer") { IsListVisible = false },
                new("FollowUpType", "跟进类型", MetadataFieldKind.String, IsRequired: true, IsFilterable: true, IsSortable: true, MaxLength: 40,
                    Options:
                    [
                        new("Call", "电话"),
                        new("Visit", "拜访"),
                        new("Email", "邮件"),
                        new("Meeting", "会议"),
                        new("Other", "其他")
                    ]),
                new("Content", "跟进内容", MetadataFieldKind.String, IsRequired: true, IsSearchable: true, IsFilterable: true, MaxLength: 4000,
                    DataClassification: MetadataDataClassification.PersonalInformation) { IsListVisible = true },
                new("FollowUpAt", "跟进时间", MetadataFieldKind.DateTime, IsRequired: true, IsSortable: true),
                new("NextFollowUpAt", "下次跟进时间", MetadataFieldKind.DateTime, IsSortable: true),
                new("CreatedAt", "创建时间", MetadataFieldKind.DateTime, IsSortable: true, IsReadOnly: true)
            ],
            RequiredPermission: "crm.customer.view")
        {
            CrudStrategy = EntityCrudStrategy.CustomCapabilities,
            CreateCapabilityId = "crm.customer.follow-up.add",
            DefaultSearchCapabilityId = "crm.customer-follow-up.search",
            SearchArgumentMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["CustomerId"] = "customerId",
                ["FollowUpType"] = "followUpType",
                ["Content"] = "keyword"
            }
        },
        new EntityDefinition(
            "crm.customer-tag",
            "客户标签",
            1,
            [
                new("CustomerId", "所属客户", MetadataFieldKind.Reference, IsFilterable: true, IsReadOnly: true, ReferenceEntityId: "crm.customer") { IsListVisible = false },
                new("Code", "标签编码", MetadataFieldKind.String, IsRequired: true, IsSearchable: true, IsFilterable: true, IsSortable: true, MaxLength: 50),
                new("Name", "标签名称", MetadataFieldKind.String, IsRequired: true, IsSearchable: true, IsFilterable: true, IsSortable: true, MaxLength: 100)
            ],
            RequiredPermission: "crm.customer.view")
        {
            CrudStrategy = EntityCrudStrategy.CustomCapabilities,
            CreateCapabilityId = "crm.customer-tag.create",
            DefaultSearchCapabilityId = "crm.customer-tag.search",
            SearchArgumentMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["CustomerId"] = "customerId",
                ["Code"] = "keyword",
                ["Name"] = "keyword"
            }
        },
        new EntityDefinition(
            "crm.customer-tag-mapping",
            "客户标签关联",
            1,
            [
                new("CustomerId", "客户", MetadataFieldKind.Reference, ReferenceEntityId: "crm.customer") { IsListVisible = false },
                new("TagId", "标签", MetadataFieldKind.Reference, ReferenceEntityId: "crm.customer-tag")
            ],
            RequiredPermission: "crm.customer.view",
            IsReadOnly: true)
    ];
}

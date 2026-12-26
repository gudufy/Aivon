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
            new("OwnerUserId", "负责人", MetadataFieldKind.Reference, IsFilterable: true, ReferenceEntityId: "identity.user")
            {
                IsListVisible = true
            },
            new("OrganizationId", "所属组织", MetadataFieldKind.Reference, ReferenceEntityId: "identity.organization"),
            new("Status", "状态", MetadataFieldKind.Enum, IsFilterable: true, IsSortable: true,
                Options: [new("1", "正常"), new("2", "已停用")])
        ],
        Description: "CRM 客户基础资料",
        RequiredPermission: "crm.customer.view")
    {
        CrudStrategy = EntityCrudStrategy.CustomCapabilities,
        DefaultSearchCapabilityId = "crm.customer.search",
        DefaultDetailCapabilityId = "crm.customer.get",
        DetailIdArgumentName = "customerId",
        CreateCapabilityId = "crm.customer.create",
        UpdateCapabilityId = "crm.customer.update",
        UpdateIdArgumentName = "customerId",
        ConcurrencyFieldName = "RowVersion",
        OwnerAssignmentCapabilityId = "crm.customer.assign-owner",
        OwnerAssignmentIdArgumentName = "customerId",
        OwnerAssignmentUserArgumentName = "ownerUserId",
        OwnerAssignmentFieldName = "OwnerUserId",
        DisableCapabilityId = "crm.customer.disable",
        DisableIdArgumentName = "customerId",
        SearchArgumentMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Name"] = "keyword",
            ["Code"] = "keyword",
            ["Type"] = "type",
            ["Status"] = "status",
            ["OwnerUserId"] = "ownerUserId"
        },
        Relationships =
        [
            new(
                Name: "Contacts",
                DisplayName: "联系人",
                Kind: EntityRelationshipKind.OneToMany,
                TargetEntityId: "crm.customer-contact",
                ListCapabilityId: "crm.customer.get",
                ParentKeyField: "Id",
                ChildKeyField: "CustomerId",
                CreateCapabilityId: "crm.customer-contact.create",
                UpdateCapabilityId: "crm.customer-contact.update",
                DeleteCapabilityId: "crm.customer-contact.disable",
                Order: 0)
            {
                ResultCollectionProperty = "Contacts",
                ChildIdArgumentName = "contactId",
                QueryDefinitionId = "crm.customer-contact.default",
                ParentFilterFieldName = "CustomerId"
            },
            new(
                Name: "FollowUps",
                DisplayName: "跟进记录",
                Kind: EntityRelationshipKind.OneToMany,
                TargetEntityId: "crm.customer-follow-up",
                ListCapabilityId: "crm.customer.get",
                ParentKeyField: "Id",
                ChildKeyField: "CustomerId",
                CreateCapabilityId: "crm.customer.follow-up.add",
                IsVisible: true,
                Order: 1)
            {
                ResultCollectionProperty = "FollowUps",
                QueryDefinitionId = "crm.customer-follow-up.default",
                ParentFilterFieldName = "CustomerId"
            },
            new(
                Name: "Tags",
                DisplayName: "客户标签",
                Kind: EntityRelationshipKind.ManyToMany,
                TargetEntityId: "crm.customer-tag",
                ListCapabilityId: "crm.customer.get",
                JoinEntityId: "crm.customer-tag-mapping",
                JoinParentKeyField: "CustomerId",
                JoinChildKeyField: "TagId",
                CreateCapabilityId: "crm.customer-tag.create",
                AssociateCapabilityId: "crm.customer-tag.change",
                DisassociateCapabilityId: "crm.customer-tag.change",
                Order: 2)
            {
                ResultCollectionProperty = "Tags",
                TargetSearchCapabilityId = "crm.customer-tag.search",
                ParentIdArgumentName = "customerId",
                TargetIdArgumentName = "tagId",
                AssociationFlagArgumentName = "attach",
                QueryDefinitionId = "crm.customer-tag.default",
                ParentFilterFieldName = "CustomerId"
            }
        ]
    };
}

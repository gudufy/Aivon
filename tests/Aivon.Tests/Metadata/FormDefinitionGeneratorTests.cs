using Aivon.Crm.Metadata;
using Aivon.Forms;
using Aivon.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Metadata;

public sealed class FormDefinitionGeneratorTests
{
    [Fact]
    public void Customer_create_form_is_generated_from_entity_metadata()
    {
        var generator = new DefaultFormDefinitionGenerator();
        var form = generator.Generate(
            CustomerMetadata.Create(),
            FormPurpose.Create,
            "crm.customer.create");

        Assert.Equal("crm.customer.create", form.Id);
        Assert.Equal("新增客户", form.Title);
        Assert.Equal(1, form.Version);
        Assert.Equal("crm.customer", form.EntityType);
        Assert.Equal("crm.customer.create", form.SubmissionCapability);

        var name = Assert.Single(form.Fields, x => x.Name == "Name");
        Assert.True(name.Required);
        Assert.False(name.ReadOnly);
        Assert.Contains(name.ValidationRules!, x => x.Rule == "required");
        Assert.Contains(name.ValidationRules!, x => x.Rule == "maxLength" && x.Value == "200");

        var phone = Assert.Single(form.Fields, x => x.Name == "ContactPhone");
        Assert.Equal(FormFieldType.Phone, phone.Type);

        var email = Assert.Single(form.Fields, x => x.Name == "Email");
        Assert.Equal(FormFieldType.Email, email.Type);

        var type = Assert.Single(form.Fields, x => x.Name == "Type");
        Assert.True(type.Required);
        Assert.Equal(new[] { "企业客户", "个人客户" }, type.Options!.Select(x => x.Label).ToArray());

        var owner = Assert.Single(form.Fields, x => x.Name == "OwnerUserId");
        Assert.Equal(FormFieldType.EntitySelect, owner.Type);
        Assert.Equal("identity.user", owner.DataSource);

        Assert.DoesNotContain(form.Fields, x => x.Name == "Id" || x.Name == "TenantId" || x.Name == "RowVersion" || x.Name == "Code");
        Assert.Contains(form.Actions, x => x.CapabilityId == "crm.customer.create");

        var editForm = generator.Generate(CustomerMetadata.Create(), FormPurpose.Edit, "crm.customer.update");
        Assert.True(Assert.Single(editForm.Fields, x => x.Name == "Code").ReadOnly);
    }

    [Fact]
    public void View_form_is_read_only_and_has_no_submission_action()
    {
        var generator = new DefaultFormDefinitionGenerator();
        var form = generator.Generate(CustomerMetadata.Create(), FormPurpose.View);

        Assert.Equal("客户详情", form.Title);
        Assert.All(form.Fields, field =>
        {
            Assert.True(field.ReadOnly);
            Assert.True(field.Disabled);
        });
        Assert.Empty(form.Actions);
        Assert.Null(form.SubmissionCapability);
        Assert.Equal(
            new[] { "Contacts", "FollowUps", "Tags" },
            form.Relationships.Select(relationship => relationship.Name).ToArray());
    }

    [Fact]
    public void Form_registry_rejects_duplicate_form_ids()
    {
        var definition = new DefaultFormDefinitionGenerator().Generate(
            CustomerMetadata.Create(), FormPurpose.Create);
        var services = new ServiceCollection();
        services.AddFormDefinition(definition);
        services.AddFormDefinition(definition);
        using var provider = services.BuildServiceProvider();

        Assert.Throws<InvalidOperationException>(() =>
            provider.GetRequiredService<IFormDefinitionRegistry>());
    }
    [Fact]
    public void Form_registry_generates_create_edit_and_view_forms_on_demand()
    {
        var entity = new EntityDefinition(
            "inventory.product",
            "商品",
            1,
            [
                new EntityFieldDefinition("Name", "商品名称", MetadataFieldKind.String, IsRequired: true),
                new EntityFieldDefinition("Price", "价格", MetadataFieldKind.Decimal)
            ])
        {
            CrudStrategy = EntityCrudStrategy.StandardCrud
        };
        var services = new ServiceCollection();
        services.AddEntityMetadata(entity);
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<IFormDefinitionRegistry>();
        var create = registry.Get("inventory.product.create");
        var edit = registry.Get("inventory.product", FormPurpose.Edit);
        var view = registry.Get("inventory.product.view");

        Assert.NotNull(create);
        Assert.NotNull(edit);
        Assert.NotNull(view);
        Assert.Equal("新增商品", create.Title);
        Assert.True(Assert.Single(create.Fields, x => x.Name == "Name").Required);
        Assert.True(Assert.Single(view.Fields, x => x.Name == "Name").ReadOnly);
        Assert.Empty(create.Actions);
        Assert.Contains(registry.GetAll(), x => x.Id == "inventory.product.create");
    }

    [Fact]
    public void Form_registry_generates_submission_actions_from_entity_capabilities()
    {
        var entity = new EntityDefinition(
            "inventory.product",
            "商品",
            1,
            [new EntityFieldDefinition("Name", "商品名称", MetadataFieldKind.String, IsRequired: true)])
        {
            CrudStrategy = EntityCrudStrategy.CustomCapabilities,
            CreateCapabilityId = "inventory.product.create",
            UpdateCapabilityId = "inventory.product.update"
        };
        var services = new ServiceCollection();
        services.AddEntityMetadata(entity);
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<IFormDefinitionRegistry>();
        var create = registry.Get("inventory.product.create");
        var edit = registry.Get("inventory.product.edit");

        Assert.Equal("inventory.product.create", create!.SubmissionCapability);
        Assert.Contains(create.Actions, action => action.CapabilityId == "inventory.product.create");
        Assert.Equal("inventory.product.update", edit!.SubmissionCapability);
        Assert.Contains(edit.Actions, action => action.CapabilityId == "inventory.product.update");
    }

    [Fact]
    public void Append_only_followup_metadata_generates_a_create_form()
    {
        var services = new ServiceCollection();
        foreach (var entity in CustomerRelatedMetadata.Create())
            services.AddEntityMetadata(entity);
        using var provider = services.BuildServiceProvider();

        var form = provider.GetRequiredService<IFormDefinitionRegistry>()
            .Get("crm.customer-follow-up.create");

        Assert.NotNull(form);
        Assert.Equal("crm.customer.follow-up.add", form.SubmissionCapability);
        var followUpType = Assert.Single(form.Fields, field => field.Name == "FollowUpType");
        Assert.True(followUpType.Required);
        Assert.Equal(FormFieldType.Select, followUpType.Type);
        Assert.Equal(
            new[] { "电话", "拜访", "邮件", "会议", "其他" },
            followUpType.Options!.Select(option => option.Label).ToArray());
        Assert.Contains(form.Fields, field => field.Name == "FollowUpAt" && field.Required);
        Assert.DoesNotContain(form.Fields, field => field.Name == "CreatedAt");
    }

    [Fact]
    public void Explicit_form_definition_takes_precedence_over_generated_form()
    {
        var entity = new EntityDefinition(
            "inventory.product",
            "商品",
            1,
            [new EntityFieldDefinition("Name", "商品名称", MetadataFieldKind.String)]);
        var explicitForm = new FormDefinition(
            "inventory.product.create",
            "inventory.product.create",
            "自定义商品录入",
            2,
            "inventory.product",
            FormPurpose.Create,
            new FormLayoutDefinition(1),
            [new FormSectionDefinition("main", "录入", 0, ["Name"])],
            [new FormFieldDefinition("Name", "商品名称", FormFieldType.Text, "text",
                true, false, true, false, 0)],
            []);

        var services = new ServiceCollection();
        services.AddEntityMetadata(entity);
        services.AddFormDefinition(explicitForm);
        using var provider = services.BuildServiceProvider();

        var form = provider.GetRequiredService<IFormDefinitionRegistry>()
            .Get("inventory.product.create");

        Assert.NotNull(form);
        Assert.Equal("自定义商品录入", form.Title);
        Assert.Equal(2, form.Version);
    }

    [Fact]
    public void Form_registry_generates_only_view_form_for_read_only_entity()
    {
        var entity = new EntityDefinition(
            "audit.record",
            "审计记录",
            1,
            [new EntityFieldDefinition("Action", "操作", MetadataFieldKind.String)])
        {
            CrudStrategy = EntityCrudStrategy.ReadOnly
        };
        var services = new ServiceCollection();
        services.AddEntityMetadata(entity);
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<IFormDefinitionRegistry>();

        Assert.Null(registry.Get("audit.record.create"));
        Assert.Null(registry.Get("audit.record.edit"));
        Assert.NotNull(registry.Get("audit.record.view"));
    }

    [Fact]
    public void Permission_filter_removes_hidden_fields_and_marks_non_writable_fields_read_only()
    {
        var form = new FormDefinition(
            "crm.customer.edit", "crm.customer.edit", "编辑客户", 1, "crm.customer",
            FormPurpose.Edit, new FormLayoutDefinition(2),
            [new FormSectionDefinition("main", "基本信息", 0, ["Name", "ContactPhone", "Email"])],
            [
                new FormFieldDefinition("Name", "客户名称", FormFieldType.Text, "text", true, false, true, false, 0),
                new FormFieldDefinition("ContactPhone", "联系电话", FormFieldType.Phone, "text", false, false, true, false, 1),
                new FormFieldDefinition("Email", "电子邮箱", FormFieldType.Email, "text", false, false, true, false, 2)
            ],
            [])
        {
            Relationships =
            [
                new EntityRelationshipDefinition(
                    "Contacts", "联系人", EntityRelationshipKind.OneToMany,
                    "crm.customer-contact", "crm.customer.get",
                    ParentKeyField: "Id", ChildKeyField: "CustomerId")
                {
                    ResultCollectionProperty = "Contacts"
                },
                new EntityRelationshipDefinition(
                    "Internal", "Internal", EntityRelationshipKind.OneToMany,
                    "crm.internal", "crm.customer.get",
                    ParentKeyField: "Id", ChildKeyField: "CustomerId",
                    IsVisible: false)
                {
                    ResultCollectionProperty = "Internal"
                }
            ]
        };
        var filteredEntity = new EntityDefinition(
            "crm.customer", "客户", 1,
            [
                new EntityFieldDefinition("Name", "客户名称", MetadataFieldKind.String),
                new EntityFieldDefinition("ContactPhone", "联系电话", MetadataFieldKind.String, IsReadOnly: true)
            ])
        {
            Relationships =
            [
                new EntityRelationshipDefinition(
                    "Contacts", "联系人", EntityRelationshipKind.OneToMany,
                    "crm.customer-contact", "crm.customer.get",
                    ParentKeyField: "Id", ChildKeyField: "CustomerId")
                {
                    ResultCollectionProperty = "Contacts"
                }
            ]
        };
        var filter = new FormDefinitionPermissionFilter();

        var filtered = filter.Filter(form, filteredEntity);

        Assert.Equal(2, filtered.Fields.Count);
        Assert.Equal(new[] { "Contacts" }, filtered.Relationships.Select(x => x.Name));
        Assert.False(Assert.Single(filtered.Fields, x => x.Name == "Name").ReadOnly);
        Assert.True(Assert.Single(filtered.Fields, x => x.Name == "ContactPhone").ReadOnly);
        Assert.Equal(new[] { "Name", "ContactPhone" }, Assert.Single(filtered.Sections).FieldNames.ToArray());
    }

}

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
            []);
        var filteredEntity = new EntityDefinition(
            "crm.customer", "客户", 1,
            [
                new EntityFieldDefinition("Name", "客户名称", MetadataFieldKind.String),
                new EntityFieldDefinition("ContactPhone", "联系电话", MetadataFieldKind.String, IsReadOnly: true)
            ]);
        var filter = new FormDefinitionPermissionFilter();

        var filtered = filter.Filter(form, filteredEntity);

        Assert.Equal(2, filtered.Fields.Count);
        Assert.False(Assert.Single(filtered.Fields, x => x.Name == "Name").ReadOnly);
        Assert.True(Assert.Single(filtered.Fields, x => x.Name == "ContactPhone").ReadOnly);
        Assert.Equal(new[] { "Name", "ContactPhone" }, Assert.Single(filtered.Sections).FieldNames.ToArray());
    }

}

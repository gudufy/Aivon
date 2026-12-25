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

        var owner = Assert.Single(form.Fields, x => x.Name == "OwnerUserId");
        Assert.Equal(FormFieldType.EntitySelect, owner.Type);
        Assert.Equal("identity.user", owner.DataSource);

        Assert.DoesNotContain(form.Fields, x => x.Name == "Id" || x.Name == "TenantId" || x.Name == "RowVersion");
        Assert.Contains(form.Actions, x => x.CapabilityId == "crm.customer.create");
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
}

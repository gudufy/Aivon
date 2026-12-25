using Aivon.Crm.Metadata;
using Aivon.Metadata;
using Xunit;

namespace Aivon.Tests.Metadata;

public sealed class CustomerMetadataTests
{
    [Fact]
    public void Customer_metadata_describes_readonly_searchable_and_personal_fields()
    {
        var definition = CustomerMetadata.Create();
        Assert.Equal("crm.customer", definition.Name);
        Assert.Equal("CRM 客户基础资料", definition.Description);

        var code = Assert.Single(definition.Fields, x => x.Name == "Code");
        Assert.True(code.IsRequired);
        Assert.True(code.IsSearchable);
        Assert.True(code.IsReadOnly);

        var customerType = Assert.Single(definition.Fields, x => x.Name == "Type");
        Assert.True(customerType.IsFilterable);

        var owner = Assert.Single(definition.Fields, x => x.Name == "OwnerUserId");
        Assert.Equal("identity.user", owner.ReferenceEntityId);

        Assert.All(
            definition.Fields.Where(x => x.Name is "ContactPhone" or "Email" or "Address"),
            field => Assert.Equal(MetadataDataClassification.PersonalInformation, field.DataClassification));
    }
}

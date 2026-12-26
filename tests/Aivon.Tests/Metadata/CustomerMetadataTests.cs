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
        Assert.True(owner.IsFilterable);
        Assert.True(owner.IsListVisible);
        Assert.Equal(EntityCrudStrategy.CustomCapabilities, definition.CrudStrategy);
        Assert.Equal("crm.customer.search", definition.DefaultSearchCapabilityId);
        Assert.Equal("crm.customer.get", definition.DefaultDetailCapabilityId);
        Assert.Equal("customerId", definition.DetailIdArgumentName);
        Assert.Equal("crm.customer.create", definition.CreateCapabilityId);
        Assert.Equal("crm.customer.update", definition.UpdateCapabilityId);
        Assert.Equal("customerId", definition.UpdateIdArgumentName);
        Assert.Equal("RowVersion", definition.ConcurrencyFieldName);
        Assert.Equal("crm.customer.assign-owner", definition.OwnerAssignmentCapabilityId);
        Assert.Equal("customerId", definition.OwnerAssignmentIdArgumentName);
        Assert.Equal("ownerUserId", definition.OwnerAssignmentUserArgumentName);
        Assert.Equal("OwnerUserId", definition.OwnerAssignmentFieldName);
        Assert.Equal("crm.customer.disable", definition.DisableCapabilityId);
        Assert.Equal("customerId", definition.DisableIdArgumentName);
        Assert.Equal("crm.customer-contact.default", definition.Relationships.Single(x => x.Name == "Contacts").QueryDefinitionId);
        Assert.Equal("CustomerId", definition.Relationships.Single(x => x.Name == "Contacts").ParentFilterFieldName);
        Assert.Equal("crm.customer-follow-up.default", definition.Relationships.Single(x => x.Name == "FollowUps").QueryDefinitionId);
        Assert.Equal("CustomerId", definition.Relationships.Single(x => x.Name == "FollowUps").ParentFilterFieldName);
        Assert.Equal("crm.customer-tag.default", definition.Relationships.Single(x => x.Name == "Tags").QueryDefinitionId);
        Assert.Equal("CustomerId", definition.Relationships.Single(x => x.Name == "Tags").ParentFilterFieldName);
        Assert.Equal("keyword", definition.SearchArgumentMappings["Name"]);
        Assert.Equal("keyword", definition.SearchArgumentMappings["Code"]);
        Assert.Equal("type", definition.SearchArgumentMappings["Type"]);
        Assert.Equal("status", definition.SearchArgumentMappings["Status"]);
        Assert.Equal("ownerUserId", definition.SearchArgumentMappings["OwnerUserId"]);
        var customerQuery = new DefaultQueryDefinitionGenerator().Generate(definition);
        Assert.Contains(customerQuery.Columns, column => column.FieldName == "OwnerUserId");
        Assert.Contains(customerQuery.Filters, filter => filter.FieldName == "OwnerUserId");

        Assert.All(
            definition.Fields.Where(x => x.Name is "ContactPhone" or "Email" or "Address"),
            field => Assert.Equal(MetadataDataClassification.PersonalInformation, field.DataClassification));

        Assert.DoesNotContain(definition.Fields, field => field.Name.Contains('.'));
        var contacts = Assert.Single(definition.Relationships, relationship => relationship.Name == "Contacts");
        Assert.Equal("crm.customer-contact.default", contacts.QueryDefinitionId);
        Assert.Equal("CustomerId", contacts.ParentFilterFieldName);
        Assert.Equal(EntityRelationshipKind.OneToMany, contacts.Kind);
        Assert.Equal("CustomerId", contacts.ChildKeyField);
        Assert.Equal("crm.customer-contact.create", contacts.CreateCapabilityId);
        Assert.Equal("crm.customer-contact.update", contacts.UpdateCapabilityId);
        Assert.Equal("crm.customer-contact.disable", contacts.DeleteCapabilityId);
        Assert.Equal("contactId", contacts.ChildIdArgumentName);

        var followUps = Assert.Single(definition.Relationships, relationship => relationship.Name == "FollowUps");
        Assert.Equal("crm.customer-follow-up.default", followUps.QueryDefinitionId);
        Assert.Equal("CustomerId", followUps.ParentFilterFieldName);
        Assert.Null(followUps.UpdateCapabilityId);
        Assert.Null(followUps.DeleteCapabilityId);

        var tags = Assert.Single(definition.Relationships, relationship => relationship.Name == "Tags");
        Assert.Equal("crm.customer-tag.default", tags.QueryDefinitionId);
        Assert.Equal("CustomerId", tags.ParentFilterFieldName);
        Assert.Equal(EntityRelationshipKind.ManyToMany, tags.Kind);
        Assert.Equal("crm.customer-tag-mapping", tags.JoinEntityId);
        Assert.Equal("CustomerId", tags.JoinParentKeyField);
        Assert.Equal("TagId", tags.JoinChildKeyField);
        Assert.Equal("crm.customer-tag.change", tags.AssociateCapabilityId);
        Assert.Equal(tags.AssociateCapabilityId, tags.DisassociateCapabilityId);

        var related = CustomerRelatedMetadata.Create().ToDictionary(x => x.Name);
        var queryGenerator = new DefaultQueryDefinitionGenerator();
        var contactMetadata = related["crm.customer-contact"];
        Assert.Equal("crm.customer-contact.search", contactMetadata.DefaultSearchCapabilityId);
        Assert.Contains(queryGenerator.Generate(contactMetadata).Filters, filter => filter.FieldName == "CustomerId");
        var followUpMetadata = related["crm.customer-follow-up"];
        Assert.Equal("crm.customer-follow-up.search", followUpMetadata.DefaultSearchCapabilityId);
        Assert.Contains(queryGenerator.Generate(followUpMetadata).Filters, filter => filter.FieldName == "CustomerId");
        var tagMetadata = related["crm.customer-tag"];
        Assert.Equal("crm.customer-tag.search", tagMetadata.DefaultSearchCapabilityId);
        Assert.Contains(queryGenerator.Generate(tagMetadata).Filters, filter => filter.FieldName == "CustomerId");
        Assert.Equal("crm.customer-contact.create", related["crm.customer-contact"].CreateCapabilityId);
        Assert.Equal("crm.customer-contact.update", related["crm.customer-contact"].UpdateCapabilityId);
        Assert.Equal("crm.customer.follow-up.add", related["crm.customer-follow-up"].CreateCapabilityId);
        Assert.True(Assert.Single(related["crm.customer-follow-up"].Fields, x => x.Name == "FollowUpAt").IsRequired);
    }
}

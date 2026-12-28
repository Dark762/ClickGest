using ClickGest.Application.Features.Parties;
using Xunit;

namespace ClickGest.Application.UnitTests;
public sealed class PartyValidationTests
{
    [Fact]
    public void NameIsRequiredAndContactAndDocumentAreOptional()
    {
        var input=new PartyInput("Proveedor",null,null,null,null,null,null);
        Assert.True(PartyValidation.IsValid(input));
        Assert.False(PartyValidation.IsValid(input with {Name=" "}));
        Assert.False(PartyValidation.IsValid(input with {DocumentTypeId="NIE"}));
        Assert.False(PartyValidation.IsValid(input with {Email="no es correo"}));
        Assert.True(PartyValidation.IsValid(input with {DocumentTypeId="NIE",TaxId="X1234567L",Email="ventas@example.com"}));
    }
    [Fact]
    public void ImportsOptionalDocumentsAndRejectsDuplicateDocuments()
    {
        Assert.True(PartyCsv.Parse(PartyCsv.Header+"\nEmpresa;;;;;;;true").CanConfirm);
        var duplicate=PartyCsv.Parse(PartyCsv.Header+"\nEmpresa;NIE;X123;;;;;true\nOtra;NIE;x123;;;;;true");
        Assert.False(duplicate.CanConfirm);
        Assert.NotEmpty(duplicate.Rows[1].Errors);
    }
}

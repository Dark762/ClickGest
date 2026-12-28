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
    [Fact]
    public void DocumentDescriptionsMapToCurrentCodesAndDetectDuplicates()
    {
        DocumentType[] types=[new("NIE","Número de identidad de extranjero")];
        var label=PartyCsv.DocumentLabel(types[0],types);
        var csv=PartyCsv.Header+$"\nEmpresa;{label};X123;;;;;Sí";
        var parsed=PartyCsv.Parse(csv,types);
        Assert.True(parsed.CanConfirm);
        Assert.Equal("NIE",Assert.Single(parsed.Rows).Input!.DocumentTypeId);
        Assert.False(PartyCsv.Parse(csv+"\nOtra;NIE;X123;;;;;Sí",types).CanConfirm);
        Assert.False(PartyCsv.Parse(csv,Array.Empty<DocumentType>()).CanConfirm);
    }
    [Fact]
    public void ExcelAndCommaDelimitedFilesAreAccepted()
    {
        var csv="sep=,\nNombre,TipoDocumento,Documento,Contacto,Correo,Telefono,Direccion,Activo\nEmpresa,,,Ana,ventas@example.com,00123,\"Calle, 1\",No";
        var preview=PartyCsv.Parse(csv);
        Assert.True(preview.CanConfirm);
        var input=Assert.Single(preview.Rows).Input!;
        Assert.Equal("00123",input.Phone);
        Assert.Equal("Calle, 1",input.Address);
        Assert.False(input.IsActive);
    }
}

using System.Net.Mail;

namespace ClickGest.Domain.Parties;

/// <summary>Shared commercial contact data. Client and supplier remain distinct identities in persistence.</summary>
public sealed record PartyDetails(string? Name,string? DocumentTypeId,string? TaxId,string? ContactName,string? Email,string? Phone,string? Address)
{
    public bool IsValid=>!string.IsNullOrWhiteSpace(Name)&&Name.Trim().Length<=150&&
        Length(DocumentTypeId,10)&&Length(TaxId,20)&&
        (string.IsNullOrWhiteSpace(DocumentTypeId)||!string.IsNullOrWhiteSpace(TaxId))&&
        Length(ContactName,150)&&Length(Email,254)&&Length(Phone,40)&&Length(Address,300)&&
        (string.IsNullOrWhiteSpace(Email)||MailAddress.TryCreate(Email.Trim(),out var address)&&address.Address==Email.Trim());
    private static bool Length(string? value,int max)=>(value?.Trim().Length??0)<=max&&!(value?.Contains('\0')??false);
}

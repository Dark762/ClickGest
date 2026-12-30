using System.Net.Mail;

namespace ClickGest.Application.Features.Parties;

public static class PartyValidation
{
    public static bool IsValid(PartyInput x) => new ClickGest.Domain.Parties.PartyDetails(
        x.Name,x.DocumentTypeId,x.TaxId,x.ContactName,x.Email,x.Phone,x.Address).IsValid;
}

using ClickGest.Domain.Common;

namespace ClickGest.Domain.CommercialDocuments;

public sealed record CommercialDocument(Guid Id,decimal Total,decimal Collected,bool Returned)
{
    public decimal Pending=>Returned?0:Total-Collected;
    public bool CanCollect(decimal amount)=>!Returned&&CommercialRules.Amount(amount)&&amount<=Pending;
    public bool CanReturn=>!Returned&&Collected==0;
    public static string Series(bool isReturn,bool anonymous)=>isReturn?"DEV":anonymous?"VTA":"ALB";
}

public sealed record DocumentParty(string? Name,string? TaxId,string? Address)
{
    public string[] MissingData()=>new[]{(!CommercialRules.Text(Name,150)?"Nombre o razón social":null),
        (!CommercialRules.Text(TaxId,20)?"Identificación fiscal":null),(!CommercialRules.Text(Address,400)?"Dirección":null)}.OfType<string>().ToArray();
    public string[] MissingReceiverData(bool anonymous,string? externalReference)=>
        anonymous&&CommercialRules.Text(externalReference,150)?[]:MissingData();
}

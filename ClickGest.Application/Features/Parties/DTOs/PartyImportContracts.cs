namespace ClickGest.Application.Features.Parties;

public sealed record PartyImportRequest(string? Csv,Guid? ConfirmationId=null,string? PreviewHash=null);

public sealed record PartyImportLine(int Row,PartyInput? Input,string[] Errors);

public sealed record PartyImportPreview(string Hash,PartyImportLine[] Rows,string[] Errors)
{
    public bool CanConfirm=>Rows.Length>0&&Errors.Length==0&&Rows.All(x=>x.Input is not null&&x.Errors.Length==0);
}

public sealed record PartyImportResult(PartyImportPreview Preview,int Created,bool Replayed=false);

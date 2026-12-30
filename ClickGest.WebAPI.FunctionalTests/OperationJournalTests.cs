using App.Shared.Services;
using System.Text.Json;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class OperationJournalTests
{
    [Fact]
    public void Journal_roundtrip_keeps_operation_id_and_payload_without_credentials()
    {
        var id=Guid.NewGuid();
        var entry=JournalEntry.Create("orders","order-drafts/save",new {OperationId=id,Version=2,Lines=new[]{new {Quantity=0.85m}}},"Borrador");
        var restored=JsonSerializer.Deserialize<JournalEntry>(JsonSerializer.Serialize(entry,JournalEntry.JsonOptions),JournalEntry.JsonOptions)!;
        restored.Validate("orders");
        Assert.Equal(id,restored.OperationId);
        Assert.Equal(entry.Payload.GetRawText(),restored.Payload.GetRawText());
        Assert.Throws<InvalidOperationException>(()=>(restored with {OperationId=Guid.NewGuid()}).Validate("orders"));
    }
    [Theory]
    [InlineData("api/auth/login")]
    [InlineData("../documents")]
    [InlineData("documents/not-a-guid/collections")]
    public void Unknown_routes_cannot_enter_journal(string path)
    {
        Assert.Throws<InvalidOperationException>(()=>JournalEntry.Create("orders",path,new {OperationId=Guid.NewGuid()},"Prueba"));
    }
    [Fact]
    public void Scope_is_isolated_by_user_and_tenant_but_shared_between_operation_modules()
    {
        var user=Guid.NewGuid();var tenant=Guid.NewGuid();
        Assert.Equal(JournalEntry.Scope(user,tenant,"orders"),JournalEntry.Scope(user,tenant,"documents"));
        Assert.NotEqual(JournalEntry.Scope(user,tenant,"orders"),JournalEntry.Scope(Guid.NewGuid(),tenant,"orders"));
        Assert.NotEqual(JournalEntry.Scope(user,tenant,"orders"),JournalEntry.Scope(user,Guid.NewGuid(),"orders"));
    }
}

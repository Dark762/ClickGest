using System.Net.Http.Json;

namespace App.Shared.Services;

public class CustomerApiClient(HttpClient http)
{
    public async Task<Guid> CreateAsync(CreateCustomerRequest request)
    {
        var response = await http.PostAsJsonAsync("api/Customers", request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Guid>();
    }
}

public class CreateCustomerRequest
{
    public string FullName { get; set; } = "";
    public string TaxId { get; set; } = "";
    public string DocumentTypeId { get; set; } = "";
    public string ContactEmail { get; set; } = "";
    public string CommercialName { get; set; } = "";
    public string UserFullName { get; set; } = "";
    public string UserEmail { get; set; } = "";
    public string Password { get; set; } = "";
    public string TaxIdTenant { get; set; } = "";
    public string? LegalName { get; set; }
    public string? Address { get; set; }
    public string CountryId { get; set; } = "ES";
}

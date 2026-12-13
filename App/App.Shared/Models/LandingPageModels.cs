namespace App.Shared.Models;

public class KpiCard
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string Change { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public string IconColor { get; set; } = string.Empty;
    public string ChangeColor { get; set; } = string.Empty;
}

public class Feature
{
    public string Icon { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string IconColor { get; set; } = string.Empty;
    public string CardColor { get; set; } = string.Empty;
}

public class CountryInfo
{
    public string Flag { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class CompanyTenant
{
    public string Flag { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public class PricingPlan
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal MonthlyPrice { get; set; }
    public decimal AnnualPrice { get; set; }
    public List<string> Features { get; set; } = [];
    public string ButtonText { get; set; } = string.Empty;
    public bool IsPopular { get; set; }
}

public class FaqItem
{
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
}

namespace ClickGest.Domain.Catalog;

public static class CategoryRules
{
    public static bool ValidName(string? name)=>!string.IsNullOrWhiteSpace(name)&&name.Trim().Length<=100;
}

namespace App.Shared.Services;

/// <summary>Optional local native cache, not available in a browser.</summary>
public interface INativeCatalogCache
{
    bool Remember<T>(string context, T value, DateTimeOffset expires);
    T? Read<T>(string context) where T : class;
    void Clear();
}

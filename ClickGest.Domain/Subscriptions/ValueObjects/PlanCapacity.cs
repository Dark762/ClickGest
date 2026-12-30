namespace ClickGest.Domain.Subscriptions;

/// <summary>Capacity arithmetic only: the effective plan, active membership and counts are obtained under database locks.</summary>
public readonly record struct PlanCapacity(int? Maximum)
{
    public bool IsConfigured=>Maximum is >=0;
    public bool CanAddProducts(int used,int requested)=>IsConfigured&&used>=0&&requested>=0&&
        (Maximum==0||(long)used+requested<=Maximum!.Value);

    // Tenant/user allocation historically treats non-positive configured limits as unlimited.
    // Keep that policy during refactor; changing existing negative-limit behavior requires a separate data audit.
    public bool HasLegacySeat(int used)=>Maximum is int max&&(max<=0||used<max);
}

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Subscriptions;

public enum PlanType
{
    Inventory,
    InventoryEcommerce,
}

/// <summary>Price, grace days and limits: what a subscription copies from a plan cycle (TS-008 step 2). A limit of null is unlimited.</summary>
public sealed record PlanTerms(
    decimal Price,
    int GraceDays,
    int? MaxStaff,
    int? MaxProducts,
    int? MaxOrdersPerMonth,
    int? ApiRequestsPerMinute,
    bool Ecommerce,
    IReadOnlyList<string> Modules);

/// <summary>A plan the Super Admin offers, with at most one row per billing cycle (TS-008 step 1).</summary>
public sealed class Plan : AuditedEntity
{
    public const int MaxNameLength = 80;

    private readonly List<PlanCycle> _cycles = [];

    public Plan(string name, PlanType planType)
    {
        Name = name;
        PlanType = planType;
    }

    // For EF Core.
    private Plan()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public PlanType PlanType { get; private set; }

    /// <summary>An archived plan cannot be assigned.</summary>
    public DateTimeOffset? ArchivedAt { get; private set; }

    public IReadOnlyList<PlanCycle> Cycles => _cycles;

    public void Describe(string name, PlanType planType)
    {
        Name = name;
        PlanType = planType;
    }

    /// <summary>Makes the plan offer exactly these cycles; a cycle that stays keeps its row.</summary>
    public void Offer(IReadOnlyCollection<(BillingCycle Cycle, int TrialDays, PlanTerms Terms)> cycles)
    {
        ArgumentNullException.ThrowIfNull(cycles);
        _cycles.RemoveAll(existing => cycles.All(c => c.Cycle != existing.Cycle));
        foreach (var (cycle, trialDays, terms) in cycles)
        {
            var row = Find(cycle);
            if (row is null)
            {
                _cycles.Add(new PlanCycle(Id, cycle, trialDays, terms));
            }
            else
            {
                row.Set(trialDays, terms);
            }
        }
    }

    public PlanCycle? Find(BillingCycle cycle) => _cycles.Find(c => c.Cycle == cycle);

    public void Archive(DateTimeOffset now) => ArchivedAt ??= now;
}

public sealed class PlanCycle : AuditedEntity
{
    internal PlanCycle(Guid planId, BillingCycle cycle, int trialDays, PlanTerms terms)
    {
        PlanId = planId;
        Cycle = cycle;
        Set(trialDays, terms);
    }

    // For EF Core.
    private PlanCycle()
    {
    }

    public Guid PlanId { get; private set; }

    public BillingCycle Cycle { get; private set; }

    public decimal Price { get; private set; }

    public int TrialDays { get; private set; }

    public int GraceDays { get; private set; }

    public int? MaxStaff { get; private set; }

    public int? MaxProducts { get; private set; }

    public int? MaxOrdersPerMonth { get; private set; }

    public int? ApiRequestsPerMinute { get; private set; }

    public bool Ecommerce { get; private set; }

#pragma warning disable CA1819 // mapped to text[]
    public string[] Modules { get; private set; } = [];
#pragma warning restore CA1819

    public PlanTerms Terms => new(Price, GraceDays, MaxStaff, MaxProducts, MaxOrdersPerMonth, ApiRequestsPerMinute, Ecommerce, Modules);

    internal void Set(int trialDays, PlanTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        TrialDays = trialDays;
        Price = terms.Price;
        GraceDays = terms.GraceDays;
        MaxStaff = terms.MaxStaff;
        MaxProducts = terms.MaxProducts;
        MaxOrdersPerMonth = terms.MaxOrdersPerMonth;
        ApiRequestsPerMinute = terms.ApiRequestsPerMinute;
        Ecommerce = terms.Ecommerce;
        Modules = [.. terms.Modules];
    }
}

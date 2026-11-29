namespace Kalgee.Application.Staff;

/// <summary>Hook for the plan limits of WB-1.2.2 (BE-024).</summary>
public interface ILimitService
{
    Task EnsureCanCreateStaffAsync(CancellationToken cancellationToken);
}

/// <summary>shortcut(BE-013): no staff limit yet; upgrade when plans arrive (BE-024).</summary>
public sealed class NoPlanLimits : ILimitService
{
    public Task EnsureCanCreateStaffAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

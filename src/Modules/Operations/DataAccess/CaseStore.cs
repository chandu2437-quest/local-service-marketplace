using Marketplace.Modules.Operations.BusinessObjects;
using Marketplace.Modules.Operations.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Operations.DataAccess;

public interface ICaseStore
{
    Task<SupportCase?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SupportCase>> ListOpenedByAsync(Guid userId, int limit, CancellationToken cancellationToken);
    /// <summary>Cases for staff: those waiting longest for an answer first, resolved ones last.</summary>
    Task<IReadOnlyList<SupportCase>> ListForStaffAsync(StaffCaseQuery query, Guid staffUserId, DateTimeOffset now, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<CaseMessage>> ListMessagesAsync(Guid caseId, CancellationToken cancellationToken);
    void Add(SupportCase supportCase);
    void Add(CaseMessage message);
    /// <summary>Saves; false when someone else already has an open case for the same booking, or changed this case meanwhile.</summary>
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);
}

internal sealed class CaseStore(IMarketplaceDb db) : ICaseStore
{
    public Task<SupportCase?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<SupportCase>().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SupportCase>> ListOpenedByAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
        await db.Set<SupportCase>().AsNoTracking().Where(c => c.OpenedByUserId == userId)
            .OrderByDescending(c => c.CreatedAtUtc).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SupportCase>> ListForStaffAsync(StaffCaseQuery query, Guid staffUserId, DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        var cases = db.Set<SupportCase>().AsNoTracking();
        if (query.Status is { } status) cases = cases.Where(c => c.Status == status);
        if (query.OpenOnly) cases = cases.Where(c => c.Status != CaseStatus.Resolved);
        if (query.MineOnly) cases = cases.Where(c => c.OwnerUserId == staffUserId);
        if (query.OverdueOnly) cases = cases.Where(c => c.Status != CaseStatus.Resolved && c.FirstRespondedAtUtc == null && c.DueAtUtc <= now);
        if (query.BookingId is { } bookingId) cases = cases.Where(c => c.BookingId == bookingId);
        return await cases.OrderBy(c => c.Status == CaseStatus.Resolved).ThenBy(c => c.DueAtUtc).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CaseMessage>> ListMessagesAsync(Guid caseId, CancellationToken cancellationToken) =>
        await db.Set<CaseMessage>().AsNoTracking().Where(m => m.CaseId == caseId).OrderBy(m => m.CreatedAtUtc).ToListAsync(cancellationToken);

    public void Add(SupportCase supportCase) => db.Set<SupportCase>().Add(supportCase);

    public void Add(CaseMessage message) => db.Set<CaseMessage>().Add(message);

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || db.IsUniqueViolation(exception))
        {
            return false;
        }
    }
}

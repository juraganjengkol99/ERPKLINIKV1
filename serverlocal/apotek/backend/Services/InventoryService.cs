using Apotek.Api.Models;

namespace Apotek.Api.Services;

public static class InventoryService
{
    public static int GetAvailableStock(LocalApotekState state, string kfaCode)
    {
        state.RefreshBatches();
        return state.Batches
            .Where(b => b.Code.Equals(kfaCode, StringComparison.OrdinalIgnoreCase) && b.Qty > 0 && !b.IsExpired)
            .Sum(b => b.Qty);
    }

    public static (bool Ok, string? Error, List<(ApotekBatch Batch, int TakenQty)> Allocations) AllocateFefo(
        LocalApotekState state, string kfaCode, int qtyNeeded)
    {
        if (qtyNeeded <= 0)
            return (false, $"Jumlah harus lebih dari 0 untuk kode {kfaCode}.", []);

        state.RefreshBatches();
        var candidates = state.Batches
            .Where(b => b.Code.Equals(kfaCode, StringComparison.OrdinalIgnoreCase) && b.Qty > 0 && !b.IsExpired)
            .OrderBy(b => DateTime.TryParse(b.ExpiredDate, out var d) ? d : DateTime.MaxValue)
            .ThenBy(b => b.BatchNo)
            .ToList();

        var totalAvailable = candidates.Sum(b => b.Qty);
        if (totalAvailable < qtyNeeded)
        {
            var drugName = state.Drugs.FirstOrDefault(d => d.Code.Equals(kfaCode, StringComparison.OrdinalIgnoreCase))?.Name ?? kfaCode;
            return (false, $"Stok tidak mencukupi untuk {drugName} ({kfaCode}). Tersedia: {totalAvailable}, diminta: {qtyNeeded}.", []);
        }

        var allocations = new List<(ApotekBatch, int)>();
        var remaining = qtyNeeded;
        foreach (var batch in candidates)
        {
            if (remaining <= 0) break;
            var take = Math.Min(batch.Qty, remaining);
            allocations.Add((batch, take));
            remaining -= take;
        }

        return (true, null, allocations);
    }

    public static void CommitAllocations(
        LocalApotekState state,
        List<(ApotekBatch Batch, int TakenQty)> allocations,
        string movementType,
        string refNo,
        string actor,
        string notes)
    {
        foreach (var (batch, taken) in allocations)
        {
            batch.Qty -= taken;
            state.AddMovement(batch.Code, batch.Name, batch.BatchNo, movementType, refNo, 0, taken, batch.Qty, actor, notes);
        }
    }
}

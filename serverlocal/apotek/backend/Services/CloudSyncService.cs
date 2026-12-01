using System.Net.Http.Json;
using System.Text.Json;
using Apotek.Api.Models;

namespace Apotek.Api.Services;

public static class CloudSyncService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public static async Task<(bool Reachable, string? Error)> CheckConnectionAsync(
        IHttpClientFactory httpFactory,
        LocalApotekState state,
        object syncLock,
        string cloudApi,
        string stateFile)
    {
        var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        try
        {
            var client = httpFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(3);
            var resp = await client.GetAsync($"{cloudApi}/health");
            if (resp.IsSuccessStatusCode)
            {
                lock (syncLock)
                {
                    state.CloudReachable = true;
                    state.IsOnline = !state.SimulatedOffline;
                    state.LastConnectionCheckAt = now;
                    state.LastConnectionError = null;
                    state.Save(stateFile);
                }
                return (true, null);
            }

            var err = $"Cloud /health mengembalikan HTTP {(int)resp.StatusCode}";
            lock (syncLock)
            {
                state.CloudReachable = false;
                state.IsOnline = false;
                state.LastConnectionCheckAt = now;
                state.LastConnectionError = err;
                state.Save(stateFile);
            }
            return (false, err);
        }
        catch (Exception ex)
        {
            lock (syncLock)
            {
                state.CloudReachable = false;
                state.IsOnline = false;
                state.LastConnectionCheckAt = now;
                state.LastConnectionError = ex.Message;
                state.Save(stateFile);
            }
            return (false, ex.Message);
        }
    }

    public static async Task<object> PushOutboxAsync(
        IHttpClientFactory httpFactory,
        LocalApotekState state,
        object syncLock,
        string cloudApi,
        string stateFile,
        string? onlyItemId = null)
    {
        var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        List<LocalOutboxItem> targets;
        bool simOffline;
        lock (syncLock)
        {
            simOffline = state.SimulatedOffline;
            targets = state.SyncOutbox
                .Where(s => !s.IsLegacyUnverified && s.Status != "Tersinkron" &&
                            (string.IsNullOrWhiteSpace(onlyItemId) || s.Id.Equals(onlyItemId, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        if (simOffline)
        {
            return new { pushed = 0, accepted = 0, failed = targets.Count, synced = false, message = "Mode simulasi offline aktif. Nonaktifkan simulasi offline untuk mengirim ke Cloud." };
        }

        if (targets.Count == 0)
        {
            return new { pushed = 0, accepted = 0, failed = 0, synced = true, message = "Tidak ada antrean menunggu atau gagal untuk dikirim." };
        }

        var (reachable, connErr) = await CheckConnectionAsync(httpFactory, state, syncLock, cloudApi, stateFile);
        if (!reachable)
        {
            lock (syncLock)
            {
                foreach (var t in targets)
                {
                    t.Status = "Gagal";
                    t.RetryCount++;
                    t.LastAttemptAt = now;
                    t.LastError = $"Koneksi Cloud terputus: {connErr}";
                }
                state.LastSyncError = $"Cloud tidak dapat dijangkau: {connErr}";
                state.SyncLogs.Insert(0, new SyncLogEntry
                {
                    Id = $"LOG-{DateTime.Now:HHmmss}-{Random.Shared.Next(10, 99)}",
                    Timestamp = now,
                    Direction = "LOKAL -> CLOUD",
                    EntityType = targets.Count == 1 ? targets[0].EntityType : "Batch Sync",
                    Summary = $"Gagal kirim {targets.Count} item: Cloud tidak terjangkau",
                    Status = "Gagal",
                    ErrorMessage = connErr,
                    ItemCount = targets.Count,
                    AcceptedCount = 0
                });
                state.Save(stateFile);
            }
            return new { pushed = targets.Count, accepted = 0, failed = targets.Count, synced = false, message = $"Cloud tidak terjangkau: {connErr}" };
        }

        try
        {
            var client = httpFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(8);

            var payloadItems = targets.Select(t =>
            {
                object? parsedPayload = null;
                if (!string.IsNullOrWhiteSpace(t.PayloadJson))
                {
                    try { parsedPayload = JsonSerializer.Deserialize<JsonElement>(t.PayloadJson); } catch { parsedPayload = t.PayloadJson; }
                }
                return new
                {
                    id = t.Id,
                    idempotencyKey = t.IdempotencyKey,
                    entityId = t.EntityId,
                    entityType = t.EntityType,
                    action = t.Action,
                    summary = t.Summary,
                    amountMillions = t.AmountMillions,
                    createdAt = t.CreatedAt,
                    payload = parsedPayload
                };
            }).ToList();

            var resp = await client.PostAsJsonAsync($"{cloudApi}/sync/push", new
            {
                outletId = state.OutletId,
                outletName = state.OutletName,
                items = payloadItems
            });

            var rawBody = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
            {
                var errMsg = $"Cloud mengembalikan HTTP {(int)resp.StatusCode}: {rawBody}";
                lock (syncLock)
                {
                    foreach (var t in targets)
                    {
                        t.Status = "Gagal";
                        t.RetryCount++;
                        t.LastAttemptAt = now;
                        t.LastError = errMsg;
                    }
                    state.LastSyncError = errMsg;
                    state.SyncLogs.Insert(0, new SyncLogEntry
                    {
                        Id = $"LOG-{DateTime.Now:HHmmss}-{Random.Shared.Next(10, 99)}",
                        Timestamp = now,
                        Direction = "LOKAL -> CLOUD",
                        EntityType = targets.Count == 1 ? targets[0].EntityType : "Batch Sync",
                        Summary = $"Gagal kirim {targets.Count} item (HTTP {(int)resp.StatusCode})",
                        Status = "Gagal",
                        ErrorMessage = errMsg,
                        ItemCount = targets.Count,
                        AcceptedCount = 0
                    });
                    state.Save(stateFile);
                }
                return new { pushed = targets.Count, accepted = 0, failed = targets.Count, synced = false, message = errMsg };
            }

            // Strictly verify acceptedIds from Cloud response! Do NOT trust HTTP 200 blindly.
            var acceptedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var doc = JsonDocument.Parse(rawBody);
                if (doc.RootElement.TryGetProperty("acceptedIds", out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in arr.EnumerateArray())
                    {
                        var val = el.GetString();
                        if (!string.IsNullOrWhiteSpace(val)) acceptedSet.Add(val);
                    }
                }
            }
            catch { }

            int acceptedCount = 0;
            int failedCount = 0;
            lock (syncLock)
            {
                foreach (var t in targets)
                {
                    t.LastAttemptAt = now;
                    if (acceptedSet.Contains(t.Id) || acceptedSet.Contains(t.IdempotencyKey))
                    {
                        t.Status = "Tersinkron";
                        t.SyncedAt = now;
                        t.LastError = null;
                        acceptedCount++;
                    }
                    else
                    {
                        t.Status = "Gagal";
                        t.RetryCount++;
                        t.LastError = "Cloud merespons 200 tetapi ID item tidak dikonfirmasi pada acceptedIds.";
                        failedCount++;
                    }
                }

                if (acceptedCount > 0) state.LastSyncAt = now;
                state.LastSyncError = failedCount > 0 ? $"{failedCount} item tidak dikonfirmasi oleh Cloud." : null;
                var logStatus = failedCount == 0 ? "Berhasil" : (acceptedCount > 0 ? "Sebagian" : "Gagal");
                state.SyncLogs.Insert(0, new SyncLogEntry
                {
                    Id = $"LOG-{DateTime.Now:HHmmss}-{Random.Shared.Next(10, 99)}",
                    Timestamp = now,
                    Direction = "LOKAL -> CLOUD",
                    EntityType = targets.Count == 1 ? targets[0].EntityType : "Batch Sync",
                    Summary = $"Terkirim {acceptedCount}/{targets.Count} item ke Cloud",
                    Status = logStatus,
                    ErrorMessage = state.LastSyncError,
                    ItemCount = targets.Count,
                    AcceptedCount = acceptedCount
                });
                state.Save(stateFile);
            }

            return new
            {
                pushed = targets.Count,
                accepted = acceptedCount,
                failed = failedCount,
                synced = failedCount == 0,
                acceptedIds = acceptedSet.ToArray(),
                message = failedCount == 0
                    ? $"{acceptedCount} data berhasil dikonfirmasi & tersinkron ke Cloud."
                    : $"{acceptedCount} berhasil, {failedCount} gagal dikonfirmasi Cloud."
            };
        }
        catch (Exception ex)
        {
            lock (syncLock)
            {
                foreach (var t in targets)
                {
                    t.Status = "Gagal";
                    t.RetryCount++;
                    t.LastAttemptAt = now;
                    t.LastError = ex.Message;
                }
                state.LastSyncError = ex.Message;
                state.SyncLogs.Insert(0, new SyncLogEntry
                {
                    Id = $"LOG-{DateTime.Now:HHmmss}-{Random.Shared.Next(10, 99)}",
                    Timestamp = now,
                    Direction = "LOKAL -> CLOUD",
                    EntityType = targets.Count == 1 ? targets[0].EntityType : "Batch Sync",
                    Summary = $"Error kirim {targets.Count} item: {ex.Message}",
                    Status = "Gagal",
                    ErrorMessage = ex.Message,
                    ItemCount = targets.Count,
                    AcceptedCount = 0
                });
                state.Save(stateFile);
            }
            return new { pushed = targets.Count, accepted = 0, failed = targets.Count, synced = false, message = $"Gagal sinkronisasi: {ex.Message}" };
        }
    }

    public static async Task<object> PullFromCloudAsync(
        IHttpClientFactory httpFactory,
        LocalApotekState state,
        object syncLock,
        string cloudApi,
        string stateFile)
    {
        var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        bool simOffline;
        lock (syncLock) { simOffline = state.SimulatedOffline; }
        if (simOffline)
            return new { pulled = false, message = "Mode simulasi offline aktif." };

        try
        {
            var client = httpFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(5);
            var url = $"{cloudApi}/sync/pull?outletId={Uri.EscapeDataString(state.OutletId)}&outletName={Uri.EscapeDataString(state.OutletName)}";
            var resp = await client.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
                return new { pulled = false, message = $"Cloud /sync/pull mengembalikan HTTP {(int)resp.StatusCode}" };

            var raw = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;

            int drugsUpdated = 0;
            int usersSynced = 0;
            int transfersApplied = 0;

            lock (syncLock)
            {
                state.CloudReachable = true;
                state.IsOnline = !state.SimulatedOffline;
                state.LastConnectionCheckAt = now;
                state.LastConnectionError = null;
                state.LastPullAt = now;

                if (root.TryGetProperty("masterVersion", out var mv) && mv.TryGetInt32(out var ver))
                    state.MasterVersion = ver;

                // 1. Safely merge master inventory -> Drugs (NEVER overwrite local batches or transactions!)
                if (root.TryGetProperty("inventory", out var invArr) && invArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in invArr.EnumerateArray())
                    {
                        var code = item.TryGetProperty("code", out var cEl) ? cEl.GetString() : null;
                        var name = item.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name)) continue;

                        var catName = item.TryGetProperty("category", out var catEl) ? (catEl.GetString() ?? "Umum") : "Umum";
                        var unit = item.TryGetProperty("unit", out var uEl) ? (uEl.GetString() ?? "Tablet") : "Tablet";
                        decimal sellPrice = 0m;
                        if (item.TryGetProperty("price", out var pEl))
                        {
                            var pStr = pEl.GetString()?.Replace("Rp", "").Replace(".", "").Replace(",", "").Trim();
                            decimal.TryParse(pStr, out sellPrice);
                        }

                        var existingDrug = state.Drugs.FirstOrDefault(d => d.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
                        if (existingDrug == null)
                        {
                            var cat = state.Categories.FirstOrDefault(c => c.Name.Equals(catName, StringComparison.OrdinalIgnoreCase));
                            state.Drugs.Add(new DrugMaster
                            {
                                Code = code.Trim().ToUpperInvariant(),
                                Name = name.Trim(),
                                CategoryId = cat?.Id ?? "CAT-01",
                                CategoryName = cat?.Name ?? catName,
                                Unit = unit,
                                DosageForm = unit,
                                BuyPriceRp = sellPrice > 0 ? Math.Round(sellPrice * 0.7m, 0) : 1000m,
                                SellPriceRp = sellPrice > 0 ? sellPrice : 1500m,
                                MinStock = 50,
                                IsActive = true
                            });
                            drugsUpdated++;
                        }
                        else if (sellPrice > 0 && existingDrug.SellPriceRp != sellPrice)
                        {
                            existingDrug.SellPriceRp = sellPrice;
                            drugsUpdated++;
                        }
                    }
                }

                // 2. Safely merge outletUsers -> Users (NEVER expose or overwrite local passwords)
                if (root.TryGetProperty("outletUsers", out var uArr) && uArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var uEl in uArr.EnumerateArray())
                    {
                        var id = uEl.TryGetProperty("id", out var idP) ? idP.GetString() : null;
                        var name = uEl.TryGetProperty("name", out var nP) ? nP.GetString() : null;
                        var role = uEl.TryGetProperty("role", out var rP) ? (rP.GetString() ?? "Apoteker") : "Apoteker";
                        var status = uEl.TryGetProperty("status", out var sP) ? (sP.GetString() ?? "Aktif") : "Aktif";
                        var strSip = uEl.TryGetProperty("strSip", out var sipP) ? (sipP.GetString() ?? "-") : "-";
                        if (string.IsNullOrWhiteSpace(name)) continue;

                        var existingUser = state.Users.FirstOrDefault(u =>
                            (!string.IsNullOrWhiteSpace(id) && u.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ||
                            u.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

                        if (existingUser == null)
                        {
                            state.Users.Add(new UserOutlet
                            {
                                Id = string.IsNullOrWhiteSpace(id) ? $"USR-{Guid.NewGuid().ToString("N")[..6].ToUpper()}" : id!,
                                Name = name.Trim(),
                                Username = name.Trim().Split(' ')[0].ToLowerInvariant(),
                                Role = role,
                                Outlet = state.OutletName,
                                Status = status,
                                SyncStatus = "Tersinkron",
                                StrSip = strSip
                            });
                            usersSynced++;
                        }
                        else
                        {
                            existingUser.SyncStatus = "Tersinkron";
                        }
                    }
                }

                // 3. Idempotently apply approvedTransfers from Cloud into local Batches + Kartu Stok
                if (root.TryGetProperty("approvedTransfers", out var trfArr) && trfArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var trf in trfArr.EnumerateArray())
                    {
                        var trfId = trf.TryGetProperty("transferId", out var tIdP) ? tIdP.GetString() : null;
                        var itemCode = trf.TryGetProperty("itemCode", out var icP) ? icP.GetString() : null;
                        var itemName = trf.TryGetProperty("itemName", out var inP) ? inP.GetString() : null;
                        var batchNo = trf.TryGetProperty("batchNo", out var bP) ? bP.GetString() : null;
                        var qty = trf.TryGetProperty("qty", out var qP) && qP.TryGetInt32(out var qVal) ? qVal : 0;
                        if (string.IsNullOrWhiteSpace(trfId) || string.IsNullOrWhiteSpace(itemCode) || string.IsNullOrWhiteSpace(batchNo) || qty <= 0)
                            continue;

                        if (state.AppliedTransferIds.Contains(trfId))
                            continue; // Already applied! Idempotent guard.

                        var batch = state.Batches.FirstOrDefault(b =>
                            b.Code.Equals(itemCode, StringComparison.OrdinalIgnoreCase) &&
                            b.BatchNo.Equals(batchNo, StringComparison.OrdinalIgnoreCase));
                        if (batch != null)
                        {
                            batch.Qty += qty;
                        }
                        else
                        {
                            var d = state.Drugs.FirstOrDefault(x => x.Code.Equals(itemCode, StringComparison.OrdinalIgnoreCase));
                            batch = new ApotekBatch
                            {
                                Code = itemCode.ToUpperInvariant(),
                                Name = itemName ?? d?.Name ?? itemCode,
                                BatchNo = batchNo.ToUpperInvariant(),
                                ExpiredDate = DateTime.Today.AddYears(2).ToString("yyyy-MM-dd"),
                                Qty = qty,
                                Rack = "APT-PUSAT",
                                BuyPriceRp = d?.BuyPriceRp ?? 1000m,
                                SellPriceRp = d?.SellPriceRp ?? 1500m,
                                SupplierName = "Gudang Pusat (Transfer)"
                            };
                            batch.RefreshExpiryFlags();
                            state.Batches.Add(batch);
                        }

                        state.AppliedTransferIds.Add(trfId);
                        state.AddMovement(batch.Code, batch.Name, batch.BatchNo, "Masuk (Transfer Pusat)", trfId, qty, 0, batch.Qty, "Cloud Sync", $"Approved transfer {trfId}");
                        transfersApplied++;
                    }
                }

                // 4. Sync CentralStockRequests status list
                if (root.TryGetProperty("stockRequests", out var reqArr) && reqArr.ValueKind == JsonValueKind.Array)
                {
                    state.CentralStockRequests.Clear();
                    foreach (var rEl in reqArr.EnumerateArray())
                    {
                        state.CentralStockRequests.Add(new CentralStockRequestRecord
                        {
                            ReqId = rEl.TryGetProperty("reqId", out var p1) ? (p1.GetString() ?? "") : "",
                            Date = rEl.TryGetProperty("date", out var p2) ? (p2.GetString() ?? "") : "",
                            ItemCode = rEl.TryGetProperty("itemCode", out var p3) ? (p3.GetString() ?? "") : "",
                            ItemName = rEl.TryGetProperty("itemName", out var p4) ? (p4.GetString() ?? "") : "",
                            Qty = rEl.TryGetProperty("qty", out var p5) && p5.TryGetInt32(out var qv) ? qv : 0,
                            Status = rEl.TryGetProperty("status", out var p6) ? (p6.GetString() ?? "") : ""
                        });
                    }
                }

                if (drugsUpdated > 0 || usersSynced > 0 || transfersApplied > 0)
                {
                    state.SyncLogs.Insert(0, new SyncLogEntry
                    {
                        Id = $"LOG-{DateTime.Now:HHmmss}-{Random.Shared.Next(10, 99)}",
                        Timestamp = now,
                        Direction = "CLOUD -> LOKAL",
                        EntityType = "Pull Master & Transfer",
                        Summary = $"Pull v{state.MasterVersion}: {drugsUpdated} obat, {usersSynced} user, {transfersApplied} transfer stok",
                        Status = "Berhasil",
                        ItemCount = drugsUpdated + usersSynced + transfersApplied,
                        AcceptedCount = drugsUpdated + usersSynced + transfersApplied
                    });
                }

                state.Save(stateFile);
                return new
                {
                    pulled = true,
                    masterVersion = state.MasterVersion,
                    drugsUpdated,
                    usersSynced,
                    transfersApplied,
                    message = $"Pull selesai (Master v{state.MasterVersion}): {drugsUpdated} obat, {usersSynced} user, {transfersApplied} transfer stok."
                };
            }
        }
        catch (Exception ex)
        {
            lock (syncLock)
            {
                state.CloudReachable = false;
                state.IsOnline = false;
                state.LastConnectionCheckAt = now;
                state.LastConnectionError = ex.Message;
                state.Save(stateFile);
            }
            return new { pulled = false, message = $"Gagal pull dari Cloud: {ex.Message}" };
        }
    }
}

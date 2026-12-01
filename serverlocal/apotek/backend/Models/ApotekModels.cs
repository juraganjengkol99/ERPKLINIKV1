using System.Text.Json;

namespace Apotek.Api.Models;

public record MenuGroup(string Name, string Code, string[] Items);

public class UserOutlet
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string Username { get; set; } = "";
    public string Role { get; set; } = "Kasir";
    public string Outlet { get; set; } = "Apotek";
    public string Status { get; set; } = "Aktif";
    public string SyncStatus { get; set; } = "Tersinkron";
    public string Password { get; set; } = "123456";
    public string StrSip { get; set; } = "-";
}

public class DrugCategory
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public string CreatedAt { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");
}

public class DrugMaster
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string CategoryId { get; set; } = "";
    public string CategoryName { get; set; } = "";
    public string Unit { get; set; } = "Tablet";
    public string DosageForm { get; set; } = "Tablet";
    public decimal BuyPriceRp { get; set; }
    public decimal SellPriceRp { get; set; }
    public int MinStock { get; set; } = 50;
    public bool IsNarcotic { get; set; }
    public bool IsActive { get; set; } = true;
    public string CreatedAt { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");
}

public class ApotekBatch
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string BatchNo { get; set; } = "";
    public string ExpiredDate { get; set; } = "";
    public int Qty { get; set; }
    public string Rack { get; set; } = "APT-A1";
    public bool IsNearExpired { get; set; }
    public bool IsExpired { get; set; }
    public decimal BuyPriceRp { get; set; }
    public decimal SellPriceRp { get; set; }
    public string SupplierName { get; set; } = "Gudang Pusat";
    public string ReceivedAt { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");

    public ApotekBatch() { }

    public ApotekBatch(string code, string name, string batchNo, string expiredDate, int qty, string rack, bool isNearExpired)
    {
        Code = code;
        Name = name;
        BatchNo = batchNo;
        ExpiredDate = expiredDate;
        Qty = qty;
        Rack = rack;
        IsNearExpired = isNearExpired;
    }

    public void RefreshExpiryFlags()
    {
        if (DateTime.TryParse(ExpiredDate, out var exp))
        {
            var days = (exp.Date - DateTime.Today).TotalDays;
            IsExpired = days < 0;
            IsNearExpired = days >= 0 && days <= 90;
        }
    }
}

public class StockMovement
{
    public string Id { get; set; } = "";
    public string Timestamp { get; set; } = "";
    public string Date { get; set; } = "";
    public string KfaCode { get; set; } = "";
    public string DrugName { get; set; } = "";
    public string BatchNo { get; set; } = "";
    public string Type { get; set; } = "";
    public string RefNo { get; set; } = "";
    public int QtyIn { get; set; }
    public int QtyOut { get; set; }
    public int BalanceAfter { get; set; }
    public string Actor { get; set; } = "";
    public string Notes { get; set; } = "";
}

public class SaleItemDetail
{
    public string KfaCode { get; set; } = "";
    public string DrugName { get; set; } = "";
    public string BatchNo { get; set; } = "";
    public int Qty { get; set; }
    public decimal UnitPriceRp { get; set; }
    public decimal BuyPriceRp { get; set; }
    public decimal SubtotalRp { get; set; }
    public string Signa { get; set; } = "Sesuai petunjuk";
}

public class ApotekSale
{
    public string TrxNo { get; set; } = "";
    public string Date { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");
    public string Time { get; set; } = "";
    public string Type { get; set; } = "";
    public string Buyer { get; set; } = "";
    public string Items { get; set; } = "";
    public string Signa { get; set; } = "";
    public string DisplayTotal { get; set; } = "";
    public decimal AmountMillions { get; set; }
    public decimal SubtotalRp { get; set; }
    public decimal DiscountRp { get; set; }
    public decimal TotalRp { get; set; }
    public decimal PaidRp { get; set; }
    public decimal ChangeRp { get; set; }
    public string PaymentMethod { get; set; } = "Tunai";
    public string? PaymentReference { get; set; }
    public string Pharmacist { get; set; } = "";
    public string Status { get; set; } = "Lunas";
    public string? RxNo { get; set; }
    public string? ShiftId { get; set; }
    public string? ShiftName { get; set; }
    public List<SaleItemDetail> ItemsDetail { get; set; } = [];
}

public class SaleReturnItem
{
    public string KfaCode { get; set; } = "";
    public string DrugName { get; set; } = "";
    public string BatchNo { get; set; } = "";
    public int Qty { get; set; }
    public decimal RefundRp { get; set; }
}

public class SaleReturn
{
    public string ReturnId { get; set; } = "";
    public string TrxNo { get; set; } = "";
    public string Date { get; set; } = "";
    public string Time { get; set; } = "";
    public string BuyerName { get; set; } = "";
    public string Reason { get; set; } = "";
    public decimal RefundRp { get; set; }
    public string Pharmacist { get; set; } = "";
    public string? ShiftId { get; set; }
    public List<SaleReturnItem> Items { get; set; } = [];
}

public class ShiftScheduleConfig
{
    public string ShiftType { get; set; } = "Pagi";
    public string StartTime { get; set; } = "07:00";
    public string EndTime { get; set; } = "14:00";
}

public class CashierShift
{
    public string ShiftId { get; set; } = "";
    public string ShiftType { get; set; } = "Pagi";
    public string CashierName { get; set; } = "";
    public string OpenedAt { get; set; } = "";
    public string? ClosedAt { get; set; }
    public decimal OpeningCashRp { get; set; }
    public string Status { get; set; } = "Aktif";
    public int TotalSalesCount { get; set; }
    public int PrescriptionSalesCount { get; set; }
    public decimal PrescriptionSalesRp { get; set; }
    public int DirectSalesCount { get; set; }
    public decimal DirectSalesRp { get; set; }
    public decimal CashSalesRp { get; set; }
    public decimal NonCashSalesRp { get; set; }
    public decimal TotalReturnsRp { get; set; }
    public decimal ExpectedCashRp { get; set; }
    public decimal ActualCashRp { get; set; }
    public decimal DifferenceRp { get; set; }
    public string Notes { get; set; } = "";
}

public class CashierClosing
{
    public string ClosingId { get; set; } = "";
    public string Date { get; set; } = "";
    public string ClosedAt { get; set; } = "";
    public string CashierName { get; set; } = "";
    public string Shift { get; set; } = "Pagi";
    public decimal OpeningCashRp { get; set; }
    public int TotalSalesCount { get; set; }
    public decimal CashSalesRp { get; set; }
    public decimal NonCashSalesRp { get; set; }
    public decimal TotalReturnsRp { get; set; }
    public decimal ExpectedCashRp { get; set; }
    public decimal ActualCashRp { get; set; }
    public decimal DifferenceRp { get; set; }
    public string Notes { get; set; } = "";
}

public class PrescriptionItem
{
    public string KfaCode { get; set; } = "";
    public string DrugName { get; set; } = "";
    public string Dosage { get; set; } = "";
    public string Frequency { get; set; } = "";
    public int Qty { get; set; }
    public string Unit { get; set; } = "Tablet";
    public string Signa { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool IsCompounded { get; set; }
    public decimal UnitPriceRp { get; set; }
    public decimal SubtotalRp { get; set; }
    public int DispensedQty { get; set; }
    public string DispenseStatus { get; set; } = "Menunggu";
    public string DispenseNotes { get; set; } = "";
    public bool EtiketPrinted { get; set; }
}

public class PrescriptionOrder
{
    public string RxNo { get; set; } = "";
    public string Date { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");
    public string CreatedAt { get; set; } = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    public string PatientName { get; set; } = "";
    public string RmNumber { get; set; } = "";
    public string DoctorName { get; set; } = "";
    public string PoliName { get; set; } = "Poli Umum";
    public string PayerType { get; set; } = "Umum";
    public string Status { get; set; } = "Menunggu Telaah";
    public string TelaahNotes { get; set; } = "";
    public string Pharmacist { get; set; } = "Sari Lestari, S.Farm., Apt.";
    public bool EtiketPrinted { get; set; }
    public string? DispensedAt { get; set; }
    public string PaymentStatus { get; set; } = "Belum Dibayar";
    public string? TrxNo { get; set; }
    public string? PaidAt { get; set; }
    public string? PaymentMethod { get; set; }
    public decimal TotalRp { get; set; }
    public List<PrescriptionItem> Items { get; set; } = [];
}

public class NarcoticRegister
{
    public string RegId { get; set; } = "";
    public string Date { get; set; } = "";
    public string KfaCode { get; set; } = "KFA-93009";
    public string DrugName { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string PatientAddress { get; set; } = "";
    public string DoctorName { get; set; } = "";
    public int QtyOut { get; set; }
    public int RemainingStock { get; set; }
    public string Pharmacist { get; set; } = "";
}

public class StockOpnameRecord
{
    public string OpnameId { get; set; } = "";
    public string Date { get; set; } = "";
    public string KfaCode { get; set; } = "";
    public string DrugName { get; set; } = "";
    public string BatchNo { get; set; } = "";
    public int SystemStock { get; set; }
    public int PhysicalStock { get; set; }
    public int Difference { get; set; }
    public string Reason { get; set; } = "";
    public string Status { get; set; } = "Menunggu Persetujuan";
    public string CreatedBy { get; set; } = "";
    public string? ApprovedBy { get; set; }
    public string? ApprovedAt { get; set; }
}

public class DamagedExpiredRecord
{
    public string Id { get; set; } = "";
    public string Date { get; set; } = "";
    public string KfaCode { get; set; } = "";
    public string DrugName { get; set; } = "";
    public string BatchNo { get; set; } = "";
    public string ExpiredDate { get; set; } = "";
    public int Qty { get; set; }
    public string Condition { get; set; } = "Rusak";
    public string Reason { get; set; } = "";
    public string Actor { get; set; } = "";
}

public class AccessChangeRequest
{
    public string Id { get; set; } = "";
    public string UserName { get; set; } = "";
    public string CurrentRole { get; set; } = "";
    public string RequestedRole { get; set; } = "";
    public string Reason { get; set; } = "";
    public string Status { get; set; } = "Menunggu Approval";
    public string CreatedAt { get; set; } = "";
}

public class LocalOutboxItem
{
    public string Id { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string Action { get; set; } = "UPSERT";
    public string Summary { get; set; } = "";
    public decimal AmountMillions { get; set; }
    public string CreatedAt { get; set; } = "";
    public string Status { get; set; } = "Menunggu";
    public string? PayloadJson { get; set; }
    public int RetryCount { get; set; }
    public string? LastAttemptAt { get; set; }
    public string? SyncedAt { get; set; }
    public string? LastError { get; set; }
    public bool IsLegacyUnverified { get; set; }

    public LocalOutboxItem() { }
    public LocalOutboxItem(string id, string entityType, string summary, decimal amountMillions, string createdAt, string status)
    {
        Id = id;
        EntityType = entityType;
        Summary = summary;
        AmountMillions = amountMillions;
        CreatedAt = createdAt;
        Status = status;
    }
}

public class SyncLogEntry
{
    public string Id { get; set; } = "";
    public string Timestamp { get; set; } = "";
    public string Direction { get; set; } = "LOKAL -> CLOUD";
    public string EntityType { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Status { get; set; } = "";
    public string? ErrorMessage { get; set; }
    public int ItemCount { get; set; }
    public int AcceptedCount { get; set; }
}

public class CentralStockRequestRecord
{
    public string ReqId { get; set; } = "";
    public string Date { get; set; } = "";
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public int Qty { get; set; }
    public string Status { get; set; } = "Menunggu Approval Pusat";
}

// DTOs
public record LoginRequest(string Username, string Password);
public record CreateUserRequest(string? Name, string? Username, string? Outlet, string? Role, string? Password, string? StrSip, string? Status);
public record UpdateUserRequest(string? Name, string? Role, string? Status, string? StrSip);
public record CreateAccessRequestDto(string UserName, string CurrentRole, string RequestedRole, string Reason);
public record CategoryDto(string Name, string? Description, bool? IsActive);
public record DrugDto(string Code, string Name, string CategoryId, string Unit, string? DosageForm, decimal BuyPriceRp, decimal SellPriceRp, int MinStock, bool IsNarcotic, bool? IsActive);
public record ReceiveBatchDto(string KfaCode, string BatchNo, string ExpiredDate, int Qty, string? Rack, decimal? BuyPriceRp, decimal? SellPriceRp, string? SupplierName);
public record SaleItemDto(string KfaCode, int Qty, string? Signa);
public record ApotekSaleDto(
    string SaleType,
    string BuyerName,
    string? ItemsSummary,
    string? KfaCode,
    int Qty,
    decimal TotalRp,
    decimal? DiscountRp,
    decimal? PaidRp,
    string? PaymentMethod,
    string? PaymentReference,
    string? Signa,
    string? Pharmacist,
    string? RxNo,
    List<SaleItemDto>? Items
);
public record SaleReturnDto(string TrxNo, string Reason, string? Pharmacist, List<SaleReturnItemDto>? Items);
public record SaleReturnItemDto(string KfaCode, string? BatchNo, int Qty);
public record OpenShiftDto(string ShiftType, string CashierName, decimal OpeningCashRp, string? Notes);
public record CloseShiftDto(decimal ActualCashRp, string? Notes);
public record CashierClosingDto(string CashierName, string Shift, decimal OpeningCashRp, decimal ActualCashRp, string? Notes);
public record CreatePrescriptionDto(string PatientName, string? RmNumber, string DoctorName, string? PoliName, string? PayerType, List<PrescriptionItem> Items);
public record DispenseItemRequestDto(string KfaCode, int DispensedQty, string? Notes, bool? EtiketPrinted);
public record UpdatePrescriptionStatusDto(string Status, string? TelaahNotes, string? Pharmacist, bool? EtiketPrinted, List<DispenseItemRequestDto>? DispenseItems = null, bool AllowPartial = true);
public record NarcoticDto(string? KfaCode, string DrugName, string PatientName, string PatientAddress, string DoctorName, int QtyOut, string? Pharmacist);
public record StockOpnameDto(string KfaCode, string BatchNo, int PhysicalStock, string Reason, string? CreatedBy);
public record StockOpnameActionDto(string? ApprovedBy);
public record DamagedExpiredDto(string KfaCode, string BatchNo, int Qty, string Condition, string Reason, string? Actor);
public record ToggleOnlineDto(bool IsOnline);
public record StockRequestDto(string ItemCode, int Qty);

public class LocalApotekState
{
    public string OutletId { get; set; } = "apotek";
    public string OutletName { get; set; } = "Apotek";
    public string ActivationCode { get; set; } = "KLN-APT3-A9";
    public int MasterVersion { get; set; } = 1;
    public bool IsOnline { get; set; } = true;
    public bool SimulatedOffline { get; set; } = false;
    public bool CloudReachable { get; set; } = false;
    public string? LastConnectionCheckAt { get; set; }
    public string? LastConnectionError { get; set; }
    public string? LastSyncAt { get; set; }
    public string? LastPullAt { get; set; }
    public string? LastSyncError { get; set; }
    public decimal TodaySalesMillions { get; set; } = 0m;

    public List<UserOutlet> Users { get; set; } = [];
    public List<AccessChangeRequest> AccessRequests { get; set; } = [];
    public List<DrugCategory> Categories { get; set; } = [];
    public List<DrugMaster> Drugs { get; set; } = [];
    public List<ApotekBatch> Batches { get; set; } = [];
    public List<StockMovement> StockMovements { get; set; } = [];
    public List<ApotekSale> Sales { get; set; } = [];
    public List<SaleReturn> SaleReturns { get; set; } = [];
    public List<CashierClosing> CashierClosings { get; set; } = [];
    public List<ShiftScheduleConfig> ShiftConfigs { get; set; } = [];
    public List<CashierShift> Shifts { get; set; } = [];
    public List<PrescriptionOrder> Prescriptions { get; set; } = [];
    public List<NarcoticRegister> NarcoticRegisters { get; set; } = [];
    public List<StockOpnameRecord> StockOpnames { get; set; } = [];
    public List<DamagedExpiredRecord> DamagedExpired { get; set; } = [];
    public List<CentralStockRequestRecord> CentralStockRequests { get; set; } = [];
    public List<string> AppliedTransferIds { get; set; } = [];
    public List<LocalOutboxItem> SyncOutbox { get; set; } = [];
    public List<SyncLogEntry> SyncLogs { get; set; } = [];

    public void AddOutbox(string entityType, string summary, decimal amountMillions, string entityId = "", string action = "UPSERT", object? payload = null)
    {
        var cleanEntityId = string.IsNullOrWhiteSpace(entityId) ? Guid.NewGuid().ToString("N")[..8].ToUpper() : entityId.Trim();
        var idemKey = $"{OutletId}:{entityType}:{cleanEntityId}:{action}";

        // Prevent duplicate pending/failed outbox entry with exact same idempotencyKey
        var existing = SyncOutbox.FirstOrDefault(x =>
            !x.IsLegacyUnverified &&
            x.Status != "Tersinkron" &&
            string.Equals(x.IdempotencyKey, idemKey, StringComparison.OrdinalIgnoreCase));

        var serialized = payload != null ? JsonSerializer.Serialize(payload) : null;
        if (existing != null)
        {
            existing.Summary = summary;
            existing.AmountMillions = amountMillions;
            existing.PayloadJson = serialized;
            existing.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            existing.Status = "Menunggu";
            return;
        }

        SyncOutbox.Insert(0, new LocalOutboxItem
        {
            Id = $"SYN-{DateTime.Now:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..5].ToUpper()}",
            IdempotencyKey = idemKey,
            EntityId = cleanEntityId,
            EntityType = entityType,
            Action = action,
            Summary = summary,
            AmountMillions = amountMillions,
            CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Status = "Menunggu",
            PayloadJson = serialized
        });
    }

    public void AddMovement(string kfaCode, string drugName, string batchNo, string type, string refNo, int qtyIn, int qtyOut, int balanceAfter, string actor, string notes)
    {
        StockMovements.Insert(0, new StockMovement
        {
            Id = $"MOV-{DateTime.Now:HHmmss}-{Random.Shared.Next(10, 99)}",
            Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Date = DateTime.Now.ToString("yyyy-MM-dd"),
            KfaCode = kfaCode,
            DrugName = drugName,
            BatchNo = batchNo,
            Type = type,
            RefNo = refNo,
            QtyIn = qtyIn,
            QtyOut = qtyOut,
            BalanceAfter = balanceAfter,
            Actor = actor,
            Notes = notes
        });
    }

    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmpPath = path + ".tmp";
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(tmpPath, json);
        File.Move(tmpPath, path, overwrite: true);
    }

    public void RefreshBatches()
    {
        foreach (var b in Batches)
        {
            b.RefreshExpiryFlags();
        }
    }

    public void EnsureDefaults(string outletId, string outletName)
    {
        OutletId = string.IsNullOrWhiteSpace(OutletId) ? outletId : OutletId;
        OutletName = string.IsNullOrWhiteSpace(OutletName) ? outletName : OutletName;

        Users ??= [];
        AccessRequests ??= [];
        Categories ??= [];
        Drugs ??= [];
        Batches ??= [];
        StockMovements ??= [];
        Sales ??= [];
        SaleReturns ??= [];
        CashierClosings ??= [];
        ShiftConfigs ??= [];
        Shifts ??= [];
        Prescriptions ??= [];
        NarcoticRegisters ??= [];
        StockOpnames ??= [];
        DamagedExpired ??= [];
        CentralStockRequests ??= [];
        AppliedTransferIds ??= [];
        SyncOutbox ??= [];
        SyncLogs ??= [];

        if (Users.Count == 0)
        {
            Users.AddRange([
                new UserOutlet { Id = "USR-APT-01", Name = "Sari Lestari", Username = "sari", Role = "Apoteker Penanggung Jawab (Semua Akses)", Outlet = outletName, Status = "Aktif", SyncStatus = "Tersinkron", StrSip = "STRA-9912011" },
                new UserOutlet { Id = "USR-APT-02", Name = "Dina Kasir", Username = "dina", Role = "Kasir POS Apotek", Outlet = outletName, Status = "Aktif", SyncStatus = "Tersinkron", StrSip = "-" },
                new UserOutlet { Id = "USR-APT-03", Name = "Raka Gudang", Username = "raka", Role = "Petugas Gudang & Stok Obat", Outlet = outletName, Status = "Aktif", SyncStatus = "Tersinkron", StrSip = "-" }
            ]);
        }
        else
        {
            // Migrate existing users: fill empty Username, normalize short Role names, and ensure default users exist
            var roleMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Apoteker"] = "Apoteker Penanggung Jawab (Semua Akses)",
                ["Kasir"] = "Kasir POS Apotek",
                ["Gudang"] = "Petugas Gudang & Stok Obat"
            };
            var seedUsernames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Sari Lestari"] = "sari",
                ["Dina Kasir"] = "dina",
                ["Raka Gudang"] = "raka"
            };
            foreach (var u in Users)
            {
                if (string.IsNullOrWhiteSpace(u.Username) || seedUsernames.TryGetValue(u.Name, out var _))
                    u.Username = seedUsernames.TryGetValue(u.Name, out var seedUn) ? seedUn : u.Name.Trim().ToLower().Replace(" ", ".");
                if (roleMap.TryGetValue(u.Role, out var fullRole))
                    u.Role = fullRole;
                if (string.IsNullOrWhiteSpace(u.StrSip))
                    u.StrSip = "-";
            }
            // Ensure Sari Lestari has StrSip
            var sari = Users.FirstOrDefault(u => u.Name.Contains("Sari", StringComparison.OrdinalIgnoreCase));
            if (sari != null && sari.StrSip == "-") sari.StrSip = "STRA-9912011";
            // Add missing default users
            if (!Users.Any(u => u.Name.Contains("Raka", StringComparison.OrdinalIgnoreCase)))
                Users.Add(new UserOutlet { Id = "USR-APT-03", Name = "Raka Gudang", Username = "raka", Role = "Petugas Gudang & Stok Obat", Outlet = outletName, Status = "Aktif", SyncStatus = "Tersinkron", StrSip = "-" });
        }

        if (Categories.Count == 0)
        {
            Categories.AddRange([
                new DrugCategory { Id = "CAT-01", Name = "Antibiotik", Description = "Obat antibakteri (Resep Dokter)", IsActive = true },
                new DrugCategory { Id = "CAT-02", Name = "Analgesik & Antipiretik", Description = "Pereda nyeri dan penurun demam", IsActive = true },
                new DrugCategory { Id = "CAT-03", Name = "Vitamin & Suplemen", Description = "Obat bebas (OTC) & suplemen", IsActive = true },
                new DrugCategory { Id = "CAT-04", Name = "Narkotika & Psikotropika", Description = "Obat golongan khusus (Wajib SIPNAP)", IsActive = true }
            ]);
        }

        if (Drugs.Count == 0)
        {
            Drugs.AddRange([
                new DrugMaster { Code = "KFA-93001", Name = "Amoxicillin 500mg Kaplet", CategoryId = "CAT-01", CategoryName = "Antibiotik", Unit = "Tablet", DosageForm = "Kaplet", BuyPriceRp = 950, SellPriceRp = 1500, MinStock = 100, IsNarcotic = false },
                new DrugMaster { Code = "KFA-93002", Name = "Paracetamol 500mg Tablet", CategoryId = "CAT-02", CategoryName = "Analgesik & Antipiretik", Unit = "Tablet", DosageForm = "Tablet", BuyPriceRp = 400, SellPriceRp = 800, MinStock = 200, IsNarcotic = false },
                new DrugMaster { Code = "KFA-93003", Name = "Cefixime 100mg Kapsul", CategoryId = "CAT-01", CategoryName = "Antibiotik", Unit = "Kapsul", DosageForm = "Kapsul", BuyPriceRp = 2800, SellPriceRp = 4200, MinStock = 50, IsNarcotic = false },
                new DrugMaster { Code = "KFA-93004", Name = "Vitamin C 500mg Strip", CategoryId = "CAT-03", CategoryName = "Vitamin & Suplemen", Unit = "Strip", DosageForm = "Tablet", BuyPriceRp = 4500, SellPriceRp = 6500, MinStock = 40, IsNarcotic = false },
                new DrugMaster { Code = "KFA-93009", Name = "Codeine 10mg Tablet", CategoryId = "CAT-04", CategoryName = "Narkotika & Psikotropika", Unit = "Tablet", DosageForm = "Tablet", BuyPriceRp = 3500, SellPriceRp = 5500, MinStock = 20, IsNarcotic = true }
            ]);
        }

        foreach (var b in Batches)
        {
            var d = Drugs.FirstOrDefault(x => x.Code == b.Code);
            if (d != null)
            {
                if (b.BuyPriceRp <= 0) b.BuyPriceRp = d.BuyPriceRp;
                if (b.SellPriceRp <= 0) b.SellPriceRp = d.SellPriceRp;
            }
        }

        foreach (var s in Sales)
        {
            s.ItemsDetail ??= [];
            if (string.IsNullOrWhiteSpace(s.Date)) s.Date = DateTime.Now.ToString("yyyy-MM-dd");
            if (s.TotalRp <= 0 && s.AmountMillions > 0) s.TotalRp = s.AmountMillions * 1_000_000m;
            if (s.SubtotalRp <= 0) s.SubtotalRp = s.TotalRp;
        }

        if (Sales.Count == 0 && Math.Abs(TodaySalesMillions - 21.7m) < 0.001m)
        {
            TodaySalesMillions = 0m;
        }

        foreach (var r in SaleReturns)
        {
            r.Items ??= [];
        }

        if (ShiftConfigs.Count == 0)
        {
            ShiftConfigs.AddRange([
                new ShiftScheduleConfig { ShiftType = "Pagi", StartTime = "07:00", EndTime = "14:00" },
                new ShiftScheduleConfig { ShiftType = "Siang", StartTime = "14:00", EndTime = "21:00" },
                new ShiftScheduleConfig { ShiftType = "Malam", StartTime = "21:00", EndTime = "07:00" }
            ]);
        }

        foreach (var rx in Prescriptions)
        {
            rx.Items ??= [];
            if (string.IsNullOrWhiteSpace(rx.PaymentStatus))
                rx.PaymentStatus = string.IsNullOrWhiteSpace(rx.TrxNo) ? "Belum Dibayar" : "Lunas";
            foreach (var it in rx.Items)
            {
                var d = Drugs.FirstOrDefault(x => x.Code.Equals(it.KfaCode, StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrWhiteSpace(it.Unit)) it.Unit = d?.Unit ?? "Tablet";
                if (string.IsNullOrWhiteSpace(it.Frequency)) it.Frequency = it.Signa;
                if (it.UnitPriceRp <= 0 && d != null) it.UnitPriceRp = d.SellPriceRp;
                if (it.SubtotalRp <= 0 && !string.Equals(it.DispenseStatus, "Tidak Tersedia", StringComparison.OrdinalIgnoreCase))
                    it.SubtotalRp = it.UnitPriceRp * (it.DispensedQty > 0 ? it.DispensedQty : it.Qty);
                if (string.IsNullOrWhiteSpace(it.DispenseStatus))
                {
                    if (rx.Status == "Diserahkan")
                    {
                        it.DispensedQty = it.DispensedQty > 0 ? it.DispensedQty : it.Qty;
                        it.DispenseStatus = "Diserahkan";
                        it.EtiketPrinted = rx.EtiketPrinted;
                    }
                    else
                    {
                        it.DispenseStatus = "Menunggu";
                    }
                }
            }
            if (rx.TotalRp <= 0 && rx.Items.Count > 0)
            {
                rx.TotalRp = rx.Items.Sum(it => it.SubtotalRp);
            }
        }

        foreach (var ob in SyncOutbox)
        {
            if (ob.Status == "Tersinkron" && string.IsNullOrEmpty(ob.SyncedAt) && string.IsNullOrEmpty(ob.IdempotencyKey))
            {
                ob.IsLegacyUnverified = true;
            }
            if (string.IsNullOrWhiteSpace(ob.EntityId))
                ob.EntityId = ob.Id;
            if (string.IsNullOrWhiteSpace(ob.IdempotencyKey) && !ob.IsLegacyUnverified)
                ob.IdempotencyKey = $"{OutletId}:{ob.EntityType}:{ob.EntityId}:{ob.Action}";
        }

        RefreshBatches();
    }

    public static LocalApotekState LoadOrCreate(string path, string outletId, string outletName)
    {
        LocalApotekState? state = null;
        if (File.Exists(path))
        {
            try
            {
                state = JsonSerializer.Deserialize<LocalApotekState>(File.ReadAllText(path), new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch
            {
                // Backup corrupt file instead of silently losing it
                var backupCorrupt = path + $".corrupt.{DateTime.Now:yyyyMMddHHmmss}";
                try { File.Copy(path, backupCorrupt, true); } catch { }
                state = null;
            }
        }
        else
        {
            var dir = Path.GetDirectoryName(path);
            var seedPath = string.IsNullOrEmpty(dir) ? "" : Path.Combine(dir, "local_state.seed.json");
            if (!string.IsNullOrEmpty(seedPath) && File.Exists(seedPath))
            {
                try
                {
                    state = JsonSerializer.Deserialize<LocalApotekState>(File.ReadAllText(seedPath), new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                }
                catch
                {
                    state = null;
                }
            }
        }

        state ??= new LocalApotekState();
        state.EnsureDefaults(outletId, outletName);
        state.Save(path);
        return state;
    }
}

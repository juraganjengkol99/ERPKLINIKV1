using System.Text;
using Apotek.Api.Models;
using Apotek.Api.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddHttpClient();

var app = builder.Build();
app.UseCors();

const string OutletId = "apotek";
const string OutletName = "Apotek";
var CloudApi = builder.Configuration["CloudApi"] ?? "http://localhost:5180/api";

var dataDir = Path.Combine(app.Environment.ContentRootPath, "Data");
Directory.CreateDirectory(dataDir);
var stateFile = Path.Combine(dataDir, "local_state.json");
var syncLock = new object();
var state = LocalApotekState.LoadOrCreate(stateFile, OutletId, OutletName);

var menuGroups = new List<MenuGroup>
{
    new("Dashboard Outlet", "DB", ["Ringkasan Hari Ini", "Status Koneksi", "Antrean Sinkronisasi"]),
    new("Penjualan", "PJ", ["Resep", "Penjualan Bebas (OTC)", "Retur Penjualan", "Cek Stok Cepat"]),
    new("Kasir", "KS", ["Buka Shift", "Transaksi", "Tutup Kasir"]),
    new("Pelayanan Farmasi", "FA", ["Telaah Resep", "Peracikan", "Etiket & Info Obat", "Narkotika/Psikotropika"]),
    new("Stok Obat", "SO", ["Master Obat", "Kategori Obat", "Stok per Batch", "Penerimaan Barang", "Permintaan ke Pusat", "Mutasi & Opname", "Obat Rusak/Expired"]),
    new("Integrasi", "IT", ["SATUSEHAT Medication", "BPJS PRB"]),
    new("Laporan Apotek", "LA", ["Penjualan", "Laporan Shift & Harian", "Stok", "Laba", "Narkotika/Psikotropika", "Obat Terlaris"]),
    new("Sinkronisasi", "SY", ["Status Sinkron Cloud", "Log Sinkronisasi", "Sinkron Manual", "Data Tertunda Offline"]),
    new("Pengguna Outlet", "PO", ["Daftar User Outlet", "Permintaan Perubahan Akses"]),
    new("Pengaturan Lokal", "PL", ["Profil Outlet", "Printer & Perangkat", "Backup Lokal", "Versi & Lisensi"])
};

// --- HEALTH, INFO, MENU, DASHBOARD, STATE ---
app.MapGet("/api/health", () => Results.Ok(new { status = "ok", outlet = OutletId, isOnline = state.IsOnline }));

app.MapGet("/api/outlet-info", () => new
{
    brand = "Klinik Group",
    subtitle = $"Server lokal · {OutletName}",
    outletId = OutletId,
    outletName = OutletName,
    outletType = "apotek",
    outletLabel = "Apotek",
    connectionText = state.IsOnline ? "Terhubung ke VPS" : "Mode Offline (Lokal)",
    connectionStatus = state.IsOnline ? "ok" : "bad",
    masterVersion = state.MasterVersion,
    activationCode = state.ActivationCode
});

app.MapGet("/api/menu", () => menuGroups);

app.MapGet("/api/state", () =>
{
    lock (syncLock)
    {
        state.RefreshBatches();
        return Results.Ok(state);
    }
});

app.MapGet("/api/dashboard", () =>
{
    lock (syncLock)
    {
        state.RefreshBatches();
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        var todaySalesCount = state.Sales.Count(s => s.Date == today || string.IsNullOrEmpty(s.Date));
        var lowStockCount = state.Drugs.Count(d => d.IsActive && InventoryService.GetAvailableStock(state, d.Code) <= d.MinStock);
        var nearOrExpiredCount = state.Batches.Count(b => b.Qty > 0 && (b.IsNearExpired || b.IsExpired));

        return Results.Ok(new
        {
            stats = new[]
            {
                new { label = "Transaksi hari ini", value = todaySalesCount.ToString() },
                new { label = "Penjualan", value = $"Rp {state.TodaySalesMillions:0.0} jt".Replace('.', ',') },
                new { label = "Obat hampir/sudah expired", value = nearOrExpiredCount.ToString() },
                new { label = "Antre sinkron", value = state.SyncOutbox.Count(s => !s.IsLegacyUnverified && s.Status != "Tersinkron").ToString() }
            },
            lowStockCount,
            pendingPrescriptions = state.Prescriptions.Count(p => p.Status != "Diserahkan" && p.Status != "Ditolak"),
            connections = new[]
            {
                new { name = "Internet", status = state.IsOnline ? "ok" : "bad", label = state.IsOnline ? "Normal" : "Terputus" },
                new { name = "VPS pusat", status = state.IsOnline ? "ok" : "warn", label = state.IsOnline ? "Terhubung" : "Antre Lokal" },
                new { name = "SATUSEHAT", status = state.IsOnline ? "ok" : "warn", label = state.IsOnline ? "Siap" : "Antre FHIR" },
                new { name = "BPJS PRB", status = state.IsOnline ? "ok" : "warn", label = state.IsOnline ? "Siap" : "Offline" }
            },
            offlineMessage = "Semua menu tetap berjalan. Data disimpan di server lokal (JSON atomik) dan dikirim otomatis saat internet kembali."
        });
    }
});

// --- AUTH & USERS ---
app.MapPost("/api/auth/login", (LoginRequest req) =>
{
    lock (syncLock)
    {
        var user = state.Users.FirstOrDefault(u =>
            (u.Username.Equals(req.Username, StringComparison.OrdinalIgnoreCase) ||
             u.Name.Equals(req.Username, StringComparison.OrdinalIgnoreCase)) &&
            u.Status == "Aktif");
        if (user == null || user.Password != req.Password)
            return Results.Json(new { success = false, message = "Username atau password tidak valid." }, statusCode: 401);

        return Results.Ok(new { success = true, user = new { user.Id, user.Name, user.Username, user.Role, user.Outlet, user.Status } });
    }
});

app.MapGet("/api/users", () => { lock (syncLock) { return Results.Ok(state.Users); } });

app.MapPost("/api/users", (HttpContext ctx, CreateUserRequest req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.Name)) return Results.BadRequest(new { message = "Nama pengguna wajib diisi." });

    lock (syncLock)
    {
        if (state.Users.Any(u => u.Name.Equals(req.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            return Results.BadRequest(new { message = "Pengguna dengan nama tersebut sudah ada." });

        var u = new UserOutlet
        {
            Id = $"USR-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
            Name = req.Name.Trim(),
            Username = string.IsNullOrWhiteSpace(req.Username) ? req.Name.Trim().ToLower().Replace(" ", ".") : req.Username.Trim(),
            Role = string.IsNullOrWhiteSpace(req.Role) ? AuthService.RoleKasir : req.Role.Trim(),
            Outlet = OutletName,
            Status = string.IsNullOrWhiteSpace(req.Status) ? "Aktif" : req.Status.Trim(),
            SyncStatus = state.IsOnline ? "Tersinkron" : "Menunggu (offline)",
            Password = string.IsNullOrWhiteSpace(req.Password) ? "123456" : req.Password,
            StrSip = string.IsNullOrWhiteSpace(req.StrSip) ? "-" : req.StrSip.Trim()
        };
        state.Users.Add(u);
        state.AddOutbox("Pengguna Outlet", $"Tambah user {u.Name} ({u.Role})", 0m, u.Id, "CREATE",
            new { u.Id, u.Name, u.Username, u.Role, u.Outlet, u.Status, u.StrSip });
        state.Save(stateFile);
        return Results.Ok(u);
    }
});

app.MapPut("/api/users/{name}", (HttpContext ctx, string name, UpdateUserRequest req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker) is { } denied) return denied;
    lock (syncLock)
    {
        var u = state.Users.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || x.Id.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (u == null) return Results.NotFound(new { message = "Pengguna tidak ditemukan." });
        if (!string.IsNullOrWhiteSpace(req.Name)) u.Name = req.Name.Trim();
        if (!string.IsNullOrWhiteSpace(req.Role)) u.Role = req.Role.Trim();
        if (!string.IsNullOrWhiteSpace(req.Status)) u.Status = req.Status.Trim();
        if (!string.IsNullOrWhiteSpace(req.StrSip)) u.StrSip = req.StrSip.Trim();
        state.AddOutbox("Pengguna Outlet", $"Update user {u.Name} ({u.Role} · {u.Status})", 0m, u.Id, "UPDATE",
            new { u.Id, u.Name, u.Username, u.Role, u.Outlet, u.Status, u.StrSip });
        state.Save(stateFile);
        return Results.Ok(u);
    }
});

app.MapDelete("/api/users/{name}", (HttpContext ctx, string name) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker) is { } denied) return denied;
    lock (syncLock)
    {
        var existing = state.Users.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || x.Id.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing == null) return Results.NotFound(new { message = "Pengguna tidak ditemukan." });
        state.Users.Remove(existing);
        state.AddOutbox("Pengguna Outlet", $"Hapus user {existing.Name}", 0m, existing.Id, "DELETE", new { existing.Id, existing.Name });
        state.Save(stateFile);
        return Results.Ok(new { deleted = true });
    }
});

app.MapGet("/api/access-requests", () => { lock (syncLock) { return Results.Ok(state.AccessRequests); } });

app.MapPost("/api/access-requests", (CreateAccessRequestDto req) =>
{
    if (string.IsNullOrWhiteSpace(req.UserName) || string.IsNullOrWhiteSpace(req.RequestedRole))
        return Results.BadRequest(new { message = "Nama user dan role tujuan wajib diisi." });

    lock (syncLock)
    {
        var item = new AccessChangeRequest
        {
            Id = $"ACC-{DateTime.Now:HHmmss}",
            UserName = req.UserName.Trim(),
            CurrentRole = req.CurrentRole.Trim(),
            RequestedRole = req.RequestedRole.Trim(),
            Reason = req.Reason?.Trim() ?? "-",
            Status = "Menunggu Approval",
            CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
        };
        state.AccessRequests.Insert(0, item);
        state.AddOutbox("Permintaan Akses", $"{item.Id} {item.UserName}: {item.CurrentRole} -> {item.RequestedRole}", 0m, item.Id, "CREATE", item);
        state.Save(stateFile);
        return Results.Ok(item);
    }
});

// --- CATEGORIES CRUD ---
app.MapGet("/api/categories", () => { lock (syncLock) { return Results.Ok(state.Categories); } });

app.MapPost("/api/categories", (HttpContext ctx, CategoryDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleGudang) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.Name)) return Results.BadRequest(new { message = "Nama kategori wajib diisi." });

    lock (syncLock)
    {
        if (state.Categories.Any(c => c.Name.Equals(req.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            return Results.BadRequest(new { message = "Kategori dengan nama tersebut sudah ada." });

        var cat = new DrugCategory
        {
            Id = $"CAT-{state.Categories.Count + 1:00}-{Random.Shared.Next(10, 99)}",
            Name = req.Name.Trim(),
            Description = req.Description?.Trim() ?? "",
            IsActive = req.IsActive ?? true,
            CreatedAt = DateTime.Now.ToString("yyyy-MM-dd")
        };
        state.Categories.Add(cat);
        state.AddOutbox("Kategori Obat", $"Tambah kategori {cat.Name}", 0m, cat.Id, "CREATE", cat);
        state.Save(stateFile);
        return Results.Ok(cat);
    }
});

app.MapPut("/api/categories/{id}", (HttpContext ctx, string id, CategoryDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleGudang) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.Name)) return Results.BadRequest(new { message = "Nama kategori wajib diisi." });

    lock (syncLock)
    {
        var cat = state.Categories.FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (cat == null) return Results.NotFound(new { message = "Kategori tidak ditemukan." });
        cat.Name = req.Name.Trim();
        cat.Description = req.Description?.Trim() ?? cat.Description;
        if (req.IsActive.HasValue) cat.IsActive = req.IsActive.Value;
        foreach (var d in state.Drugs.Where(d => d.CategoryId == cat.Id)) d.CategoryName = cat.Name;
        state.AddOutbox("Kategori Obat", $"Update kategori {cat.Name}", 0m, cat.Id, "UPDATE", cat);
        state.Save(stateFile);
        return Results.Ok(cat);
    }
});

app.MapDelete("/api/categories/{id}", (HttpContext ctx, string id) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleGudang) is { } denied) return denied;
    lock (syncLock)
    {
        if (state.Drugs.Any(d => d.CategoryId.Equals(id, StringComparison.OrdinalIgnoreCase)))
            return Results.BadRequest(new { message = "Kategori masih digunakan oleh master obat." });
        var removed = state.Categories.RemoveAll(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (removed == 0) return Results.NotFound(new { message = "Kategori tidak ditemukan." });
        state.AddOutbox("Kategori Obat", $"Hapus kategori {id}", 0m, id, "DELETE", new { id });
        state.Save(stateFile);
        return Results.Ok(new { deleted = true });
    }
});

// --- MASTER DRUGS CRUD ---
app.MapGet("/api/drugs", () =>
{
    lock (syncLock)
    {
        state.RefreshBatches();
        var list = state.Drugs.Select(d => new
        {
            d.Code,
            d.Name,
            d.CategoryId,
            d.CategoryName,
            d.Unit,
            d.DosageForm,
            d.BuyPriceRp,
            d.SellPriceRp,
            d.MinStock,
            d.IsNarcotic,
            d.IsActive,
            d.CreatedAt,
            totalStock = InventoryService.GetAvailableStock(state, d.Code)
        });
        return Results.Ok(list);
    }
});

app.MapPost("/api/drugs", (HttpContext ctx, DrugDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleGudang) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name))
        return Results.BadRequest(new { message = "Kode KFA dan nama obat wajib diisi." });
    if (req.SellPriceRp < 0 || req.BuyPriceRp < 0 || req.MinStock < 0)
        return Results.BadRequest(new { message = "Harga dan stok minimum tidak boleh negatif." });

    lock (syncLock)
    {
        if (state.Drugs.Any(d => d.Code.Equals(req.Code.Trim(), StringComparison.OrdinalIgnoreCase)))
            return Results.BadRequest(new { message = $"Obat dengan kode {req.Code} sudah terdaftar." });

        var cat = state.Categories.FirstOrDefault(c => c.Id.Equals(req.CategoryId, StringComparison.OrdinalIgnoreCase));
        var drug = new DrugMaster
        {
            Code = req.Code.Trim().ToUpperInvariant(),
            Name = req.Name.Trim(),
            CategoryId = cat?.Id ?? req.CategoryId,
            CategoryName = cat?.Name ?? "Umum",
            Unit = string.IsNullOrWhiteSpace(req.Unit) ? "Tablet" : req.Unit.Trim(),
            DosageForm = string.IsNullOrWhiteSpace(req.DosageForm) ? "Tablet" : req.DosageForm.Trim(),
            BuyPriceRp = req.BuyPriceRp,
            SellPriceRp = req.SellPriceRp,
            MinStock = req.MinStock,
            IsNarcotic = req.IsNarcotic,
            IsActive = req.IsActive ?? true,
            CreatedAt = DateTime.Now.ToString("yyyy-MM-dd")
        };
        state.Drugs.Add(drug);
        state.AddOutbox("Master Obat", $"Tambah obat {drug.Code} - {drug.Name}", 0m, drug.Code, "CREATE", drug);
        state.Save(stateFile);
        return Results.Ok(drug);
    }
});

app.MapPut("/api/drugs/{code}", (HttpContext ctx, string code, DrugDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleGudang) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.Name)) return Results.BadRequest(new { message = "Nama obat wajib diisi." });
    if (req.SellPriceRp < 0 || req.BuyPriceRp < 0) return Results.BadRequest(new { message = "Harga tidak boleh negatif." });

    lock (syncLock)
    {
        var drug = state.Drugs.FirstOrDefault(d => d.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
        if (drug == null) return Results.NotFound(new { message = "Obat tidak ditemukan." });
        var cat = state.Categories.FirstOrDefault(c => c.Id.Equals(req.CategoryId, StringComparison.OrdinalIgnoreCase));

        drug.Name = req.Name.Trim();
        drug.CategoryId = cat?.Id ?? req.CategoryId;
        drug.CategoryName = cat?.Name ?? drug.CategoryName;
        drug.Unit = string.IsNullOrWhiteSpace(req.Unit) ? drug.Unit : req.Unit.Trim();
        drug.DosageForm = string.IsNullOrWhiteSpace(req.DosageForm) ? drug.DosageForm : req.DosageForm.Trim();
        drug.BuyPriceRp = req.BuyPriceRp;
        drug.SellPriceRp = req.SellPriceRp;
        drug.MinStock = req.MinStock;
        drug.IsNarcotic = req.IsNarcotic;
        if (req.IsActive.HasValue) drug.IsActive = req.IsActive.Value;

        foreach (var b in state.Batches.Where(b => b.Code.Equals(code, StringComparison.OrdinalIgnoreCase)))
        {
            b.Name = drug.Name;
            b.BuyPriceRp = drug.BuyPriceRp;
            b.SellPriceRp = drug.SellPriceRp;
        }

        state.AddOutbox("Master Obat", $"Update obat {drug.Code} - {drug.Name}", 0m, drug.Code, "UPDATE", drug);
        state.Save(stateFile);
        return Results.Ok(drug);
    }
});

app.MapDelete("/api/drugs/{code}", (HttpContext ctx, string code) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleGudang) is { } denied) return denied;
    lock (syncLock)
    {
        if (state.Batches.Any(b => b.Code.Equals(code, StringComparison.OrdinalIgnoreCase) && b.Qty > 0))
            return Results.BadRequest(new { message = "Obat masih memiliki stok batch aktif (> 0). Kosongkan stok terlebih dahulu." });
        var removed = state.Drugs.RemoveAll(d => d.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
        if (removed == 0) return Results.NotFound(new { message = "Obat tidak ditemukan." });
        state.AddOutbox("Master Obat", $"Hapus obat {code.ToUpperInvariant()}", 0m, code.ToUpperInvariant(), "DELETE", new { code = code.ToUpperInvariant() });
        state.Save(stateFile);
        return Results.Ok(new { deleted = true });
    }
});

// --- BATCHES, RECEIVING & STOCK MOVEMENTS ---
app.MapGet("/api/batches", () =>
{
    lock (syncLock)
    {
        state.RefreshBatches();
        var ordered = state.Batches
            .OrderBy(b => DateTime.TryParse(b.ExpiredDate, out var d) ? d : DateTime.MaxValue)
            .ToList();
        return Results.Ok(ordered);
    }
});

app.MapPost("/api/batches/receive", (HttpContext ctx, ReceiveBatchDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleGudang) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.KfaCode) || string.IsNullOrWhiteSpace(req.BatchNo) || string.IsNullOrWhiteSpace(req.ExpiredDate))
        return Results.BadRequest(new { message = "Kode KFA, Nomor Batch, dan Tanggal Expired wajib diisi." });
    if (req.Qty <= 0)
        return Results.BadRequest(new { message = "Jumlah penerimaan harus lebih dari 0." });
    if (!DateTime.TryParse(req.ExpiredDate, out _))
        return Results.BadRequest(new { message = "Format tanggal expired tidak valid (gunakan YYYY-MM-DD)." });

    lock (syncLock)
    {
        var drug = state.Drugs.FirstOrDefault(d => d.Code.Equals(req.KfaCode.Trim(), StringComparison.OrdinalIgnoreCase));
        if (drug == null)
            return Results.NotFound(new { message = $"Master obat {req.KfaCode} tidak ditemukan." });

        var existing = state.Batches.FirstOrDefault(b =>
            b.Code.Equals(drug.Code, StringComparison.OrdinalIgnoreCase) &&
            b.BatchNo.Equals(req.BatchNo.Trim(), StringComparison.OrdinalIgnoreCase));

        ApotekBatch target;
        if (existing != null)
        {
            existing.Qty += req.Qty;
            existing.ExpiredDate = req.ExpiredDate.Trim();
            if (!string.IsNullOrWhiteSpace(req.Rack)) existing.Rack = req.Rack.Trim();
            if (req.BuyPriceRp.HasValue && req.BuyPriceRp > 0) existing.BuyPriceRp = req.BuyPriceRp.Value;
            if (req.SellPriceRp.HasValue && req.SellPriceRp > 0) existing.SellPriceRp = req.SellPriceRp.Value;
            target = existing;
        }
        else
        {
            target = new ApotekBatch
            {
                Id = $"BCH-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
                Code = drug.Code,
                Name = drug.Name,
                BatchNo = req.BatchNo.Trim().ToUpperInvariant(),
                ExpiredDate = req.ExpiredDate.Trim(),
                Qty = req.Qty,
                Rack = string.IsNullOrWhiteSpace(req.Rack) ? "APT-A1" : req.Rack.Trim().ToUpperInvariant(),
                BuyPriceRp = req.BuyPriceRp is > 0 ? req.BuyPriceRp.Value : drug.BuyPriceRp,
                SellPriceRp = req.SellPriceRp is > 0 ? req.SellPriceRp.Value : drug.SellPriceRp,
                SupplierName = string.IsNullOrWhiteSpace(req.SupplierName) ? "Gudang Pusat" : req.SupplierName.Trim(),
                ReceivedAt = DateTime.Now.ToString("yyyy-MM-dd")
            };
            state.Batches.Add(target);
        }

        target.RefreshExpiryFlags();
        var refNo = $"RCV-{DateTime.Now:yyyyMMdd}-{Random.Shared.Next(100, 999)}";
        state.AddMovement(target.Code, target.Name, target.BatchNo, "Masuk (Penerimaan)", refNo, req.Qty, 0, target.Qty, AuthService.GetRole(ctx), $"Supplier: {target.SupplierName}");
        state.AddOutbox("Penerimaan Barang", $"{refNo} - {target.Name} Batch {target.BatchNo} (+{req.Qty})", 0m, refNo, "RECEIVE", new { refNo, target.Code, target.Name, target.BatchNo, target.ExpiredDate, qtyReceived = req.Qty, target.Qty, target.Rack, target.SupplierName });
        state.Save(stateFile);
        return Results.Ok(target);
    }
});

app.MapGet("/api/stock-movements", (string? kfaCode) =>
{
    lock (syncLock)
    {
        var q = state.StockMovements.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(kfaCode))
            q = q.Where(m => m.KfaCode.Equals(kfaCode, StringComparison.OrdinalIgnoreCase));
        return Results.Ok(q.ToList());
    }
});

// --- POS SALES, MULTI-ITEM, FEFO, DETAIL, RETURNS, CLOSING ---
app.MapGet("/api/pos/sales", () => { lock (syncLock) { return Results.Ok(state.Sales); } });

app.MapGet("/api/pos/sales/{trxNo}", (string trxNo) =>
{
    lock (syncLock)
    {
        var sale = state.Sales.FirstOrDefault(s => s.TrxNo.Equals(trxNo, StringComparison.OrdinalIgnoreCase));
        return sale == null ? Results.NotFound(new { message = "Transaksi tidak ditemukan." }) : Results.Ok(sale);
    }
});

app.MapPost("/api/pos/sale", (HttpContext ctx, ApotekSaleDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleKasir) is { } denied) return denied;

    lock (syncLock)
    {
        var activeShift = state.Shifts.FirstOrDefault(s => s.Status == "Aktif");
        if (activeShift == null)
            return Results.BadRequest(new { message = "Kasir wajib membuka shift terlebih dahulu sebelum melakukan transaksi." });

        var paymentMethod = string.IsNullOrWhiteSpace(req.PaymentMethod) ? "Tunai" : req.PaymentMethod.Trim();
        if (!paymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(req.PaymentReference))
            return Results.BadRequest(new { message = "Referensi pembayaran wajib diisi untuk metode non-tunai." });

        PrescriptionOrder? linkedRx = null;
        if (!string.IsNullOrWhiteSpace(req.RxNo))
        {
            linkedRx = state.Prescriptions.FirstOrDefault(p => p.RxNo.Equals(req.RxNo.Trim(), StringComparison.OrdinalIgnoreCase));
            if (linkedRx == null)
                return Results.NotFound(new { message = $"Resep {req.RxNo} tidak ditemukan." });
            if (linkedRx.PaymentStatus == "Lunas" || !string.IsNullOrWhiteSpace(linkedRx.TrxNo) ||
                state.Sales.Any(s => string.Equals(s.RxNo, linkedRx.RxNo, StringComparison.OrdinalIgnoreCase) && s.Status != "Diretur"))
                return Results.BadRequest(new { message = $"Resep {linkedRx.RxNo} sudah dibayar dan tercatat di penjualan ({linkedRx.TrxNo})." });
        }

        var requestedItems = req.Items != null && req.Items.Count > 0
            ? req.Items
            : (linkedRx != null && linkedRx.Items.Count > 0
                ? linkedRx.Items
                    .Where(i => !string.Equals(i.DispenseStatus, "Tidak Tersedia", StringComparison.OrdinalIgnoreCase))
                    .Select(i => new SaleItemDto(i.KfaCode, i.DispensedQty > 0 ? i.DispensedQty : i.Qty, i.Signa))
                    .Where(i => i.Qty > 0)
                    .ToList()
                : (!string.IsNullOrWhiteSpace(req.KfaCode) && req.Qty > 0
                    ? [new SaleItemDto(req.KfaCode, req.Qty, req.Signa)]
                    : []));

        if (requestedItems.Count == 0)
            return Results.BadRequest(new { message = "Minimal 1 item obat harus dipilih pada transaksi POS." });

        var trxNo = $"POS-APT-{500 + state.Sales.Count + 1}";
        var details = new List<SaleItemDetail>();
        decimal computedSubtotal = 0m;
        var summaryParts = new List<string>();
        var actor = string.IsNullOrWhiteSpace(req.Pharmacist) ? activeShift.CashierName : req.Pharmacist.Trim();
        var stockAlreadyDeductedByRx = linkedRx != null && (linkedRx.Status == "Diserahkan" || linkedRx.Status == "Diserahkan Sebagian");

        if (stockAlreadyDeductedByRx)
        {
            // Resep sudah diserahkan & dipotong stoknya oleh farmasi: jangan potong stok ganda!
            foreach (var item in requestedItems)
            {
                var drug = state.Drugs.FirstOrDefault(d => d.Code.Equals(item.KfaCode, StringComparison.OrdinalIgnoreCase));
                var unitSell = drug?.SellPriceRp > 0 ? drug.SellPriceRp : 1000m;
                var unitBuy = drug?.BuyPriceRp ?? 0m;
                var mov = state.StockMovements.FirstOrDefault(m =>
                    m.RefNo.Equals(linkedRx!.RxNo, StringComparison.OrdinalIgnoreCase) &&
                    m.KfaCode.Equals(item.KfaCode, StringComparison.OrdinalIgnoreCase) && m.QtyOut > 0);
                var batchNo = mov?.BatchNo ?? "DISPENSED";
                var sub = unitSell * item.Qty;
                computedSubtotal += sub;
                details.Add(new SaleItemDetail
                {
                    KfaCode = item.KfaCode,
                    DrugName = drug?.Name ?? item.KfaCode,
                    BatchNo = batchNo,
                    Qty = item.Qty,
                    UnitPriceRp = unitSell,
                    BuyPriceRp = unitBuy,
                    SubtotalRp = sub,
                    Signa = string.IsNullOrWhiteSpace(item.Signa) ? (req.Signa ?? "Sesuai petunjuk") : item.Signa!
                });
                summaryParts.Add($"{drug?.Name ?? item.KfaCode} ({item.Qty})");
            }
        }
        else
        {
            // Phase 1: Validate & allocate FEFO for ALL items before mutating state
            var allAllocations = new List<(SaleItemDto ReqItem, DrugMaster? Drug, List<(ApotekBatch Batch, int TakenQty)> Allocs)>();
            foreach (var item in requestedItems)
            {
                var drug = state.Drugs.FirstOrDefault(d => d.Code.Equals(item.KfaCode, StringComparison.OrdinalIgnoreCase));
                var (ok, err, allocs) = InventoryService.AllocateFefo(state, item.KfaCode, item.Qty);
                if (!ok) return Results.BadRequest(new { message = err });
                allAllocations.Add((item, drug, allocs));
            }

            // Phase 2: Commit allocations & build detail
            foreach (var (item, drug, allocs) in allAllocations)
            {
                var movType = linkedRx != null ? "Keluar Resep" : "Keluar POS";
                var buyerLabel = linkedRx != null ? linkedRx.PatientName : req.BuyerName;
                InventoryService.CommitAllocations(state, allocs, movType, trxNo, actor, $"Penjualan {req.SaleType} - {buyerLabel}");
                foreach (var (batch, taken) in allocs)
                {
                    var unitSell = drug?.SellPriceRp > 0 ? drug.SellPriceRp : (batch.SellPriceRp > 0 ? batch.SellPriceRp : 1000m);
                    var unitBuy = drug?.BuyPriceRp > 0 ? drug.BuyPriceRp : batch.BuyPriceRp;
                    var sub = unitSell * taken;
                    computedSubtotal += sub;
                    details.Add(new SaleItemDetail
                    {
                        KfaCode = batch.Code,
                        DrugName = batch.Name,
                        BatchNo = batch.BatchNo,
                        Qty = taken,
                        UnitPriceRp = unitSell,
                        BuyPriceRp = unitBuy,
                        SubtotalRp = sub,
                        Signa = string.IsNullOrWhiteSpace(item.Signa) ? (req.Signa ?? "Sesuai petunjuk") : item.Signa!
                    });
                }
                var itemName = drug?.Name ?? allocs.First().Batch.Name;
                summaryParts.Add($"{itemName} ({item.Qty})");
            }
        }

        var discount = Math.Max(0m, req.DiscountRp ?? 0m);
        var finalTotal = req.TotalRp > 0 && (req.Items == null || req.Items.Count == 0) && linkedRx == null
            ? Math.Max(0m, req.TotalRp - discount)
            : Math.Max(0m, computedSubtotal - discount);
        var paid = paymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase)
            ? (req.PaidRp.HasValue && req.PaidRp.Value > 0 ? req.PaidRp.Value : finalTotal)
            : finalTotal;
        if (paid < finalTotal)
            return Results.BadRequest(new { message = $"Nominal bayar (Rp {paid:N0}) kurang dari total tagihan (Rp {finalTotal:N0})." });

        var saleType = linkedRx != null
            ? (linkedRx.PayerType.Contains("BPJS", StringComparison.OrdinalIgnoreCase) ? "BPJS PRB" : "Resep Dokter")
            : (string.IsNullOrWhiteSpace(req.SaleType) ? "Penjualan Bebas (OTC)" : req.SaleType.Trim());
        var buyer = linkedRx != null
            ? linkedRx.PatientName
            : (string.IsNullOrWhiteSpace(req.BuyerName) ? "Pelanggan Umum" : req.BuyerName.Trim());

        var amtMillions = Math.Round(finalTotal / 1_000_000m, 3);
        var trx = new ApotekSale
        {
            TrxNo = trxNo,
            Date = DateTime.Now.ToString("yyyy-MM-dd"),
            Time = DateTime.Now.ToString("HH:mm"),
            Type = saleType,
            Buyer = buyer,
            Items = string.IsNullOrWhiteSpace(req.ItemsSummary) ? string.Join(", ", summaryParts) : req.ItemsSummary.Trim(),
            Signa = string.IsNullOrWhiteSpace(req.Signa) ? (linkedRx?.Items.FirstOrDefault()?.Signa ?? "Sesuai petunjuk") : req.Signa.Trim(),
            SubtotalRp = computedSubtotal > 0 ? computedSubtotal : finalTotal,
            DiscountRp = discount,
            TotalRp = finalTotal,
            PaidRp = paid,
            ChangeRp = Math.Max(0m, paid - finalTotal),
            PaymentMethod = paymentMethod,
            PaymentReference = string.IsNullOrWhiteSpace(req.PaymentReference) ? null : req.PaymentReference.Trim(),
            DisplayTotal = $"Rp {finalTotal:N0}",
            AmountMillions = amtMillions,
            Pharmacist = actor,
            Status = "Lunas",
            RxNo = linkedRx?.RxNo,
            ShiftId = activeShift.ShiftId,
            ShiftName = activeShift.ShiftType,
            ItemsDetail = details
        };

        if (linkedRx != null)
        {
            linkedRx.PaymentStatus = "Lunas";
            linkedRx.TrxNo = trx.TrxNo;
            linkedRx.PaidAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            linkedRx.PaymentMethod = paymentMethod;
            linkedRx.TotalRp = finalTotal;
            if (linkedRx.Status != "Diserahkan")
            {
                linkedRx.Status = "Diserahkan";
                linkedRx.EtiketPrinted = true;
                linkedRx.DispensedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            }
        }

        state.Sales.Insert(0, trx);
        state.TodaySalesMillions = Math.Round(state.TodaySalesMillions + amtMillions, 3);
        state.AddOutbox("Penjualan", $"{trx.TrxNo} ({trx.Type}) - {trx.Buyer} ({trx.DisplayTotal})", amtMillions, trx.TrxNo, "CREATE", trx);
        state.Save(stateFile);
        return Results.Ok(trx);
    }
});

app.MapGet("/api/pos/returns", () => { lock (syncLock) { return Results.Ok(state.SaleReturns); } });

app.MapPost("/api/pos/return", (HttpContext ctx, SaleReturnDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleKasir) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.TrxNo) || string.IsNullOrWhiteSpace(req.Reason))
        return Results.BadRequest(new { message = "Nomor transaksi dan alasan retur wajib diisi." });

    lock (syncLock)
    {
        var sale = state.Sales.FirstOrDefault(s => s.TrxNo.Equals(req.TrxNo.Trim(), StringComparison.OrdinalIgnoreCase));
        if (sale == null) return Results.NotFound(new { message = "Transaksi penjualan tidak ditemukan." });
        if (sale.Status == "Diretur") return Results.BadRequest(new { message = "Transaksi ini sudah pernah diretur." });

        var returnItems = new List<SaleReturnItem>();
        decimal refundTotal = 0m;
        var actor = string.IsNullOrWhiteSpace(req.Pharmacist) ? "Sari Lestari, S.Farm., Apt." : req.Pharmacist.Trim();
        var retId = $"RET-{DateTime.Now:HHmmss}-{Random.Shared.Next(10, 99)}";

        var itemsToReturn = req.Items != null && req.Items.Count > 0
            ? req.Items
            : sale.ItemsDetail.Select(d => new SaleReturnItemDto(d.KfaCode, d.BatchNo, d.Qty)).ToList();

        if (itemsToReturn.Count == 0)
            return Results.BadRequest(new { message = "Tidak ada item detail pada transaksi ini untuk diretur." });

        foreach (var ri in itemsToReturn)
        {
            if (ri.Qty <= 0) continue;
            var soldDetail = sale.ItemsDetail.FirstOrDefault(d =>
                d.KfaCode.Equals(ri.KfaCode, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(ri.BatchNo) || d.BatchNo.Equals(ri.BatchNo, StringComparison.OrdinalIgnoreCase)));

            if (soldDetail == null || ri.Qty > soldDetail.Qty)
                return Results.BadRequest(new { message = $"Jumlah retur untuk {ri.KfaCode} melebihi jumlah yang dibeli." });

            var batch = state.Batches.FirstOrDefault(b =>
                b.Code.Equals(soldDetail.KfaCode, StringComparison.OrdinalIgnoreCase) &&
                b.BatchNo.Equals(soldDetail.BatchNo, StringComparison.OrdinalIgnoreCase));

            if (batch != null)
            {
                batch.Qty += ri.Qty;
                state.AddMovement(batch.Code, batch.Name, batch.BatchNo, "Retur Penjualan", retId, ri.Qty, 0, batch.Qty, actor, $"Retur {sale.TrxNo}: {req.Reason}");
            }

            var lineRefund = soldDetail.UnitPriceRp * ri.Qty;
            refundTotal += lineRefund;
            returnItems.Add(new SaleReturnItem
            {
                KfaCode = soldDetail.KfaCode,
                DrugName = soldDetail.DrugName,
                BatchNo = soldDetail.BatchNo,
                Qty = ri.Qty,
                RefundRp = lineRefund
            });
        }

        if (refundTotal <= 0) refundTotal = sale.TotalRp;
        var ret = new SaleReturn
        {
            ReturnId = retId,
            TrxNo = sale.TrxNo,
            Date = DateTime.Now.ToString("yyyy-MM-dd"),
            Time = DateTime.Now.ToString("HH:mm"),
            BuyerName = sale.Buyer,
            Reason = req.Reason.Trim(),
            RefundRp = refundTotal,
            Pharmacist = actor,
            ShiftId = sale.ShiftId ?? state.Shifts.FirstOrDefault(s => s.Status == "Aktif")?.ShiftId,
            Items = returnItems
        };

        sale.Status = "Diretur";
        state.SaleReturns.Insert(0, ret);
        state.TodaySalesMillions = Math.Max(0m, Math.Round(state.TodaySalesMillions - (refundTotal / 1_000_000m), 3));
        state.AddOutbox("Retur Penjualan", $"{retId} untuk {sale.TrxNo} (-Rp {refundTotal:N0})", -(refundTotal / 1_000_000m), ret.ReturnId, "CREATE", ret);
        state.Save(stateFile);
        return Results.Ok(ret);
    }
});

// --- SHIFTS & CASHIER CLOSING ---
static CashierShift BuildClosedShiftSummary(LocalApotekState state, CashierShift shift, decimal actualCashRp, string? notes)
{
    var shiftSales = state.Sales.Where(s => s.ShiftId == shift.ShiftId && s.Status != "Diretur").ToList();
    var rxSales = shiftSales.Where(s => !string.IsNullOrWhiteSpace(s.RxNo) || s.Type.Contains("Resep", StringComparison.OrdinalIgnoreCase) || s.Type.Contains("PRB", StringComparison.OrdinalIgnoreCase)).ToList();
    var directSales = shiftSales.Except(rxSales).ToList();
    var cashSales = shiftSales.Where(s => s.PaymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalRp);
    var nonCashSales = shiftSales.Where(s => !s.PaymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalRp);
    var shiftReturns = state.SaleReturns.Where(r => r.ShiftId == shift.ShiftId).Sum(r => r.RefundRp);
    var expectedCash = shift.OpeningCashRp + cashSales - shiftReturns;

    shift.ClosedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    shift.Status = "Ditutup";
    shift.TotalSalesCount = shiftSales.Count;
    shift.PrescriptionSalesCount = rxSales.Count;
    shift.PrescriptionSalesRp = rxSales.Sum(s => s.TotalRp);
    shift.DirectSalesCount = directSales.Count;
    shift.DirectSalesRp = directSales.Sum(s => s.TotalRp);
    shift.CashSalesRp = cashSales;
    shift.NonCashSalesRp = nonCashSales;
    shift.TotalReturnsRp = shiftReturns;
    shift.ExpectedCashRp = expectedCash;
    shift.ActualCashRp = actualCashRp;
    shift.DifferenceRp = actualCashRp - expectedCash;
    shift.Notes = notes?.Trim() ?? "";
    return shift;
}

app.MapGet("/api/shifts/config", () => { lock (syncLock) { return Results.Ok(state.ShiftConfigs); } });

app.MapPut("/api/shifts/config", (HttpContext ctx, List<ShiftScheduleConfig> configs) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker) is { } denied) return denied;
    if (configs == null || configs.Count == 0)
        return Results.BadRequest(new { message = "Konfigurasi shift tidak boleh kosong." });

    lock (syncLock)
    {
        state.ShiftConfigs = configs.Select(c => new ShiftScheduleConfig
        {
            ShiftType = string.IsNullOrWhiteSpace(c.ShiftType) ? "Pagi" : c.ShiftType.Trim(),
            StartTime = string.IsNullOrWhiteSpace(c.StartTime) ? "07:00" : c.StartTime.Trim(),
            EndTime = string.IsNullOrWhiteSpace(c.EndTime) ? "14:00" : c.EndTime.Trim()
        }).ToList();
        state.AddOutbox("Pengaturan Shift", "Update konfigurasi jam shift Apotek", 0m, "SHIFT-CFG", "UPDATE", state.ShiftConfigs);
        state.Save(stateFile);
        return Results.Ok(state.ShiftConfigs);
    }
});

app.MapGet("/api/shifts", () =>
{
    lock (syncLock)
    {
        // Live preview calculation for active shift
        foreach (var sh in state.Shifts.Where(x => x.Status == "Aktif"))
        {
            var shiftSales = state.Sales.Where(s => s.ShiftId == sh.ShiftId && s.Status != "Diretur").ToList();
            var rxSales = shiftSales.Where(s => !string.IsNullOrWhiteSpace(s.RxNo) || s.Type.Contains("Resep", StringComparison.OrdinalIgnoreCase) || s.Type.Contains("PRB", StringComparison.OrdinalIgnoreCase)).ToList();
            var directSales = shiftSales.Except(rxSales).ToList();
            sh.TotalSalesCount = shiftSales.Count;
            sh.PrescriptionSalesCount = rxSales.Count;
            sh.PrescriptionSalesRp = rxSales.Sum(s => s.TotalRp);
            sh.DirectSalesCount = directSales.Count;
            sh.DirectSalesRp = directSales.Sum(s => s.TotalRp);
            sh.CashSalesRp = shiftSales.Where(s => s.PaymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalRp);
            sh.NonCashSalesRp = shiftSales.Where(s => !s.PaymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalRp);
            sh.TotalReturnsRp = state.SaleReturns.Where(r => r.ShiftId == sh.ShiftId).Sum(r => r.RefundRp);
            sh.ExpectedCashRp = sh.OpeningCashRp + sh.CashSalesRp - sh.TotalReturnsRp;
        }
        return Results.Ok(state.Shifts);
    }
});

app.MapGet("/api/shifts/active", () =>
{
    lock (syncLock)
    {
        var active = state.Shifts.FirstOrDefault(s => s.Status == "Aktif");
        return active == null ? Results.Ok(new { active = false, shift = (CashierShift?)null }) : Results.Ok(new { active = true, shift = active });
    }
});

app.MapPost("/api/shifts/open", (HttpContext ctx, OpenShiftDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleKasir) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.CashierName) || string.IsNullOrWhiteSpace(req.ShiftType))
        return Results.BadRequest(new { message = "Nama kasir dan jenis shift (Pagi/Siang/Malam) wajib diisi." });
    if (req.OpeningCashRp < 0)
        return Results.BadRequest(new { message = "Kas awal tidak boleh negatif." });

    lock (syncLock)
    {
        var existingActive = state.Shifts.FirstOrDefault(s => s.Status == "Aktif");
        if (existingActive != null)
            return Results.BadRequest(new { message = $"Shift {existingActive.ShiftType} ({existingActive.ShiftId}) oleh {existingActive.CashierName} masih aktif. Tutup shift tersebut terlebih dahulu." });

        var shift = new CashierShift
        {
            ShiftId = $"SHF-{DateTime.Now:yyyyMMdd}-{Random.Shared.Next(100, 999)}",
            ShiftType = req.ShiftType.Trim(),
            CashierName = req.CashierName.Trim(),
            OpenedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            OpeningCashRp = req.OpeningCashRp,
            ExpectedCashRp = req.OpeningCashRp,
            Status = "Aktif",
            Notes = req.Notes?.Trim() ?? ""
        };
        state.Shifts.Insert(0, shift);
        state.AddOutbox("Buka Shift", $"{shift.ShiftId} Shift {shift.ShiftType} ({shift.CashierName})", 0m, shift.ShiftId, "OPEN", shift);
        state.Save(stateFile);
        return Results.Ok(shift);
    }
});

app.MapPost("/api/shifts/{shiftId}/close", (HttpContext ctx, string shiftId, CloseShiftDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleKasir) is { } denied) return denied;
    if (req.ActualCashRp < 0) return Results.BadRequest(new { message = "Kas fisik tidak boleh negatif." });

    lock (syncLock)
    {
        var shift = state.Shifts.FirstOrDefault(s => s.ShiftId.Equals(shiftId, StringComparison.OrdinalIgnoreCase));
        if (shift == null) return Results.NotFound(new { message = "Shift tidak ditemukan." });
        if (shift.Status == "Ditutup") return Results.BadRequest(new { message = $"Shift {shift.ShiftId} sudah ditutup sebelumnya." });

        BuildClosedShiftSummary(state, shift, req.ActualCashRp, req.Notes);

        var closing = new CashierClosing
        {
            ClosingId = $"CLS-{DateTime.Now:yyyyMMdd-HHmm}",
            Date = DateTime.Now.ToString("yyyy-MM-dd"),
            ClosedAt = shift.ClosedAt ?? DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            CashierName = shift.CashierName,
            Shift = shift.ShiftType,
            OpeningCashRp = shift.OpeningCashRp,
            TotalSalesCount = shift.TotalSalesCount,
            CashSalesRp = shift.CashSalesRp,
            NonCashSalesRp = shift.NonCashSalesRp,
            TotalReturnsRp = shift.TotalReturnsRp,
            ExpectedCashRp = shift.ExpectedCashRp,
            ActualCashRp = shift.ActualCashRp,
            DifferenceRp = shift.DifferenceRp,
            Notes = shift.Notes
        };
        state.CashierClosings.Insert(0, closing);
        state.AddOutbox("Tutup Shift", $"{shift.ShiftId} Shift {shift.ShiftType} ({shift.CashierName}) - Total Rp {shift.CashSalesRp + shift.NonCashSalesRp:N0}", 0m, shift.ShiftId, "CLOSE", shift);
        state.Save(stateFile);
        return Results.Ok(shift);
    }
});

app.MapGet("/api/cashier/closings", () => { lock (syncLock) { return Results.Ok(state.CashierClosings); } });

app.MapPost("/api/cashier/close", (HttpContext ctx, CashierClosingDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleKasir) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.CashierName)) return Results.BadRequest(new { message = "Nama kasir wajib diisi." });

    lock (syncLock)
    {
        var activeShift = state.Shifts.FirstOrDefault(s => s.Status == "Aktif");
        if (activeShift != null)
        {
            BuildClosedShiftSummary(state, activeShift, req.ActualCashRp, req.Notes);
            var closingFromShift = new CashierClosing
            {
                ClosingId = $"CLS-{DateTime.Now:yyyyMMdd-HHmm}",
                Date = DateTime.Now.ToString("yyyy-MM-dd"),
                ClosedAt = activeShift.ClosedAt ?? DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                CashierName = activeShift.CashierName,
                Shift = activeShift.ShiftType,
                OpeningCashRp = activeShift.OpeningCashRp,
                TotalSalesCount = activeShift.TotalSalesCount,
                CashSalesRp = activeShift.CashSalesRp,
                NonCashSalesRp = activeShift.NonCashSalesRp,
                TotalReturnsRp = activeShift.TotalReturnsRp,
                ExpectedCashRp = activeShift.ExpectedCashRp,
                ActualCashRp = activeShift.ActualCashRp,
                DifferenceRp = activeShift.DifferenceRp,
                Notes = activeShift.Notes
            };
            state.CashierClosings.Insert(0, closingFromShift);
            state.AddOutbox("Tutup Kasir", $"{activeShift.ShiftId} Shift {activeShift.ShiftType} ({activeShift.CashierName}) - Tunai Rp {activeShift.CashSalesRp:N0}", 0m, closingFromShift.ClosingId, "CLOSE", closingFromShift);
            state.Save(stateFile);
            return Results.Ok(closingFromShift);
        }

        var today = DateTime.Now.ToString("yyyy-MM-dd");
        var todaySales = state.Sales.Where(s => s.Date == today && s.Status != "Diretur").ToList();
        var cashSales = todaySales.Where(s => s.PaymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalRp);
        var nonCashSales = todaySales.Where(s => !s.PaymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalRp);
        var todayReturns = state.SaleReturns.Where(r => r.Date == today).Sum(r => r.RefundRp);
        var expectedCash = req.OpeningCashRp + cashSales - todayReturns;

        var closing = new CashierClosing
        {
            ClosingId = $"CLS-{DateTime.Now:yyyyMMdd-HHmm}",
            Date = today,
            ClosedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            CashierName = req.CashierName.Trim(),
            Shift = string.IsNullOrWhiteSpace(req.Shift) ? "Pagi" : req.Shift.Trim(),
            OpeningCashRp = req.OpeningCashRp,
            TotalSalesCount = todaySales.Count,
            CashSalesRp = cashSales,
            NonCashSalesRp = nonCashSales,
            TotalReturnsRp = todayReturns,
            ExpectedCashRp = expectedCash,
            ActualCashRp = req.ActualCashRp,
            DifferenceRp = req.ActualCashRp - expectedCash,
            Notes = req.Notes?.Trim() ?? ""
        };
        state.CashierClosings.Insert(0, closing);
        state.AddOutbox("Tutup Kasir", $"{closing.ClosingId} Shift {closing.Shift} ({closing.CashierName}) - Tunai Rp {cashSales:N0}", 0m, closing.ClosingId, "CLOSE", closing);
        state.Save(stateFile);
        return Results.Ok(closing);
    }
});

// --- PRESCRIPTIONS & PHARMACY CARE ---
app.MapGet("/api/prescriptions", () => { lock (syncLock) { return Results.Ok(state.Prescriptions); } });

app.MapPost("/api/prescriptions", (HttpContext ctx, CreatePrescriptionDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleKasir) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.PatientName) || req.Items == null || req.Items.Count == 0)
        return Results.BadRequest(new { message = "Nama pasien dan minimal 1 item obat resep wajib diisi." });

    lock (syncLock)
    {
        if (req.Items.Any(i => string.IsNullOrWhiteSpace(i.KfaCode) || i.Qty <= 0))
            return Results.BadRequest(new { message = "Setiap item obat pada resep wajib memiliki kode obat dan jumlah > 0." });

        var enrichedItems = req.Items.Select(i =>
        {
            var d = state.Drugs.FirstOrDefault(x => x.Code.Equals(i.KfaCode, StringComparison.OrdinalIgnoreCase));
            var freq = !string.IsNullOrWhiteSpace(i.Frequency) ? i.Frequency.Trim() : (!string.IsNullOrWhiteSpace(i.Signa) ? i.Signa.Trim() : "3x1 sesudah makan");
            var signa = !string.IsNullOrWhiteSpace(i.Signa) ? i.Signa.Trim() : freq;
            var unit = !string.IsNullOrWhiteSpace(i.Unit) ? i.Unit.Trim() : (d?.Unit ?? "Tablet");
            var dosage = !string.IsNullOrWhiteSpace(i.Dosage) ? i.Dosage.Trim() : (d?.DosageForm ?? "");
            var unitPrice = d?.SellPriceRp ?? (i.UnitPriceRp > 0 ? i.UnitPriceRp : 0m);
            return new PrescriptionItem
            {
                KfaCode = i.KfaCode.Trim(),
                DrugName = string.IsNullOrWhiteSpace(i.DrugName) ? (d?.Name ?? i.KfaCode) : i.DrugName.Trim(),
                Dosage = dosage,
                Frequency = freq,
                Qty = i.Qty,
                Unit = unit,
                Signa = signa,
                Notes = i.Notes?.Trim() ?? "",
                IsCompounded = i.IsCompounded,
                UnitPriceRp = unitPrice,
                SubtotalRp = unitPrice * i.Qty,
                DispensedQty = 0,
                DispenseStatus = "Menunggu",
                DispenseNotes = "",
                EtiketPrinted = false
            };
        }).ToList();

        var rxTotal = enrichedItems.Sum(it => it.SubtotalRp);

        var rx = new PrescriptionOrder
        {
            RxNo = $"RX-{DateTime.Now:yyyyMMdd}-{Random.Shared.Next(100, 999)}",
            Date = DateTime.Now.ToString("yyyy-MM-dd"),
            CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            PatientName = req.PatientName.Trim(),
            RmNumber = string.IsNullOrWhiteSpace(req.RmNumber) ? "RM-UMUM" : req.RmNumber.Trim(),
            DoctorName = string.IsNullOrWhiteSpace(req.DoctorName) ? "Dr. Andi Wijaya" : req.DoctorName.Trim(),
            PoliName = string.IsNullOrWhiteSpace(req.PoliName) ? "Poli Umum" : req.PoliName.Trim(),
            PayerType = string.IsNullOrWhiteSpace(req.PayerType) ? "Umum" : req.PayerType.Trim(),
            Status = "Menunggu Telaah",
            PaymentStatus = "Belum Dibayar",
            TotalRp = rxTotal,
            Items = enrichedItems
        };
        state.Prescriptions.Insert(0, rx);
        state.AddOutbox("Resep Dokter", $"{rx.RxNo} - {rx.PatientName} ({rx.Items.Count} obat · {rx.DoctorName})", 0m, rx.RxNo, "CREATE", rx);
        state.Save(stateFile);
        return Results.Ok(rx);
    }
});

app.MapPut("/api/prescriptions/{rxNo}/status", (HttpContext ctx, string rxNo, UpdatePrescriptionStatusDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleKasir) is { } denied) return denied;

    lock (syncLock)
    {
        var rx = state.Prescriptions.FirstOrDefault(p => p.RxNo.Equals(rxNo, StringComparison.OrdinalIgnoreCase));
        if (rx == null) return Results.NotFound(new { message = "Resep tidak ditemukan." });
        if (rx.Status == "Diserahkan" && (req.Status == "Diserahkan" || req.Status == "Diserahkan Sebagian"))
            return Results.BadRequest(new { message = "Seluruh obat pada resep ini sudah diserahkan sebelumnya." });

        var actor = string.IsNullOrWhiteSpace(req.Pharmacist) ? rx.Pharmacist : req.Pharmacist.Trim();
        var isDispenseNow = (req.Status == "Diserahkan" || req.Status == "Diserahkan Sebagian") && rx.Status != "Diserahkan";
        var finalStatus = req.Status;

        if (isDispenseNow)
        {
            var allocList = new List<(PrescriptionItem Item, List<(ApotekBatch Batch, int TakenQty)> Allocs, string? Note)>();
            foreach (var item in rx.Items)
            {
                var remainingNeed = Math.Max(0, item.Qty - item.DispensedQty);
                if (remainingNeed == 0) continue;

                var reqItem = req.DispenseItems?.FirstOrDefault(d => d.KfaCode.Equals(item.KfaCode, StringComparison.OrdinalIgnoreCase));
                var wantQty = reqItem != null ? Math.Clamp(reqItem.DispensedQty, 0, remainingNeed) : remainingNeed;
                if (wantQty == 0)
                {
                    if (item.DispensedQty == 0)
                    {
                        item.DispenseStatus = "Tidak Tersedia";
                        item.DispenseNotes = string.IsNullOrWhiteSpace(reqItem?.Notes) ? "Tidak diserahkan / dilewati" : reqItem!.Notes!.Trim();
                        item.SubtotalRp = 0m;
                    }
                    continue;
                }

                var avail = state.Batches
                    .Where(b => b.Code.Equals(item.KfaCode, StringComparison.OrdinalIgnoreCase) && !b.IsExpired && b.Qty > 0)
                    .Sum(b => b.Qty);

                if (avail < wantQty && !req.AllowPartial)
                    return Results.BadRequest(new { message = $"Stok {item.DrugName} tidak mencukupi (tersedia {avail}, diminta {wantQty})." });

                var actualQty = Math.Min(wantQty, avail);
                if (actualQty <= 0)
                {
                    if (item.DispensedQty == 0)
                    {
                        item.DispenseStatus = "Tidak Tersedia";
                        item.DispenseNotes = "Stok tidak tersedia / habis";
                        item.SubtotalRp = 0m;
                    }
                    continue;
                }

                var (ok, err, allocs) = InventoryService.AllocateFefo(state, item.KfaCode, actualQty);
                if (!ok) return Results.BadRequest(new { message = err });
                allocList.Add((item, allocs, reqItem?.Notes));
            }

            if (allocList.Count == 0 && rx.Items.All(i => i.DispensedQty == 0))
                return Results.BadRequest(new { message = "Tidak ada obat pada resep ini yang memiliki stok tersedia untuk diserahkan." });

            foreach (var (item, allocs, note) in allocList)
            {
                var takenSum = allocs.Sum(a => a.TakenQty);
                InventoryService.CommitAllocations(state, allocs, "Keluar Resep", rx.RxNo, actor, $"Penyerahan resep {rx.PatientName} ({rx.DoctorName})");
                item.DispensedQty += takenSum;
                item.DispenseStatus = item.DispensedQty >= item.Qty ? "Diserahkan" : "Sebagian";
                item.DispenseNotes = !string.IsNullOrWhiteSpace(note)
                    ? note.Trim()
                    : (item.DispensedQty < item.Qty ? $"Diserahkan sebagian ({item.DispensedQty}/{item.Qty})" : "");
                if (req.EtiketPrinted == true) item.EtiketPrinted = true;
                item.SubtotalRp = item.UnitPriceRp * item.DispensedQty;
            }

            foreach (var it in rx.Items.Where(x => x.DispensedQty == 0 && x.DispenseStatus == "Menunggu"))
            {
                it.DispenseStatus = "Tidak Tersedia";
                it.DispenseNotes = "Stok tidak tersedia";
                it.SubtotalRp = 0m;
            }

            finalStatus = rx.Items.All(i => i.DispensedQty >= i.Qty) ? "Diserahkan" : "Diserahkan Sebagian";
            rx.TotalRp = rx.Items.Where(i => i.DispensedQty > 0).Sum(i => i.SubtotalRp);
            rx.DispensedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        }

        rx.Status = finalStatus;
        if (!string.IsNullOrWhiteSpace(req.TelaahNotes)) rx.TelaahNotes = req.TelaahNotes.Trim();
        if (!isDispenseNow && req.DispenseItems != null)
        {
            foreach (var d in req.DispenseItems)
            {
                var item = rx.Items.FirstOrDefault(i => i.KfaCode.Equals(d.KfaCode, StringComparison.OrdinalIgnoreCase));
                if (item != null && d.EtiketPrinted.HasValue)
                {
                    item.EtiketPrinted = d.EtiketPrinted.Value;
                }
            }
        }
        if (req.EtiketPrinted.HasValue)
        {
            rx.EtiketPrinted = req.EtiketPrinted.Value;
            if (req.EtiketPrinted.Value && (req.DispenseItems == null || req.DispenseItems.Count == 0))
            {
                foreach (var it in rx.Items)
                {
                    if (!string.Equals(it.DispenseStatus, "Tidak Tersedia", StringComparison.OrdinalIgnoreCase))
                        it.EtiketPrinted = true;
                }
            }
        }
        rx.Pharmacist = actor;

        if (isDispenseNow)
        {
            var dispensedCount = rx.Items.Count(i => i.DispensedQty > 0);
            state.AddOutbox("Penyerahan Resep", $"{rx.RxNo} - {rx.PatientName} ({dispensedCount}/{rx.Items.Count} obat)", 0m, rx.RxNo, "DISPENSE", rx);
        }

        state.Save(stateFile);
        return Results.Ok(rx);
    }
});

// --- NARCOTICS (SIPNAP) ---
app.MapGet("/api/pharmacy/narcotics", () => { lock (syncLock) { return Results.Ok(state.NarcoticRegisters); } });

app.MapPost("/api/pharmacy/narcotics", (HttpContext ctx, NarcoticDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.PatientName) || string.IsNullOrWhiteSpace(req.PatientAddress) || string.IsNullOrWhiteSpace(req.DoctorName))
        return Results.BadRequest(new { message = "Nama pasien, alamat pasien, dan dokter penulis resep wajib diisi untuk register SIPNAP." });
    if (req.QtyOut <= 0)
        return Results.BadRequest(new { message = "Jumlah keluar harus lebih dari 0." });

    lock (syncLock)
    {
        var kfa = string.IsNullOrWhiteSpace(req.KfaCode)
            ? (state.Drugs.FirstOrDefault(d => d.Name.Equals(req.DrugName, StringComparison.OrdinalIgnoreCase) || d.IsNarcotic)?.Code ?? "KFA-93009")
            : req.KfaCode.Trim();

        var (ok, err, allocs) = InventoryService.AllocateFefo(state, kfa, req.QtyOut);
        if (!ok) return Results.BadRequest(new { message = err });

        var regId = $"NRK-{DateTime.Now:HHmmss}-{Random.Shared.Next(10, 99)}";
        var actor = string.IsNullOrWhiteSpace(req.Pharmacist) ? "Sari Lestari, S.Farm., Apt." : req.Pharmacist.Trim();
        InventoryService.CommitAllocations(state, allocs, "Keluar Narkotika", regId, actor, $"SIPNAP: {req.PatientName} ({req.DoctorName})");

        var remainingAfter = InventoryService.GetAvailableStock(state, kfa);
        var drugName = string.IsNullOrWhiteSpace(req.DrugName) ? allocs.First().Batch.Name : req.DrugName.Trim();

        var rec = new NarcoticRegister
        {
            RegId = regId,
            Date = DateTime.Now.ToString("yyyy-MM-dd"),
            KfaCode = kfa,
            DrugName = drugName,
            PatientName = req.PatientName.Trim(),
            PatientAddress = req.PatientAddress.Trim(),
            DoctorName = req.DoctorName.Trim(),
            QtyOut = req.QtyOut,
            RemainingStock = remainingAfter,
            Pharmacist = actor
        };

        state.NarcoticRegisters.Insert(0, rec);
        state.AddOutbox("Narkotika", $"Register SIPNAP {drugName} ({req.QtyOut}) - {req.PatientName}", 0m, rec.RegId, "CREATE", rec);
        state.Save(stateFile);
        return Results.Ok(rec);
    }
});

// --- STOCK OPNAME & DAMAGED / EXPIRED ---
app.MapGet("/api/stock-opnames", () => { lock (syncLock) { return Results.Ok(state.StockOpnames); } });

app.MapPost("/api/stock-opnames", (HttpContext ctx, StockOpnameDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleGudang) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.KfaCode) || string.IsNullOrWhiteSpace(req.BatchNo) || string.IsNullOrWhiteSpace(req.Reason))
        return Results.BadRequest(new { message = "Kode obat, nomor batch, dan alasan opname wajib diisi." });
    if (req.PhysicalStock < 0)
        return Results.BadRequest(new { message = "Stok fisik tidak boleh negatif." });

    lock (syncLock)
    {
        var batch = state.Batches.FirstOrDefault(b =>
            b.Code.Equals(req.KfaCode.Trim(), StringComparison.OrdinalIgnoreCase) &&
            b.BatchNo.Equals(req.BatchNo.Trim(), StringComparison.OrdinalIgnoreCase));
        if (batch == null) return Results.NotFound(new { message = "Batch obat tidak ditemukan." });

        var rec = new StockOpnameRecord
        {
            OpnameId = $"OPN-{DateTime.Now:yyyyMMdd-HHmmss}",
            Date = DateTime.Now.ToString("yyyy-MM-dd"),
            KfaCode = batch.Code,
            DrugName = batch.Name,
            BatchNo = batch.BatchNo,
            SystemStock = batch.Qty,
            PhysicalStock = req.PhysicalStock,
            Difference = req.PhysicalStock - batch.Qty,
            Reason = req.Reason.Trim(),
            Status = "Menunggu Persetujuan",
            CreatedBy = string.IsNullOrWhiteSpace(req.CreatedBy) ? AuthService.GetRole(ctx) : req.CreatedBy.Trim()
        };
        state.StockOpnames.Insert(0, rec);
        state.AddOutbox("Stok Opname", $"Usulan opname {rec.OpnameId} {rec.DrugName} ({rec.BatchNo})", 0m, rec.OpnameId, "CREATE", rec);
        state.Save(stateFile);
        return Results.Ok(rec);
    }
});

app.MapPost("/api/stock-opnames/{opnameId}/approve", (HttpContext ctx, string opnameId, StockOpnameActionDto? req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker) is { } denied) return denied;

    lock (syncLock)
    {
        var op = state.StockOpnames.FirstOrDefault(o => o.OpnameId.Equals(opnameId, StringComparison.OrdinalIgnoreCase));
        if (op == null) return Results.NotFound(new { message = "Data stok opname tidak ditemukan." });
        if (op.Status != "Menunggu Persetujuan") return Results.BadRequest(new { message = $"Opname sudah berstatus {op.Status}." });

        var batch = state.Batches.FirstOrDefault(b => b.Code == op.KfaCode && b.BatchNo == op.BatchNo);
        if (batch == null) return Results.NotFound(new { message = "Batch terkait tidak ditemukan." });

        var actor = string.IsNullOrWhiteSpace(req?.ApprovedBy) ? "Sari Lestari, S.Farm., Apt." : req!.ApprovedBy!.Trim();
        var diff = op.PhysicalStock - batch.Qty;
        batch.Qty = op.PhysicalStock;
        op.Difference = diff;
        op.Status = "Disetujui";
        op.ApprovedBy = actor;
        op.ApprovedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");

        state.AddMovement(batch.Code, batch.Name, batch.BatchNo, "Stok Opname", op.OpnameId, diff > 0 ? diff : 0, diff < 0 ? Math.Abs(diff) : 0, batch.Qty, actor, op.Reason);
        state.AddOutbox("Persetujuan Opname", $"{op.OpnameId} {batch.Name} ({batch.BatchNo}) selisih {diff:+#;-#;0}", 0m, op.OpnameId, "APPROVE", op);
        state.Save(stateFile);
        return Results.Ok(op);
    }
});

app.MapPost("/api/stock-opnames/{opnameId}/reject", (HttpContext ctx, string opnameId, StockOpnameActionDto? req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker) is { } denied) return denied;
    lock (syncLock)
    {
        var op = state.StockOpnames.FirstOrDefault(o => o.OpnameId.Equals(opnameId, StringComparison.OrdinalIgnoreCase));
        if (op == null) return Results.NotFound(new { message = "Data stok opname tidak ditemukan." });
        if (op.Status != "Menunggu Persetujuan") return Results.BadRequest(new { message = $"Opname sudah berstatus {op.Status}." });
        op.Status = "Ditolak";
        op.ApprovedBy = req?.ApprovedBy ?? "Sari Lestari, S.Farm., Apt.";
        op.ApprovedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        state.AddOutbox("Persetujuan Opname", $"Tolak opname {op.OpnameId} {op.DrugName}", 0m, op.OpnameId, "REJECT", op);
        state.Save(stateFile);
        return Results.Ok(op);
    }
});

app.MapGet("/api/damaged-expired", () => { lock (syncLock) { return Results.Ok(state.DamagedExpired); } });

app.MapPost("/api/damaged-expired", (HttpContext ctx, DamagedExpiredDto req) =>
{
    if (AuthService.RequireRole(ctx, AuthService.RoleApoteker, AuthService.RoleGudang) is { } denied) return denied;
    if (string.IsNullOrWhiteSpace(req.KfaCode) || string.IsNullOrWhiteSpace(req.BatchNo) || string.IsNullOrWhiteSpace(req.Reason))
        return Results.BadRequest(new { message = "Kode obat, nomor batch, dan alasan wajib diisi." });
    if (req.Qty <= 0) return Results.BadRequest(new { message = "Jumlah harus lebih dari 0." });

    lock (syncLock)
    {
        var batch = state.Batches.FirstOrDefault(b =>
            b.Code.Equals(req.KfaCode.Trim(), StringComparison.OrdinalIgnoreCase) &&
            b.BatchNo.Equals(req.BatchNo.Trim(), StringComparison.OrdinalIgnoreCase));
        if (batch == null) return Results.NotFound(new { message = "Batch obat tidak ditemukan." });
        if (batch.Qty < req.Qty) return Results.BadRequest(new { message = $"Stok batch {batch.BatchNo} tidak cukup (tersedia {batch.Qty})." });

        var id = $"DMG-{DateTime.Now:HHmmss}-{Random.Shared.Next(10, 99)}";
        var actor = string.IsNullOrWhiteSpace(req.Actor) ? AuthService.GetRole(ctx) : req.Actor.Trim();
        batch.Qty -= req.Qty;

        var rec = new DamagedExpiredRecord
        {
            Id = id,
            Date = DateTime.Now.ToString("yyyy-MM-dd"),
            KfaCode = batch.Code,
            DrugName = batch.Name,
            BatchNo = batch.BatchNo,
            ExpiredDate = batch.ExpiredDate,
            Qty = req.Qty,
            Condition = string.IsNullOrWhiteSpace(req.Condition) ? "Rusak" : req.Condition.Trim(),
            Reason = req.Reason.Trim(),
            Actor = actor
        };
        state.DamagedExpired.Insert(0, rec);
        state.AddMovement(batch.Code, batch.Name, batch.BatchNo, $"Obat {rec.Condition}", id, 0, req.Qty, batch.Qty, actor, rec.Reason);
        state.AddOutbox("Obat Rusak/Expired", $"{id} {batch.Name} ({batch.BatchNo}) -{req.Qty} [{rec.Condition}]", 0m, id, "CREATE", rec);
        state.Save(stateFile);
        return Results.Ok(rec);
    }
});

// --- REPORTS & EXPORT ---
static bool InDateRange(string? dateStr, string? from, string? to)
{
    if (string.IsNullOrWhiteSpace(from) && string.IsNullOrWhiteSpace(to)) return true;
    if (!DateTime.TryParse(dateStr, out var d)) return true;
    if (DateTime.TryParse(from, out var f) && d.Date < f.Date) return false;
    if (DateTime.TryParse(to, out var t) && d.Date > t.Date) return false;
    return true;
}

app.MapGet("/api/reports/sales", (string? from, string? to) =>
{
    lock (syncLock)
    {
        var rows = state.Sales.Where(s => InDateRange(s.Date, from, to)).ToList();
        var valid = rows.Where(s => s.Status != "Diretur").ToList();
        return Results.Ok(new
        {
            totalTransactions = valid.Count,
            totalRevenueRp = valid.Sum(s => s.TotalRp),
            returnedCount = rows.Count(s => s.Status == "Diretur"),
            rows
        });
    }
});

app.MapGet("/api/reports/stock", (string? filter) =>
{
    lock (syncLock)
    {
        state.RefreshBatches();
        var rows = state.Batches.AsEnumerable();
        if (filter == "near-expired") rows = rows.Where(b => b.IsNearExpired || b.IsExpired);
        else if (filter == "low")
        {
            var lowCodes = state.Drugs.Where(d => InventoryService.GetAvailableStock(state, d.Code) <= d.MinStock).Select(d => d.Code).ToHashSet();
            rows = rows.Where(b => lowCodes.Contains(b.Code));
        }
        var list = rows.ToList();
        return Results.Ok(new
        {
            totalBatches = list.Count,
            totalUnits = list.Sum(b => b.Qty),
            stockValueRp = list.Sum(b => b.Qty * b.BuyPriceRp),
            rows = list
        });
    }
});

app.MapGet("/api/reports/profit", (string? from, string? to) =>
{
    lock (syncLock)
    {
        var validSales = state.Sales.Where(s => s.Status != "Diretur" && InDateRange(s.Date, from, to)).ToList();
        var rows = validSales.Select(s =>
        {
            var cogs = s.ItemsDetail.Sum(d => d.BuyPriceRp * d.Qty);
            var profit = s.TotalRp - cogs;
            return new { s.TrxNo, s.Date, s.Time, s.Buyer, revenueRp = s.TotalRp, cogsRp = cogs, profitRp = profit };
        }).ToList();

        return Results.Ok(new
        {
            totalRevenueRp = rows.Sum(r => r.revenueRp),
            totalCogsRp = rows.Sum(r => r.cogsRp),
            grossProfitRp = rows.Sum(r => r.profitRp),
            rows
        });
    }
});

app.MapGet("/api/reports/top-drugs", (string? from, string? to) =>
{
    lock (syncLock)
    {
        var items = state.Sales
            .Where(s => s.Status != "Diretur" && InDateRange(s.Date, from, to))
            .SelectMany(s => s.ItemsDetail)
            .GroupBy(d => new { d.KfaCode, d.DrugName })
            .Select(g => new
            {
                kfaCode = g.Key.KfaCode,
                drugName = g.Key.DrugName,
                totalQty = g.Sum(x => x.Qty),
                totalRevenueRp = g.Sum(x => x.SubtotalRp)
            })
            .OrderByDescending(x => x.totalQty)
            .ToList();
        return Results.Ok(items);
    }
});

app.MapGet("/api/reports/narcotics", (string? from, string? to) =>
{
    lock (syncLock)
    {
        var rows = state.NarcoticRegisters.Where(n => InDateRange(n.Date, from, to)).ToList();
        return Results.Ok(new { totalRecords = rows.Count, totalQtyOut = rows.Sum(r => r.QtyOut), rows });
    }
});

static string NormalizeShiftFilter(string? shift)
{
    if (string.IsNullOrWhiteSpace(shift)) return "";
    var s = shift.Trim();
    if (s.Equals("Semua", StringComparison.OrdinalIgnoreCase) || s.Equals("Semua Shift", StringComparison.OrdinalIgnoreCase)) return "";
    if (s.StartsWith("Shift ", StringComparison.OrdinalIgnoreCase)) s = s[6..].Trim();
    return s;
}

app.MapGet("/api/reports/shifts", (string? from, string? to, string? shift) =>
{
    lock (syncLock)
    {
        var shiftFilter = NormalizeShiftFilter(shift);
        var rows = state.Shifts
            .Where(sh => InDateRange(sh.OpenedAt.Length >= 10 ? sh.OpenedAt[..10] : sh.OpenedAt, from, to))
            .Where(sh => string.IsNullOrEmpty(shiftFilter) || sh.ShiftType.Equals(shiftFilter, StringComparison.OrdinalIgnoreCase))
            .Select(sh =>
            {
                var sales = state.Sales.Where(s => s.ShiftId == sh.ShiftId && s.Status != "Diretur").ToList();
                var rxSales = sales.Where(s => !string.IsNullOrWhiteSpace(s.RxNo) || s.Type.Contains("Resep", StringComparison.OrdinalIgnoreCase) || s.Type.Contains("PRB", StringComparison.OrdinalIgnoreCase)).ToList();
                var directSales = sales.Except(rxSales).ToList();
                var cash = sales.Where(s => s.PaymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalRp);
                var nonCash = sales.Where(s => !s.PaymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalRp);
                var returns = state.SaleReturns.Where(r => r.ShiftId == sh.ShiftId).Sum(r => r.RefundRp);
                return new
                {
                    sh.ShiftId,
                    sh.ShiftType,
                    sh.CashierName,
                    sh.OpenedAt,
                    sh.ClosedAt,
                    sh.Status,
                    sh.OpeningCashRp,
                    totalSalesCount = sales.Count,
                    totalRevenueRp = sales.Sum(s => s.TotalRp),
                    prescriptionSalesCount = rxSales.Count,
                    prescriptionSalesRp = rxSales.Sum(s => s.TotalRp),
                    directSalesCount = directSales.Count,
                    directSalesRp = directSales.Sum(s => s.TotalRp),
                    cashSalesRp = cash,
                    nonCashSalesRp = nonCash,
                    totalReturnsRp = returns,
                    expectedCashRp = sh.OpeningCashRp + cash - returns,
                    sh.ActualCashRp,
                    differenceRp = sh.Status == "Ditutup" ? sh.DifferenceRp : 0m
                };
            }).ToList();

        var byShift = rows
            .GroupBy(r => r.ShiftType)
            .Select(g => new
            {
                shiftType = g.Key,
                shiftCount = g.Count(),
                transactionCount = g.Sum(x => x.totalSalesCount),
                revenueRp = g.Sum(x => x.totalRevenueRp)
            })
            .ToList();

        return Results.Ok(new
        {
            totalShifts = rows.Count,
            totalTransactions = rows.Sum(r => r.totalSalesCount),
            totalRevenueRp = rows.Sum(r => r.totalRevenueRp),
            totalPrescriptionRp = rows.Sum(r => r.prescriptionSalesRp),
            totalDirectRp = rows.Sum(r => r.directSalesRp),
            shiftFilter = string.IsNullOrEmpty(shiftFilter) ? "Semua Shift" : $"Shift {shiftFilter}",
            from = from ?? "",
            to = to ?? "",
            byShift,
            rows
        });
    }
});

app.MapGet("/api/reports/daily", (string? from, string? to, string? shift) =>
{
    lock (syncLock)
    {
        var shiftFilter = NormalizeShiftFilter(shift);
        var shiftLookup = state.Shifts.ToDictionary(sh => sh.ShiftId, sh => sh.ShiftType, StringComparer.OrdinalIgnoreCase);
        var valid = state.Sales
            .Where(s => s.Status != "Diretur" && InDateRange(s.Date, from, to))
            .Where(s =>
            {
                if (string.IsNullOrEmpty(shiftFilter)) return true;
                var saleShift = !string.IsNullOrWhiteSpace(s.ShiftName)
                    ? s.ShiftName.Trim()
                    : (!string.IsNullOrWhiteSpace(s.ShiftId) && shiftLookup.TryGetValue(s.ShiftId, out var st) ? st : "");
                return saleShift.Equals(shiftFilter, StringComparison.OrdinalIgnoreCase);
            })
            .ToList();
        var grouped = valid
            .GroupBy(s => s.Date)
            .OrderByDescending(g => g.Key)
            .Select(g =>
            {
                var rx = g.Where(s => !string.IsNullOrWhiteSpace(s.RxNo) || s.Type.Contains("Resep", StringComparison.OrdinalIgnoreCase) || s.Type.Contains("PRB", StringComparison.OrdinalIgnoreCase)).ToList();
                var direct = g.Except(rx).ToList();
                return new
                {
                    date = g.Key,
                    totalTransactions = g.Count(),
                    totalRevenueRp = g.Sum(s => s.TotalRp),
                    prescriptionCount = rx.Count,
                    prescriptionRp = rx.Sum(s => s.TotalRp),
                    directCount = direct.Count,
                    directRp = direct.Sum(s => s.TotalRp),
                    cashRp = g.Where(s => s.PaymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalRp),
                    nonCashRp = g.Where(s => !s.PaymentMethod.Equals("Tunai", StringComparison.OrdinalIgnoreCase)).Sum(s => s.TotalRp)
                };
            }).ToList();

        return Results.Ok(new
        {
            totalDays = grouped.Count,
            totalTransactions = grouped.Sum(r => r.totalTransactions),
            totalRevenueRp = grouped.Sum(r => r.totalRevenueRp),
            totalPrescriptionRp = grouped.Sum(r => r.prescriptionRp),
            totalDirectRp = grouped.Sum(r => r.directRp),
            rows = grouped
        });
    }
});

app.MapGet("/api/reports/export", (string type, string? from, string? to) =>
{
    lock (syncLock)
    {
        var sb = new StringBuilder();
        if (type == "stock")
        {
            state.RefreshBatches();
            sb.AppendLine("Kode KFA,Nama Obat,Batch,Rak,Expired,Stok,Harga Beli,Harga Jual");
            foreach (var b in state.Batches)
                sb.AppendLine($"\"{b.Code}\",\"{b.Name}\",\"{b.BatchNo}\",\"{b.Rack}\",\"{b.ExpiredDate}\",{b.Qty},{b.BuyPriceRp},{b.SellPriceRp}");
        }
        else if (type == "narcotics")
        {
            sb.AppendLine("ID,Tanggal,Obat,Pasien,Alamat,Dokter,Qty Keluar,Sisa Stok,Apoteker");
            foreach (var n in state.NarcoticRegisters.Where(x => InDateRange(x.Date, from, to)))
                sb.AppendLine($"\"{n.RegId}\",\"{n.Date}\",\"{n.DrugName}\",\"{n.PatientName}\",\"{n.PatientAddress}\",\"{n.DoctorName}\",{n.QtyOut},{n.RemainingStock},\"{n.Pharmacist}\"");
        }
        else
        {
            sb.AppendLine("No Struk,Tanggal,Jam,Jenis,Pembeli,Item,Total Rp,Metode,Status");
            foreach (var s in state.Sales.Where(x => InDateRange(x.Date, from, to)))
                sb.AppendLine($"\"{s.TrxNo}\",\"{s.Date}\",\"{s.Time}\",\"{s.Type}\",\"{s.Buyer}\",\"{s.Items}\",{s.TotalRp},\"{s.PaymentMethod}\",\"{s.Status}\"");
        }
        return Results.File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv; charset=utf-8", $"laporan-apotek-{type}-{DateTime.Now:yyyyMMdd}.csv");
    }
});

// --- SYNC & STOCK REQUESTS ---
app.MapGet("/api/sync/logs", () => { lock (syncLock) { return Results.Ok(state.SyncLogs); } });

app.MapGet("/api/sync/status", async (IHttpClientFactory httpFactory, bool? probe) =>
{
    if (probe == true)
        await CloudSyncService.CheckConnectionAsync(httpFactory, state, syncLock, CloudApi, stateFile);

    lock (syncLock)
    {
        var pending = state.SyncOutbox.Count(s => !s.IsLegacyUnverified && s.Status == "Menunggu");
        var failed = state.SyncOutbox.Count(s => !s.IsLegacyUnverified && s.Status == "Gagal");
        var synced = state.SyncOutbox.Count(s => !s.IsLegacyUnverified && s.Status == "Tersinkron");
        var legacy = state.SyncOutbox.Count(s => s.IsLegacyUnverified);
        return Results.Ok(new
        {
            isOnline = !state.SimulatedOffline && state.CloudReachable,
            simulatedOffline = state.SimulatedOffline,
            cloudReachable = state.CloudReachable,
            lastConnectionCheckAt = state.LastConnectionCheckAt,
            lastConnectionError = state.LastConnectionError,
            lastSyncAt = state.LastSyncAt,
            lastPullAt = state.LastPullAt,
            lastSyncError = state.LastSyncError,
            masterVersion = state.MasterVersion,
            pendingCount = pending,
            failedCount = failed,
            syncedCount = synced,
            legacyUnverifiedCount = legacy,
            outbox = state.SyncOutbox
        });
    }
});

app.MapPost("/api/sync/check-connection", async (IHttpClientFactory httpFactory) =>
{
    var (reachable, err) = await CloudSyncService.CheckConnectionAsync(httpFactory, state, syncLock, CloudApi, stateFile);
    lock (syncLock)
    {
        return Results.Ok(new
        {
            cloudReachable = reachable,
            isOnline = !state.SimulatedOffline && reachable,
            simulatedOffline = state.SimulatedOffline,
            lastConnectionCheckAt = state.LastConnectionCheckAt,
            error = err
        });
    }
});

app.MapPost("/api/sync/toggle", async (IHttpClientFactory httpFactory, ToggleOnlineDto req) =>
{
    lock (syncLock)
    {
        state.SimulatedOffline = !req.IsOnline;
        state.IsOnline = req.IsOnline && state.CloudReachable;
        state.SyncLogs.Insert(0, new SyncLogEntry
        {
            Id = $"LOG-{DateTime.Now:HHmmss}-{Random.Shared.Next(10, 99)}",
            Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Direction = "SISTEM",
            EntityType = "Koneksi",
            Summary = req.IsOnline ? "Simulasi Offline dinonaktifkan (cek koneksi Cloud)" : "Mode Simulasi Offline (Lokal) diaktifkan",
            Status = req.IsOnline ? "Online" : "Offline"
        });
        state.Save(stateFile);
    }

    if (req.IsOnline)
        await CloudSyncService.CheckConnectionAsync(httpFactory, state, syncLock, CloudApi, stateFile);

    lock (syncLock)
    {
        return Results.Ok(new { isOnline = state.IsOnline, simulatedOffline = state.SimulatedOffline, cloudReachable = state.CloudReachable });
    }
});

app.MapPost("/api/sync/push-now", async (IHttpClientFactory httpFactory) =>
{
    var result = await CloudSyncService.PushOutboxAsync(httpFactory, state, syncLock, CloudApi, stateFile);
    return Results.Ok(result);
});

app.MapPost("/api/sync/retry/{id}", async (IHttpClientFactory httpFactory, string id) =>
{
    var result = await CloudSyncService.PushOutboxAsync(httpFactory, state, syncLock, CloudApi, stateFile, id);
    return Results.Ok(result);
});

app.MapPost("/api/sync/pull-now", async (IHttpClientFactory httpFactory) =>
{
    var result = await CloudSyncService.PullFromCloudAsync(httpFactory, state, syncLock, CloudApi, stateFile);
    return Results.Ok(result);
});

app.MapPost("/api/sync/push-report", async (IHttpClientFactory httpFactory) =>
{
    lock (syncLock)
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        var validSales = state.Sales.Where(s => s.Status != "Diretur").ToList();
        var summary = new
        {
            date = today,
            totalTransactions = validSales.Count,
            totalRevenueRp = validSales.Sum(s => s.TotalRp),
            totalShifts = state.Shifts.Count,
            totalDrugs = state.Drugs.Count,
            totalUnits = state.Batches.Sum(b => b.Qty)
        };
        var repId = $"REP-{DateTime.Now:yyyyMMdd-HHmmss}";
        state.AddOutbox("Laporan Operasional", $"Ringkasan operasional {today} ({validSales.Count} trx)", 0m, repId, "REPORT", summary);
        state.Save(stateFile);
    }
    var res = await CloudSyncService.PushOutboxAsync(httpFactory, state, syncLock, CloudApi, stateFile);
    return Results.Ok(res);
});

app.MapPost("/api/stock-requests", async (IHttpClientFactory httpFactory, StockRequestDto req) =>
{
    if (string.IsNullOrWhiteSpace(req.ItemCode) || req.Qty <= 0)
        return Results.BadRequest(new { message = "Kode obat dan jumlah permintaan wajib valid." });

    var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    var localReq = new CentralStockRequestRecord
    {
        ReqId = $"REQ-{Random.Shared.Next(1000, 9999)}",
        Date = now,
        ItemCode = req.ItemCode.Trim(),
        ItemName = req.ItemCode.Trim(),
        Qty = req.Qty,
        Status = "Menunggu Kirim (Offline)"
    };

    bool simOffline;
    lock (syncLock)
    {
        simOffline = state.SimulatedOffline;
        var d = state.Drugs.FirstOrDefault(x => x.Code.Equals(req.ItemCode, StringComparison.OrdinalIgnoreCase));
        if (d != null) localReq.ItemName = d.Name;
    }

    if (!simOffline)
    {
        try
        {
            var client = httpFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(5);
            var resp = await client.PostAsJsonAsync($"{CloudApi}/stock-requests", new { outletId = OutletId, outletName = OutletName, itemCode = req.ItemCode, qty = req.Qty });
            if (resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadFromJsonAsync<CentralStockRequestRecord>();
                if (body != null) localReq = body;
                lock (syncLock)
                {
                    state.CentralStockRequests.Insert(0, localReq);
                    state.SyncLogs.Insert(0, new SyncLogEntry
                    {
                        Id = $"LOG-{DateTime.Now:HHmmss}-{Random.Shared.Next(10, 99)}",
                        Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                        Direction = "LOKAL -> CLOUD",
                        EntityType = "Permintaan Stok",
                        Summary = $"{localReq.ReqId} {localReq.ItemName} ({localReq.Qty}) dikirim ke Pusat",
                        Status = "Berhasil",
                        ItemCount = 1,
                        AcceptedCount = 1
                    });
                    state.Save(stateFile);
                }
                return Results.Ok(localReq);
            }
        }
        catch { }
    }

    // Fallback offline: simpan di lokal & antrean outbox
    lock (syncLock)
    {
        state.CentralStockRequests.Insert(0, localReq);
        state.AddOutbox("Permintaan Stok", $"{localReq.ReqId} {localReq.ItemName} ({localReq.Qty})", 0m, localReq.ReqId, "CREATE",
            new { outletId = OutletId, outletName = OutletName, itemCode = localReq.ItemCode, qty = localReq.Qty });
        state.Save(stateFile);
    }
    return Results.Ok(localReq);
});

app.Run();

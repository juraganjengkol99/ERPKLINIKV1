import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TablePagerComponent } from './shared/table-pager.component';
import { filterRows, paginateRows } from './shared/table-filter';
import { ApotekSaleFormComponent, ApotekSaleModel } from './forms/apotek-sale-form.component';
import { ApotekNarcoticFormComponent, ApotekNarcoticModel } from './forms/apotek-narcotic-form.component';
import { ApotekApiService } from './core/services/apotek-api.service';
import {
  AccessChangeRequest,
  ApotekBatch,
  ApotekSale,
  CashierClosing,
  CashierShift,
  DamagedExpiredRecord,
  DashboardInfo,
  DrugCategory,
  DrugMaster,
  MenuGroup,
  NarcoticRegister,
  PrescriptionItem,
  PrescriptionOrder,
  SaleReturn,
  ShiftScheduleConfig,
  StockMovement,
  StockOpnameRecord,
  SyncLogEntry,
  SyncOutboxItem,
  SyncStatusSummary,
  UserOutlet
} from './core/models/apotek.models';

const APOTEK_MENU: MenuGroup[] = [
  { name: 'Dashboard Outlet', code: 'DB', items: ['Ringkasan Hari Ini', 'Status Koneksi', 'Antrean Sinkronisasi'] },
  { name: 'Penjualan', code: 'PJ', items: ['Resep', 'Penjualan Bebas (OTC)', 'Retur Penjualan', 'Cek Stok Cepat'] },
  { name: 'Kasir', code: 'KS', items: ['Buka Shift', 'Transaksi', 'Tutup Kasir'] },
  { name: 'Pelayanan Farmasi', code: 'FA', items: ['Telaah Resep', 'Peracikan', 'Etiket & Info Obat', 'Narkotika/Psikotropika'] },
  { name: 'Stok Obat', code: 'SO', items: ['Master Obat', 'Kategori Obat', 'Stok per Batch', 'Penerimaan Barang', 'Permintaan ke Pusat', 'Mutasi & Opname', 'Obat Rusak/Expired'] },
  { name: 'Integrasi', code: 'IT', items: ['SATUSEHAT Medication', 'BPJS PRB'] },
  { name: 'Laporan Apotek', code: 'LA', items: ['Penjualan', 'Laporan Shift & Harian', 'Stok', 'Laba', 'Narkotika/Psikotropika', 'Obat Terlaris'] },
  { name: 'Sinkronisasi', code: 'SY', items: ['Status Sinkron Cloud', 'Log Sinkronisasi', 'Sinkron Manual', 'Data Tertunda Offline'] },
  { name: 'Pengguna Outlet', code: 'PO', items: ['Daftar User Outlet', 'Permintaan Perubahan Akses'] },
  { name: 'Pengaturan Lokal', code: 'PL', items: ['Profil Outlet', 'Printer & Perangkat', 'Backup Lokal', 'Versi & Lisensi'] }
];

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule, FormsModule, TablePagerComponent, ApotekSaleFormComponent, ApotekNarcoticFormComponent],
  templateUrl: './app.component.html',
  styleUrl: './app.component.css'
})
export class AppComponent implements OnInit, OnDestroy {
  readonly api = inject(ApotekApiService);
  private pollTimer?: ReturnType<typeof setInterval>;

  readonly outletId = 'apotek';
  readonly outletName = 'Apotek';
  brand = 'Klinik Group';
  where = 'Server lokal · Apotek';

  activeRole = 'Apoteker Penanggung Jawab (Semua Akses)';
  availableRoles = ['Apoteker Penanggung Jawab (Semua Akses)', 'Kasir POS Apotek', 'Petugas Gudang & Stok Obat'];

  isOnline = true;
  connText = 'Terhubung ke VPS';
  connStatus: 'ok' | 'warn' | 'bad' = 'ok';
  masterVersion = 1;

  selectedGroup = 'Dashboard Outlet';
  selectedPage = 'Ringkasan Hari Ini';
  openGroups = new Set<string>(['Dashboard Outlet']);
  menuSearch = '';
  sidebarOpen = false;

  loading = false;
  submitting = false;
  errorBanner = '';
  toastMessage = '';
  toastVisible = false;
  private toastTimeout?: ReturnType<typeof setTimeout>;

  tableSearch = '';
  page = 1;
  pageSize = 10;
  drawerMode: string | null = null;

  // State Data
  todaySalesMillions = 0;
  dashboardInfo: DashboardInfo | null = null;
  categories: DrugCategory[] = [];
  drugs: DrugMaster[] = [];
  batches: ApotekBatch[] = [];
  stockMovements: StockMovement[] = [];
  sales: ApotekSale[] = [];
  selectedSaleDetail: ApotekSale | null = null;
  receiptSale: ApotekSale | null = null;
  receiptSize: '58mm' | '80mm' = '58mm';
  isReprint = false;
  saleReturns: SaleReturn[] = [];
  cashierClosings: CashierClosing[] = [];
  shifts: CashierShift[] = [];
  shiftConfigs: ShiftScheduleConfig[] = [];
  activeShift: CashierShift | null = null;
  prescriptions: PrescriptionOrder[] = [];
  narcoticRegisters: NarcoticRegister[] = [];
  stockOpnames: StockOpnameRecord[] = [];
  damagedExpired: DamagedExpiredRecord[] = [];
  syncOutbox: SyncOutboxItem[] = [];
  syncLogs: SyncLogEntry[] = [];
  syncStatus: SyncStatusSummary | null = null;
  syncingEntity = '';
  users: UserOutlet[] = [];
  accessRequests: AccessChangeRequest[] = [];

  // Forms
  saleForm: ApotekSaleModel = { saleType: 'Penjualan Bebas (OTC)', buyerName: 'Pelanggan Umum', paymentMethod: 'Tunai', paymentReference: '', discountRp: 0, paidRp: 0, items: [] };
  openShiftForm = { shiftType: 'Pagi', cashierName: 'Dina Kasir', openingCashRp: 500000, notes: '' };
  closeShiftForm = { actualCashRp: 500000, notes: '' };
  narcForm: ApotekNarcoticModel = { kfaCode: 'KFA-93009', drugName: 'Codeine 10mg Tablet', patientName: '', patientAddress: '', doctorName: 'Dr. Andi Wijaya', qtyOut: 10 };
  licenseForm = { activationCode: 'KLN-APT3-A9', status: 'Terverifikasi Lokal' };

  catForm = { id: '', name: '', description: '' };
  editingCategory = false;

  drugForm = { code: '', name: '', categoryId: 'CAT-01', unit: 'Tablet', dosageForm: 'Tablet', buyPriceRp: 1000, sellPriceRp: 1500, minStock: 50, isNarcotic: false };
  editingDrug = false;

  receiveForm = { kfaCode: 'KFA-93001', batchNo: '', expiredDate: '2028-12-31', qty: 100, rack: 'APT-A1', buyPriceRp: 0, sellPriceRp: 0, supplierName: 'Gudang Pusat' };
  centralReqForm = { itemCode: 'KFA-93003', qty: 100 };
  returnForm = { trxNo: '', reason: '' };
  closingForm = { cashierName: 'Dina Kasir', shift: 'Pagi', openingCashRp: 500000, actualCashRp: 500000, notes: '' };
  rxForm = { patientName: '', rmNumber: 'RM-00210', doctorName: 'Dr. Andi Wijaya', poliName: 'Poli Umum', payerType: 'Umum' };
  rxCartItems: Array<{ kfaCode: string; drugName: string; dosage: string; frequency: string; qty: number; unit: string; signa: string; notes: string; isCompounded: boolean; unitPriceRp: number }> = [];
  rxItemForm = { kfaCode: 'KFA-93001', dosage: '', frequency: '3x1 sesudah makan', qty: 10, unit: 'Tablet', signa: '3x1 sesudah makan', notes: '', isCompounded: false };
  editingRxItemIndex = -1;
  opnameForm = { kfaCode: 'KFA-93001', batchNo: '', physicalStock: 0, reason: '' };
  damagedForm = { kfaCode: 'KFA-93003', batchNo: '', qty: 1, condition: 'Rusak', reason: '' };
  userForm = { name: '', username: '', role: 'Kasir POS Apotek', strSip: '-' };
  accessReqForm = { userName: 'Dina Kasir', currentRole: 'Kasir POS Apotek', requestedRole: 'Apoteker Penanggung Jawab (Semua Akses)', reason: '' };
  movementFilterCode = '';

  // Reports
  reportFrom = '';
  reportTo = '';
  reportShift = 'Semua Shift';
  reportStockFilter = '';
  reportData: Record<string, unknown> | null = null;
  dailyReportData: Record<string, unknown> | null = null;
  topDrugsData: Array<{ kfaCode: string; drugName: string; totalQty: number; totalRevenueRp: number }> = [];
  etiketPreview: { rx: PrescriptionOrder; item: PrescriptionItem } | null = null;
  rxDispenseQty: Record<string, number> = {};

  get menuGroups(): MenuGroup[] {
    let base = APOTEK_MENU;
    if (this.activeRole === 'Kasir POS Apotek') {
      base = APOTEK_MENU.filter((g) => ['Dashboard Outlet', 'Penjualan', 'Kasir', 'Laporan Apotek'].includes(g.name));
    } else if (this.activeRole === 'Petugas Gudang & Stok Obat') {
      base = APOTEK_MENU.filter((g) => ['Dashboard Outlet', 'Stok Obat', 'Sinkronisasi'].includes(g.name));
    }
    const q = this.menuSearch.trim().toLowerCase();
    if (!q) return base;
    return base
      .map((g) => ({ ...g, items: g.items.filter((i) => i.toLowerCase().includes(q) || g.name.toLowerCase().includes(q)) }))
      .filter((g) => g.items.length > 0);
  }

  get stats() {
    return [
      { label: 'Transaksi hari ini', value: String(this.sales.length) },
      { label: 'Penjualan', value: `Rp ${this.todaySalesMillions.toFixed(1).replace('.', ',')} jt` },
      { label: 'Obat hampir/expired', value: String(this.batches.filter((b) => b.qty > 0 && (b.isNearExpired || b.isExpired)).length) },
      { label: 'Antre sinkron', value: String(this.pendingOutbox.length) }
    ];
  }

  get pendingOutbox(): SyncOutboxItem[] {
    return this.syncOutbox.filter((s) => !s.isLegacyUnverified && s.status !== 'Tersinkron');
  }

  get waitingOutboxCount(): number {
    return this.syncOutbox.filter((s) => !s.isLegacyUnverified && s.status !== 'Tersinkron' && s.status !== 'Gagal').length;
  }

  get failedOutboxCount(): number {
    return this.syncOutbox.filter((s) => !s.isLegacyUnverified && s.status === 'Gagal').length;
  }

  get verifiedSyncedCount(): number {
    return this.syncOutbox.filter((s) => !s.isLegacyUnverified && s.status === 'Tersinkron').length;
  }

  get legacyUnverifiedCount(): number {
    return this.syncOutbox.filter((s) => s.isLegacyUnverified).length;
  }

  get availableBatchesForOpname(): ApotekBatch[] {
    return this.batches.filter((b) => b.code === this.opnameForm.kfaCode);
  }

  get availableBatchesForDamaged(): ApotekBatch[] {
    return this.batches.filter((b) => b.code === this.damagedForm.kfaCode && b.qty > 0);
  }

  filtered<T>(rows: T[]): T[] { return filterRows(rows, this.tableSearch); }
  paged<T>(rows: T[]): T[] { return paginateRows(this.filtered(rows), this.page, this.pageSize); }

  ngOnInit(): void {
    this.api.currentRole = this.activeRole;
    this.api.getSyncStatus(true).subscribe({
      next: (st) => {
        this.syncStatus = st;
        this.isOnline = st.isOnline;
        this.loadAll();
      },
      error: () => this.loadAll()
    });
    this.pollTimer = setInterval(() => {
      if (this.isOnline) this.pullFromCloud();
    }, 15000);
  }

  ngOnDestroy(): void {
    if (this.pollTimer) clearInterval(this.pollTimer);
  }

  private extractErr(err: unknown, fallback: string): string {
    const e = err as { error?: { message?: string }; message?: string };
    return e?.error?.message || e?.message || fallback;
  }

  loadAll(): void {
    this.loading = true;
    this.errorBanner = '';
    this.api.getState().subscribe({
      next: (s) => {
        this.loading = false;
        this.isOnline = Boolean(s['isOnline'] ?? true);
        this.todaySalesMillions = Number(s['todaySalesMillions'] ?? 0);
        this.categories = (s['categories'] as DrugCategory[]) || [];
        this.drugs = (s['drugs'] as DrugMaster[]) || [];
        this.batches = (s['batches'] as ApotekBatch[]) || [];
        this.stockMovements = (s['stockMovements'] as StockMovement[]) || [];
        this.sales = (s['sales'] as ApotekSale[]) || [];
        this.saleReturns = (s['saleReturns'] as SaleReturn[]) || [];
        this.cashierClosings = (s['cashierClosings'] as CashierClosing[]) || [];
        this.shifts = (s['shifts'] as CashierShift[]) || [];
        this.shiftConfigs = (s['shiftConfigs'] as ShiftScheduleConfig[]) || [];
        this.prescriptions = (s['prescriptions'] as PrescriptionOrder[]) || [];
        this.narcoticRegisters = (s['narcoticRegisters'] as NarcoticRegister[]) || [];
        this.stockOpnames = (s['stockOpnames'] as StockOpnameRecord[]) || [];
        this.damagedExpired = (s['damagedExpired'] as DamagedExpiredRecord[]) || [];
        this.syncOutbox = (s['syncOutbox'] as SyncOutboxItem[]) || [];
        this.syncLogs = (s['syncLogs'] as SyncLogEntry[]) || [];
        this.users = (s['users'] as UserOutlet[]) || [];
        this.accessRequests = (s['accessRequests'] as AccessChangeRequest[]) || [];

        // Refresh drugs with computed totalStock from /api/drugs, dashboard, and live shift totals
        this.api.getDrugs().subscribe({ next: (list) => (this.drugs = list) });
        this.api.getDashboard().subscribe({ next: (d) => (this.dashboardInfo = d) });
        this.api.getSyncStatus(false).subscribe({
          next: (st) => {
            this.syncStatus = st;
            this.isOnline = st.isOnline;
            this.connText = st.simulatedOffline
              ? `Simulasi Offline (${st.pendingCount + st.failedCount} antre)`
              : (st.cloudReachable ? 'Terhubung ke Cloud' : `Cloud Tidak Terjangkau (${st.pendingCount + st.failedCount} antre)`);
            this.connStatus = st.isOnline ? 'ok' : (st.failedCount > 0 ? 'bad' : 'warn');
          }
        });
        this.api.getShifts().subscribe({
          next: (list) => {
            this.shifts = list;
            this.activeShift = list.find((sh) => sh.status === 'Aktif') || null;
            if (this.activeShift) {
              this.closeShiftForm.actualCashRp = this.activeShift.expectedCashRp;
            }
          }
        });

        if (!this.returnForm.trxNo && this.sales.length > 0) {
          const validSale = this.sales.find((x) => x.status !== 'Diretur');
          if (validSale) this.returnForm.trxNo = validSale.trxNo;
        }
        if (this.availableBatchesForOpname.length > 0 && !this.opnameForm.batchNo) {
          this.opnameForm.batchNo = this.availableBatchesForOpname[0].batchNo;
          this.opnameForm.physicalStock = this.availableBatchesForOpname[0].qty;
        }
        if (this.availableBatchesForDamaged.length > 0 && !this.damagedForm.batchNo) {
          this.damagedForm.batchNo = this.availableBatchesForDamaged[0].batchNo;
        }

        this.connText = this.isOnline ? 'Terhubung ke VPS' : `Offline (${this.pendingOutbox.length} antre)`;
        this.connStatus = this.isOnline ? 'ok' : 'bad';
      },
      error: (err) => {
        this.loading = false;
        this.errorBanner = this.extractErr(err, 'Gagal memuat data dari server lokal Apotek (:5183).');
      }
    });
  }

  onRoleChange(r: string): void {
    this.activeRole = r;
    this.api.currentRole = r;
    this.errorBanner = '';
    const first = this.menuGroups[0];
    if (first) this.selectPage(first.name, first.items[0]);
    this.showToast(`Role Apotek: ${r}`);
  }

  selectPage(g: string, p: string): void {
    this.selectedGroup = g;
    this.selectedPage = p;
    this.openGroups.add(g);
    this.tableSearch = '';
    this.page = 1;
    this.drawerMode = null;
    this.selectedSaleDetail = null;
    this.receiptSale = null;
    this.errorBanner = '';
    this.sidebarOpen = false;
    if (g === 'Laporan Apotek') this.loadReport();
  }

  // --- CATEGORIES ---
  saveCategory(): void {
    this.errorBanner = '';
    this.submitting = true;
    const req$ = this.editingCategory
      ? this.api.updateCategory(this.catForm.id, { name: this.catForm.name, description: this.catForm.description })
      : this.api.createCategory({ name: this.catForm.name, description: this.catForm.description });
    req$.subscribe({
      next: () => {
        this.submitting = false;
        this.resetCatForm();
        this.loadAll();
        this.showToast('Kategori obat disimpan');
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal menyimpan kategori.');
      }
    });
  }
  editCategory(c: DrugCategory): void { this.catForm = { id: c.id, name: c.name, description: c.description }; this.editingCategory = true; }
  resetCatForm(): void { this.catForm = { id: '', name: '', description: '' }; this.editingCategory = false; }
  deleteCategory(id: string): void {
    this.api.deleteCategory(id).subscribe({
      next: () => { this.loadAll(); this.showToast('Kategori dihapus'); },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal menghapus kategori.'))
    });
  }

  // --- MASTER DRUGS ---
  saveDrug(): void {
    this.errorBanner = '';
    this.submitting = true;
    const req$ = this.editingDrug
      ? this.api.updateDrug(this.drugForm.code, this.drugForm)
      : this.api.createDrug(this.drugForm);
    req$.subscribe({
      next: () => {
        this.submitting = false;
        this.resetDrugForm();
        this.loadAll();
        this.showToast('Master obat disimpan');
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal menyimpan master obat.');
      }
    });
  }
  editDrug(d: DrugMaster): void {
    this.drugForm = {
      code: d.code, name: d.name, categoryId: d.categoryId, unit: d.unit, dosageForm: d.dosageForm,
      buyPriceRp: d.buyPriceRp, sellPriceRp: d.sellPriceRp, minStock: d.minStock, isNarcotic: d.isNarcotic
    };
    this.editingDrug = true;
  }
  resetDrugForm(): void {
    this.drugForm = { code: '', name: '', categoryId: this.categories[0]?.id || 'CAT-01', unit: 'Tablet', dosageForm: 'Tablet', buyPriceRp: 1000, sellPriceRp: 1500, minStock: 50, isNarcotic: false };
    this.editingDrug = false;
  }
  deleteDrug(code: string): void {
    this.api.deleteDrug(code).subscribe({
      next: () => { this.loadAll(); this.showToast('Master obat dihapus'); },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal menghapus master obat.'))
    });
  }

  // --- RECEIVING & STOCK ---
  submitReceiveBatch(): void {
    this.errorBanner = '';
    this.submitting = true;
    this.api.receiveBatch(this.receiveForm).subscribe({
      next: () => {
        this.submitting = false;
        this.receiveForm.batchNo = '';
        this.loadAll();
        this.showToast('Penerimaan batch obat berhasil dicatat ke stok & kartu stok');
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal mencatat penerimaan barang.');
      }
    });
  }

  requestCentralStock(): void {
    this.api.requestCentralStock(this.outletId, this.outletName, this.centralReqForm.itemCode, this.centralReqForm.qty).subscribe({
      next: () => this.showToast(`Permintaan ${this.centralReqForm.qty} unit (${this.centralReqForm.itemCode}) dikirim ke Gudang Pusat`),
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal mengirim permintaan ke Cloud VPS.'))
    });
  }

  // --- POS, SHIFT, RECEIPT, DETAIL, RETURN, CLOSING ---
  openShiftSubmit(): void {
    this.errorBanner = '';
    this.submitting = true;
    this.api.openShift(this.openShiftForm).subscribe({
      next: (sh) => {
        this.submitting = false;
        this.openShiftForm.notes = '';
        this.loadAll();
        this.showToast(`Shift ${sh.shiftType} (${sh.shiftId}) dibuka oleh ${sh.cashierName}`);
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal membuka shift kasir.');
      }
    });
  }

  closeActiveShiftSubmit(): void {
    if (!this.activeShift) return;
    this.errorBanner = '';
    this.submitting = true;
    this.api.closeShift(this.activeShift.shiftId, this.closeShiftForm).subscribe({
      next: (sh) => {
        this.submitting = false;
        this.closeShiftForm.notes = '';
        this.loadAll();
        this.showToast(`Shift ${sh.shiftType} ditutup (Selisih: Rp ${sh.differenceRp.toLocaleString('id-ID')})`);
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal menutup shift kasir.');
      }
    });
  }

  saveShiftConfigs(): void {
    this.errorBanner = '';
    this.submitting = true;
    this.api.updateShiftConfigs(this.shiftConfigs).subscribe({
      next: (cfg) => {
        this.submitting = false;
        this.shiftConfigs = cfg;
        this.showToast('Konfigurasi jam shift disimpan');
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal menyimpan konfigurasi shift.');
      }
    });
  }

  openSaleForm(): void {
    if (!this.activeShift) {
      this.errorBanner = 'Kasir wajib membuka shift terlebih dahulu di menu Kasir -> Buka Shift.';
      return;
    }
    this.saleForm = { saleType: 'Penjualan Bebas (OTC)', buyerName: 'Pelanggan Umum', paymentMethod: 'Tunai', paymentReference: '', discountRp: 0, paidRp: 0, items: [] };
    this.drawerMode = 'sale';
  }

  openPrescriptionPayment(rx: PrescriptionOrder): void {
    if (!this.activeShift) {
      this.errorBanner = 'Kasir wajib membuka shift terlebih dahulu sebelum menerima pembayaran resep.';
      return;
    }
    const cartItems = rx.items
      .filter((it) => it.dispenseStatus !== 'Tidak Tersedia')
      .map((it) => {
        const drug = this.drugs.find((d) => d.code.toLowerCase() === it.kfaCode.toLowerCase());
        const billQty = it.dispensedQty && it.dispensedQty > 0 ? it.dispensedQty : it.qty;
        return {
          kfaCode: it.kfaCode,
          drugName: it.drugName || drug?.name || it.kfaCode,
          qty: billQty,
          unitPriceRp: it.unitPriceRp ?? drug?.sellPriceRp ?? 1000,
          availableStock: drug?.totalStock ?? billQty,
          signa: it.frequency || it.signa || 'Sesuai petunjuk'
        };
      });
    if (cartItems.length === 0) {
      this.errorBanner = 'Tidak ada obat tersedia pada resep ini untuk dibayarkan.';
      return;
    }
    const total = cartItems.reduce((s, i) => s + i.qty * i.unitPriceRp, 0);
    this.saleForm = {
      saleType: rx.payerType?.toLowerCase().includes('bpjs') ? 'BPJS PRB' : 'Resep Dokter',
      buyerName: rx.patientName,
      paymentMethod: rx.payerType?.toLowerCase().includes('bpjs') ? 'Klaim BPJS PRB' : 'Tunai',
      paymentReference: '',
      discountRp: 0,
      paidRp: total,
      rxNo: rx.rxNo,
      items: cartItems
    };
    this.selectedGroup = 'Kasir';
    this.selectedPage = 'Transaksi';
    this.openGroups.add('Kasir');
    this.drawerMode = 'sale';
  }

  submitSale(): void {
    this.errorBanner = '';
    this.submitting = true;
    const payload = {
      saleType: this.saleForm.saleType,
      buyerName: this.saleForm.buyerName,
      paymentMethod: this.saleForm.paymentMethod,
      paymentReference: this.saleForm.paymentReference || undefined,
      discountRp: this.saleForm.discountRp,
      paidRp: this.saleForm.paidRp,
      rxNo: this.saleForm.rxNo || undefined,
      items: this.saleForm.items.map((i) => ({ kfaCode: i.kfaCode, qty: i.qty, signa: i.signa }))
    };
    this.api.submitSale(payload).subscribe({
      next: (sale) => {
        this.submitting = false;
        this.drawerMode = null;
        this.selectedSaleDetail = sale;
        this.receiptSale = sale;
        this.isReprint = false;
        this.loadAll();
        if (this.isOnline) this.syncNow();
        this.showToast(`Transaksi ${sale.trxNo} lunas & siap cetak struk`);
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal memproses transaksi POS.');
      }
    });
  }

  openReceipt(trxNo: string, reprint = true): void {
    this.errorBanner = '';
    this.api.getSaleDetail(trxNo).subscribe({
      next: (s) => {
        this.receiptSale = s;
        this.isReprint = reprint;
      },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal memuat struk transaksi.'))
    });
  }

  printThermalReceipt(): void {
    document.body.classList.add('printing-receipt');
    window.print();
    setTimeout(() => document.body.classList.remove('printing-receipt'), 500);
  }

  viewSaleDetail(trxNo: string): void {
    this.api.getSaleDetail(trxNo).subscribe({
      next: (s) => (this.selectedSaleDetail = s),
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal memuat detail transaksi.'))
    });
  }

  submitReturn(): void {
    this.errorBanner = '';
    this.submitting = true;
    this.api.submitReturn(this.returnForm).subscribe({
      next: (ret) => {
        this.submitting = false;
        this.returnForm.reason = '';
        this.loadAll();
        this.showToast(`Retur ${ret.returnId} berhasil diproses & stok dikembalikan`);
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal memproses retur penjualan.');
      }
    });
  }

  submitClosing(): void {
    this.errorBanner = '';
    this.submitting = true;
    this.api.closeCashier(this.closingForm).subscribe({
      next: (c) => {
        this.submitting = false;
        this.loadAll();
        this.showToast(`Tutup kasir ${c.closingId} berhasil (Selisih: Rp ${c.differenceRp.toLocaleString('id-ID')})`);
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal melakukan tutup kasir.');
      }
    });
  }

  // --- PRESCRIPTIONS (Multi-Drug Cart) ---
  onRxDrugChange(): void {
    const drug = this.drugs.find((d) => d.code === this.rxItemForm.kfaCode);
    if (drug?.unit) this.rxItemForm.unit = drug.unit;
  }

  addRxItem(): void {
    const drug = this.drugs.find(d => d.code === this.rxItemForm.kfaCode);
    const freq = (this.rxItemForm.frequency || this.rxItemForm.signa || '').trim();
    const item = {
      kfaCode: this.rxItemForm.kfaCode,
      drugName: drug?.name || this.rxItemForm.kfaCode,
      dosage: this.rxItemForm.dosage,
      frequency: freq,
      qty: this.rxItemForm.qty,
      unit: this.rxItemForm.unit || drug?.unit || 'Tablet',
      signa: freq,
      notes: this.rxItemForm.notes,
      isCompounded: this.rxItemForm.isCompounded,
      unitPriceRp: drug?.sellPriceRp ?? 0
    };
    if (this.editingRxItemIndex >= 0) {
      this.rxCartItems[this.editingRxItemIndex] = item;
      this.editingRxItemIndex = -1;
    } else {
      this.rxCartItems.push(item);
    }
    this.resetRxItemForm();
  }

  editRxItem(index: number): void {
    const it = this.rxCartItems[index];
    this.rxItemForm = {
      kfaCode: it.kfaCode, dosage: it.dosage, frequency: it.frequency || it.signa,
      qty: it.qty, unit: it.unit, signa: it.frequency || it.signa, notes: it.notes, isCompounded: it.isCompounded
    };
    this.editingRxItemIndex = index;
  }

  removeRxItem(index: number): void {
    this.rxCartItems.splice(index, 1);
    if (this.editingRxItemIndex === index) this.editingRxItemIndex = -1;
  }

  resetRxItemForm(): void {
    this.rxItemForm = { kfaCode: this.drugs[0]?.code || 'KFA-93001', dosage: '', frequency: '3x1 sesudah makan', qty: 10, unit: 'Tablet', signa: '3x1 sesudah makan', notes: '', isCompounded: false };
  }

  get rxCartTotal(): number {
    return this.rxCartItems.reduce((s, it) => s + it.qty * it.unitPriceRp, 0);
  }

  submitNewPrescription(): void {
    this.errorBanner = '';
    if (this.rxCartItems.length === 0) {
      this.errorBanner = 'Tambahkan minimal 1 obat ke keranjang resep.';
      return;
    }
    this.submitting = true;
    this.api.createPrescription({
      patientName: this.rxForm.patientName,
      rmNumber: this.rxForm.rmNumber,
      doctorName: this.rxForm.doctorName,
      poliName: this.rxForm.poliName,
      payerType: this.rxForm.payerType,
      items: this.rxCartItems.map(it => ({
        kfaCode: it.kfaCode, qty: it.qty, signa: it.signa,
        dosage: it.dosage, frequency: it.frequency, unit: it.unit, notes: it.notes,
        isCompounded: it.isCompounded
      }))
    }).subscribe({
      next: (rx) => {
        this.submitting = false;
        this.rxForm.patientName = '';
        this.rxCartItems = [];
        this.loadAll();
        this.showToast(`Resep ${rx.rxNo} (${rx.items.length} obat) masuk ke antrean farmasi`);
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal membuat resep.');
      }
    });
  }

  getDispenseQty(rx: PrescriptionOrder, it: PrescriptionItem, index: number): number {
    const key = `${rx.rxNo}:${index}:${it.kfaCode}`;
    const remaining = Math.max(0, it.qty - (it.dispensedQty ?? 0));
    return this.rxDispenseQty[key] !== undefined ? this.rxDispenseQty[key] : remaining;
  }

  setDispenseQty(rx: PrescriptionOrder, it: PrescriptionItem, index: number, val: unknown): void {
    const key = `${rx.rxNo}:${index}:${it.kfaCode}`;
    const remaining = Math.max(0, it.qty - (it.dispensedQty ?? 0));
    this.rxDispenseQty[key] = Math.max(0, Math.min(remaining, Number(val) || 0));
  }

  advancePrescription(rx: PrescriptionOrder, nextStatus: string, markEtiket = false): void {
    this.errorBanner = '';
    const body: {
      status: string;
      telaahNotes?: string;
      etiketPrinted?: boolean;
      allowPartial?: boolean;
      dispenseItems?: Array<{ kfaCode: string; dispensedQty: number; notes?: string; etiketPrinted?: boolean }>;
    } = {
      status: nextStatus,
      telaahNotes: rx.telaahNotes || 'Telaah klinis & farmasetik sesuai',
      etiketPrinted: markEtiket ? true : rx.etiketPrinted
    };
    if (nextStatus === 'Diserahkan') {
      body.allowPartial = true;
      body.dispenseItems = rx.items.map((it, idx) => ({
        kfaCode: it.kfaCode,
        dispensedQty: this.getDispenseQty(rx, it, idx),
        etiketPrinted: markEtiket ? true : it.etiketPrinted
      }));
    }
    this.api.updatePrescriptionStatus(rx.rxNo, body).subscribe({
      next: (updated) => {
        this.loadAll();
        this.showToast(`Resep ${rx.rxNo} -> ${updated.status}`);
      },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal memperbarui status resep.'))
    });
  }

  printItemEtiket(rx: PrescriptionOrder, item: PrescriptionItem): void {
    this.etiketPreview = { rx, item };
    item.etiketPrinted = true;
    this.api.updatePrescriptionStatus(rx.rxNo, {
      status: rx.status,
      telaahNotes: rx.telaahNotes,
      dispenseItems: [{ kfaCode: item.kfaCode, dispensedQty: item.dispensedQty ?? 0, etiketPrinted: true }]
    }).subscribe({
      next: () => {
        this.loadAll();
        this.showToast(`Etiket ${item.drugName} (${rx.rxNo}) siap dicetak`);
      },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal mencatat cetak etiket item.'))
    });
  }

  printEtiketSheet(): void {
    window.print();
  }

  // --- NARCOTICS ---
  submitNarcotic(): void {
    this.errorBanner = '';
    this.submitting = true;
    this.api.submitNarcotic(this.narcForm).subscribe({
      next: (rec) => {
        this.submitting = false;
        this.narcForm.patientName = '';
        this.narcForm.patientAddress = '';
        this.drawerMode = null;
        this.loadAll();
        this.showToast(`Register SIPNAP ${rec.regId} dicatat (Sisa stok: ${rec.remainingStock})`);
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal mencatat register narkotika.');
      }
    });
  }

  // --- OPNAME & DAMAGED ---
  onOpnameDrugChange(): void {
    const first = this.availableBatchesForOpname[0];
    this.opnameForm.batchNo = first?.batchNo || '';
    this.opnameForm.physicalStock = first?.qty || 0;
  }

  submitOpname(): void {
    this.errorBanner = '';
    this.submitting = true;
    this.api.createOpname(this.opnameForm).subscribe({
      next: () => {
        this.submitting = false;
        this.opnameForm.reason = '';
        this.loadAll();
        this.showToast('Usulan stok opname dicatat (Menunggu persetujuan Apoteker)');
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal mencatat stok opname.');
      }
    });
  }

  approveOpname(opnameId: string): void {
    this.api.approveOpname(opnameId).subscribe({
      next: () => { this.loadAll(); this.showToast(`Opname ${opnameId} disetujui & stok diperbarui`); },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal menyetujui opname.'))
    });
  }

  rejectOpname(opnameId: string): void {
    this.api.rejectOpname(opnameId).subscribe({
      next: () => { this.loadAll(); this.showToast(`Opname ${opnameId} ditolak`); },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal menolak opname.'))
    });
  }

  onDamagedDrugChange(): void {
    this.damagedForm.batchNo = this.availableBatchesForDamaged[0]?.batchNo || '';
  }

  submitDamaged(): void {
    this.errorBanner = '';
    this.submitting = true;
    this.api.createDamagedExpired(this.damagedForm).subscribe({
      next: () => {
        this.submitting = false;
        this.damagedForm.reason = '';
        this.loadAll();
        this.showToast('Pengeluaran obat rusak/expired dicatat ke kartu stok');
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal mencatat obat rusak/expired.');
      }
    });
  }

  // --- REPORTS ---
  loadReport(): void {
    const map: Record<string, string> = {
      Penjualan: 'sales',
      'Laporan Shift & Harian': 'shifts',
      Stok: 'stock',
      Laba: 'profit',
      'Narkotika/Psikotropika': 'narcotics',
      'Obat Terlaris': 'top-drugs'
    };
    const type = map[this.selectedPage] || 'sales';
    if (type === 'shifts') {
      this.api.getReport('shifts', this.reportFrom, this.reportTo, undefined, this.reportShift).subscribe({
        next: (r) => (this.reportData = r),
        error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal memuat laporan shift.'))
      });
      this.api.getReport('daily', this.reportFrom, this.reportTo, undefined, this.reportShift).subscribe({
        next: (r) => (this.dailyReportData = r),
        error: () => { }
      });
    } else if (type === 'top-drugs') {
      this.api.getReport('top-drugs', this.reportFrom, this.reportTo).subscribe({
        next: (r) => (this.topDrugsData = r as unknown as typeof this.topDrugsData),
        error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal memuat laporan obat terlaris.'))
      });
    } else if (type === 'stock') {
      this.api.getReport('stock', undefined, undefined, this.reportStockFilter).subscribe({
        next: (r) => (this.reportData = r),
        error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal memuat laporan stok.'))
      });
    } else {
      this.api.getReport(type, this.reportFrom, this.reportTo).subscribe({
        next: (r) => (this.reportData = r),
        error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal memuat laporan.'))
      });
    }
  }

  resetReportFilters(): void {
    this.reportFrom = '';
    this.reportTo = '';
    this.reportShift = 'Semua Shift';
    this.reportStockFilter = '';
    this.loadReport();
  }

  get reportByShiftRows(): Array<Record<string, unknown>> {
    return (this.reportData?.['byShift'] as Array<Record<string, unknown>>) || [];
  }

  exportReportCsv(): void {
    const map: Record<string, string> = {
      Penjualan: 'sales',
      Stok: 'stock',
      'Narkotika/Psikotropika': 'narcotics'
    };
    const type = map[this.selectedPage] || 'sales';
    window.open(this.api.exportCsvUrl(type, this.reportFrom, this.reportTo), '_blank');
  }

  // --- USERS & ACCESS ---
  submitUser(): void {
    this.errorBanner = '';
    this.submitting = true;
    this.api.createUser(this.userForm).subscribe({
      next: () => {
        this.submitting = false;
        this.userForm = { name: '', username: '', role: 'Kasir POS Apotek', strSip: '-' };
        this.loadAll();
        this.showToast('Pengguna outlet ditambahkan');
      },
      error: (err) => {
        this.submitting = false;
        this.errorBanner = this.extractErr(err, 'Gagal menambahkan pengguna.');
      }
    });
  }

  toggleUserStatus(u: UserOutlet): void {
    const next = u.status === 'Aktif' ? 'Nonaktif' : 'Aktif';
    this.api.updateUser(u.name, { status: next }).subscribe({
      next: () => { this.loadAll(); this.showToast(`Status ${u.name} -> ${next}`); },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal mengubah status user.'))
    });
  }

  deleteUser(name: string): void {
    this.api.deleteUser(name).subscribe({
      next: () => { this.loadAll(); this.showToast('Pengguna dihapus'); },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal menghapus user.'))
    });
  }

  submitAccessRequest(): void {
    this.errorBanner = '';
    this.api.createAccessRequest(this.accessReqForm).subscribe({
      next: () => { this.accessReqForm.reason = ''; this.loadAll(); this.showToast('Permintaan perubahan akses diajukan'); },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal mengajukan permintaan akses.'))
    });
  }

  // --- SYNC & SETTINGS ---
  checkCloudConnection(): void {
    this.errorBanner = '';
    this.api.checkConnection().subscribe({
      next: (r) => {
        this.loadAll();
        if (r.cloudReachable) this.showToast('Koneksi Cloud terhubung');
        else this.errorBanner = `Cloud tidak terjangkau: ${r.error || 'Timeout/Offline'}`;
      },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal memeriksa koneksi Cloud.'))
    });
  }

  toggleOnlineMode(): void {
    const nextOnline = !this.isOnline;
    this.api.toggleOnline(nextOnline).subscribe({
      next: (r) => {
        this.isOnline = r.isOnline;
        this.loadAll();
        if (r.isOnline) this.syncNow();
        else this.showToast('Mode simulasi offline diaktifkan');
      },
      error: (err) => (this.errorBanner = this.extractErr(err, 'Gagal mengubah mode koneksi.'))
    });
  }

  syncNow(): void {
    const types = [...new Set(this.pendingOutbox.map((x) => x.entityType))];
    this.syncingEntity = types.length > 0 ? types.join(', ') : 'Pemeriksaan Antrean';
    this.errorBanner = '';
    this.api.pushNow().subscribe({
      next: (r) => {
        this.syncingEntity = '';
        this.loadAll();
        if (r.synced) {
          this.pullFromCloud();
          this.showToast(r.message || 'Sinkronisasi berhasil dikonfirmasi Cloud');
        } else {
          this.errorBanner = r.message || 'Sinkronisasi gagal atau belum dikonfirmasi Cloud.';
        }
      },
      error: (err) => {
        this.syncingEntity = '';
        this.errorBanner = this.extractErr(err, 'Gagal menghubungi server lokal saat sinkronisasi.');
      }
    });
  }

  retryOutbox(id: string): void {
    const item = this.syncOutbox.find((x) => x.id === id);
    this.syncingEntity = item ? `${item.entityType} (${item.id})` : id;
    this.errorBanner = '';
    this.api.retryOutboxItem(id).subscribe({
      next: (r) => {
        this.syncingEntity = '';
        this.loadAll();
        if (r.synced && r.accepted > 0) this.showToast(r.message || 'Item berhasil dikirim ulang');
        else this.errorBanner = r.message || 'Percobaan ulang gagal.';
      },
      error: (err) => {
        this.syncingEntity = '';
        this.errorBanner = this.extractErr(err, 'Gagal mencoba ulang pengiriman.');
      }
    });
  }

  pullFromCloud(manual = false): void {
    this.api.pullNow().subscribe({
      next: (r) => {
        if (r?.pulled) {
          if (r.masterVersion) this.masterVersion = r.masterVersion;
          if ((r.drugsUpdated || 0) > 0 || (r.usersSynced || 0) > 0 || (r.transfersApplied || 0) > 0) {
            this.loadAll();
          }
          if (manual) this.showToast(r.message || 'Pull master dari Cloud selesai');
        } else if (manual) {
          this.errorBanner = r?.message || 'Gagal pull data master dari Cloud.';
        }
      },
      error: (err) => {
        if (manual) this.errorBanner = this.extractErr(err, 'Gagal pull data master dari Cloud.');
      }
    });
  }

  pushReportNow(): void {
    this.syncingEntity = 'Laporan Operasional';
    this.api.pushReportNow().subscribe({
      next: (r) => {
        this.syncingEntity = '';
        this.loadAll();
        if (r.synced) this.showToast(r.message || 'Ringkasan laporan dikirim ke Cloud');
        else this.errorBanner = r.message || 'Gagal mengirim ringkasan laporan.';
      },
      error: (err) => {
        this.syncingEntity = '';
        this.errorBanner = this.extractErr(err, 'Gagal mengirim laporan.');
      }
    });
  }

  verifyLicense(): void {
    this.api.verifyLicense(this.licenseForm.activationCode).subscribe({
      next: (r) => {
        this.licenseForm.status = `Terverifikasi Resmi (${r.outletName})`;
        this.showToast('Lisensi Apotek aktif');
      },
      error: () => (this.errorBanner = 'Gagal memverifikasi lisensi ke Cloud VPS.')
    });
  }

  downloadBackupJson(): void {
    this.api.getState().subscribe({
      next: (s) => {
        const blob = new Blob([JSON.stringify(s, null, 2)], { type: 'application/json' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `apotek-local-backup-${new Date().toISOString().slice(0, 10)}.json`;
        a.click();
        URL.revokeObjectURL(url);
        this.showToast('Backup JSON berhasil diunduh');
      }
    });
  }

  get filteredMovements(): StockMovement[] {
    if (!this.movementFilterCode) return this.stockMovements;
    return this.stockMovements.filter((m) => m.kfaCode === this.movementFilterCode);
  }

  get reportRows(): Array<Record<string, unknown>> {
    return (this.reportData?.['rows'] as Array<Record<string, unknown>>) || [];
  }
  get dailyReportRows(): Array<Record<string, unknown>> {
    return (this.dailyReportData?.['rows'] as Array<Record<string, unknown>>) || [];
  }
  num(v: unknown): number { return Number(v) || 0; }

  isGroupOpen(g: string): boolean { return this.menuSearch.trim().length > 0 || this.openGroups.has(g); }
  toggleGroup(g: string, e: Event): void { e.preventDefault(); if (this.openGroups.has(g)) this.openGroups.delete(g); else this.openGroups.add(g); }
  toggleTheme(): void { const r = document.documentElement; r.dataset['theme'] = getComputedStyle(r).colorScheme === 'dark' ? 'light' : 'dark'; }
  printPage(): void { window.print(); }
  showToast(msg: string): void {
    this.toastMessage = msg;
    this.toastVisible = true;
    if (this.toastTimeout) clearTimeout(this.toastTimeout);
    this.toastTimeout = setTimeout(() => (this.toastVisible = false), 2800);
  }
}

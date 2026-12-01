export interface MenuGroup {
  name: string;
  code: string;
  items: string[];
}

export interface UserOutlet {
  id: string;
  name: string;
  username: string;
  role: string;
  outlet: string;
  status: string;
  syncStatus: string;
  strSip: string;
}

export interface AccessChangeRequest {
  id: string;
  userName: string;
  currentRole: string;
  requestedRole: string;
  reason: string;
  status: string;
  createdAt: string;
}

export interface DrugCategory {
  id: string;
  name: string;
  description: string;
  isActive: boolean;
  createdAt: string;
}

export interface DrugMaster {
  code: string;
  name: string;
  categoryId: string;
  categoryName: string;
  unit: string;
  dosageForm: string;
  buyPriceRp: number;
  sellPriceRp: number;
  minStock: number;
  isNarcotic: boolean;
  isActive: boolean;
  createdAt: string;
  totalStock?: number;
}

export interface ApotekBatch {
  id: string;
  code: string;
  name: string;
  batchNo: string;
  expiredDate: string;
  qty: number;
  rack: string;
  isNearExpired: boolean;
  isExpired: boolean;
  buyPriceRp: number;
  sellPriceRp: number;
  supplierName: string;
  receivedAt: string;
}

export interface StockMovement {
  id: string;
  timestamp: string;
  date: string;
  kfaCode: string;
  drugName: string;
  batchNo: string;
  type: string;
  refNo: string;
  qtyIn: number;
  qtyOut: number;
  balanceAfter: number;
  actor: string;
  notes: string;
}

export interface SaleItemDetail {
  kfaCode: string;
  drugName: string;
  batchNo: string;
  qty: number;
  unitPriceRp: number;
  buyPriceRp: number;
  subtotalRp: number;
  signa: string;
}

export interface ApotekSale {
  trxNo: string;
  date: string;
  time: string;
  type: string;
  buyer: string;
  items: string;
  signa: string;
  displayTotal: string;
  amountMillions: number;
  subtotalRp: number;
  discountRp: number;
  totalRp: number;
  paidRp: number;
  changeRp: number;
  paymentMethod: string;
  paymentReference?: string;
  pharmacist: string;
  status: string;
  rxNo?: string;
  shiftId?: string;
  shiftName?: string;
  itemsDetail: SaleItemDetail[];
}

export interface SaleReturn {
  returnId: string;
  trxNo: string;
  date: string;
  time: string;
  buyerName: string;
  reason: string;
  refundRp: number;
  pharmacist: string;
  items: Array<{ kfaCode: string; drugName: string; batchNo: string; qty: number; refundRp: number }>;
}

export interface CashierClosing {
  closingId: string;
  date: string;
  closedAt: string;
  cashierName: string;
  shift: string;
  openingCashRp: number;
  totalSalesCount: number;
  cashSalesRp: number;
  nonCashSalesRp: number;
  totalReturnsRp: number;
  expectedCashRp: number;
  actualCashRp: number;
  differenceRp: number;
  notes: string;
}

export interface PrescriptionItem {
  kfaCode: string;
  drugName: string;
  dosage?: string;
  frequency?: string;
  qty: number;
  unit?: string;
  signa: string;
  notes?: string;
  isCompounded: boolean;
  unitPriceRp?: number;
  subtotalRp?: number;
  dispensedQty?: number;
  dispenseStatus?: string;
  dispenseNotes?: string;
  etiketPrinted?: boolean;
}

export interface PrescriptionOrder {
  rxNo: string;
  date: string;
  createdAt: string;
  patientName: string;
  rmNumber: string;
  doctorName: string;
  poliName: string;
  payerType: string;
  status: string;
  telaahNotes: string;
  pharmacist: string;
  etiketPrinted: boolean;
  dispensedAt?: string;
  paymentStatus?: string;
  trxNo?: string;
  paidAt?: string;
  paymentMethod?: string;
  totalRp?: number;
  items: PrescriptionItem[];
}

export interface ShiftScheduleConfig {
  shiftType: string;
  startTime: string;
  endTime: string;
}

export interface CashierShift {
  shiftId: string;
  shiftType: string;
  cashierName: string;
  openedAt: string;
  closedAt?: string;
  openingCashRp: number;
  status: 'Aktif' | 'Ditutup';
  totalSalesCount: number;
  prescriptionSalesCount: number;
  prescriptionSalesRp: number;
  directSalesCount: number;
  directSalesRp: number;
  cashSalesRp: number;
  nonCashSalesRp: number;
  totalReturnsRp: number;
  expectedCashRp: number;
  actualCashRp: number;
  differenceRp: number;
  notes: string;
}

export interface NarcoticRegister {
  regId: string;
  date: string;
  kfaCode: string;
  drugName: string;
  patientName: string;
  patientAddress: string;
  doctorName: string;
  qtyOut: number;
  remainingStock: number;
  pharmacist: string;
}

export interface StockOpnameRecord {
  opnameId: string;
  date: string;
  kfaCode: string;
  drugName: string;
  batchNo: string;
  systemStock: number;
  physicalStock: number;
  difference: number;
  reason: string;
  status: string;
  createdBy: string;
  approvedBy?: string;
  approvedAt?: string;
}

export interface DamagedExpiredRecord {
  id: string;
  date: string;
  kfaCode: string;
  drugName: string;
  batchNo: string;
  expiredDate: string;
  qty: number;
  condition: string;
  reason: string;
  actor: string;
}

export interface SyncOutboxItem {
  id: string;
  idempotencyKey?: string;
  entityId?: string;
  entityType: string;
  action?: string;
  summary: string;
  amountMillions: number;
  createdAt: string;
  status: 'Menunggu' | 'Menunggu (Offline)' | 'Gagal' | 'Tersinkron';
  retryCount?: number;
  lastAttemptAt?: string;
  syncedAt?: string;
  lastError?: string;
  isLegacyUnverified?: boolean;
}

export interface SyncLogEntry {
  id: string;
  timestamp: string;
  direction: string;
  entityType: string;
  summary: string;
  status: string;
  errorMessage?: string;
  itemCount?: number;
  acceptedCount?: number;
}

export interface SyncStatusSummary {
  isOnline: boolean;
  simulatedOffline: boolean;
  cloudReachable: boolean;
  lastConnectionCheckAt?: string;
  lastConnectionError?: string;
  lastSyncAt?: string;
  lastPullAt?: string;
  lastSyncError?: string;
  masterVersion: number;
  pendingCount: number;
  failedCount: number;
  syncedCount: number;
  legacyUnverifiedCount: number;
  outbox: SyncOutboxItem[];
}

export interface DashboardInfo {
  stats: Array<{ label: string; value: string }>;
  lowStockCount: number;
  pendingPrescriptions: number;
  connections: Array<{ name: string; status: string; label: string }>;
  offlineMessage: string;
}

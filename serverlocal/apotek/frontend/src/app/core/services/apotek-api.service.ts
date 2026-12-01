import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Observable } from 'rxjs';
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
  NarcoticRegister,
  PrescriptionOrder,
  SaleReturn,
  ShiftScheduleConfig,
  StockMovement,
  StockOpnameRecord,
  SyncLogEntry,
  SyncStatusSummary,
  UserOutlet
} from '../models/apotek.models';

@Injectable({ providedIn: 'root' })
export class ApotekApiService {
  private readonly http = inject(HttpClient);
  readonly localApi = 'http://localhost:5183/api';
  readonly cloudSyncApi = 'http://localhost:5180/api';
  currentRole = 'Apoteker Penanggung Jawab (Semua Akses)';

  private headers(): HttpHeaders {
    return new HttpHeaders({ 'X-Apotek-Role': this.currentRole });
  }

  getState(): Observable<Record<string, unknown>> {
    return this.http.get<Record<string, unknown>>(`${this.localApi}/state`, { headers: this.headers() });
  }

  getDashboard(): Observable<DashboardInfo> {
    return this.http.get<DashboardInfo>(`${this.localApi}/dashboard`, { headers: this.headers() });
  }

  // Categories
  getCategories(): Observable<DrugCategory[]> {
    return this.http.get<DrugCategory[]>(`${this.localApi}/categories`, { headers: this.headers() });
  }
  createCategory(body: { name: string; description: string }): Observable<DrugCategory> {
    return this.http.post<DrugCategory>(`${this.localApi}/categories`, body, { headers: this.headers() });
  }
  updateCategory(id: string, body: { name: string; description: string; isActive?: boolean }): Observable<DrugCategory> {
    return this.http.put<DrugCategory>(`${this.localApi}/categories/${encodeURIComponent(id)}`, body, { headers: this.headers() });
  }
  deleteCategory(id: string): Observable<unknown> {
    return this.http.delete(`${this.localApi}/categories/${encodeURIComponent(id)}`, { headers: this.headers() });
  }

  // Master Drugs
  getDrugs(): Observable<DrugMaster[]> {
    return this.http.get<DrugMaster[]>(`${this.localApi}/drugs`, { headers: this.headers() });
  }
  createDrug(body: Partial<DrugMaster>): Observable<DrugMaster> {
    return this.http.post<DrugMaster>(`${this.localApi}/drugs`, body, { headers: this.headers() });
  }
  updateDrug(code: string, body: Partial<DrugMaster>): Observable<DrugMaster> {
    return this.http.put<DrugMaster>(`${this.localApi}/drugs/${encodeURIComponent(code)}`, body, { headers: this.headers() });
  }
  deleteDrug(code: string): Observable<unknown> {
    return this.http.delete(`${this.localApi}/drugs/${encodeURIComponent(code)}`, { headers: this.headers() });
  }

  // Batches & Movements
  getBatches(): Observable<ApotekBatch[]> {
    return this.http.get<ApotekBatch[]>(`${this.localApi}/batches`, { headers: this.headers() });
  }
  receiveBatch(body: {
    kfaCode: string; batchNo: string; expiredDate: string; qty: number;
    rack?: string; buyPriceRp?: number; sellPriceRp?: number; supplierName?: string;
  }): Observable<ApotekBatch> {
    return this.http.post<ApotekBatch>(`${this.localApi}/batches/receive`, body, { headers: this.headers() });
  }
  getStockMovements(kfaCode?: string): Observable<StockMovement[]> {
    const q = kfaCode ? `?kfaCode=${encodeURIComponent(kfaCode)}` : '';
    return this.http.get<StockMovement[]>(`${this.localApi}/stock-movements${q}`, { headers: this.headers() });
  }

  // POS, Returns, Closing
  submitSale(body: unknown): Observable<ApotekSale> {
    return this.http.post<ApotekSale>(`${this.localApi}/pos/sale`, body, { headers: this.headers() });
  }
  getSaleDetail(trxNo: string): Observable<ApotekSale> {
    return this.http.get<ApotekSale>(`${this.localApi}/pos/sales/${encodeURIComponent(trxNo)}`, { headers: this.headers() });
  }
  submitReturn(body: { trxNo: string; reason: string }): Observable<SaleReturn> {
    return this.http.post<SaleReturn>(`${this.localApi}/pos/return`, body, { headers: this.headers() });
  }
  closeCashier(body: { cashierName: string; shift: string; openingCashRp: number; actualCashRp: number; notes?: string }): Observable<CashierClosing> {
    return this.http.post<CashierClosing>(`${this.localApi}/cashier/close`, body, { headers: this.headers() });
  }

  // Shifts & Config
  getShiftConfigs(): Observable<ShiftScheduleConfig[]> {
    return this.http.get<ShiftScheduleConfig[]>(`${this.localApi}/shifts/config`, { headers: this.headers() });
  }
  updateShiftConfigs(configs: ShiftScheduleConfig[]): Observable<ShiftScheduleConfig[]> {
    return this.http.put<ShiftScheduleConfig[]>(`${this.localApi}/shifts/config`, configs, { headers: this.headers() });
  }
  getShifts(): Observable<CashierShift[]> {
    return this.http.get<CashierShift[]>(`${this.localApi}/shifts`, { headers: this.headers() });
  }
  getActiveShift(): Observable<{ active: boolean; shift: CashierShift | null }> {
    return this.http.get<{ active: boolean; shift: CashierShift | null }>(`${this.localApi}/shifts/active`, { headers: this.headers() });
  }
  openShift(body: { shiftType: string; cashierName: string; openingCashRp: number; notes?: string }): Observable<CashierShift> {
    return this.http.post<CashierShift>(`${this.localApi}/shifts/open`, body, { headers: this.headers() });
  }
  closeShift(shiftId: string, body: { actualCashRp: number; notes?: string }): Observable<CashierShift> {
    return this.http.post<CashierShift>(`${this.localApi}/shifts/${encodeURIComponent(shiftId)}/close`, body, { headers: this.headers() });
  }

  // Prescriptions
  createPrescription(body: unknown): Observable<PrescriptionOrder> {
    return this.http.post<PrescriptionOrder>(`${this.localApi}/prescriptions`, body, { headers: this.headers() });
  }
  updatePrescriptionStatus(
    rxNo: string,
    body: {
      status: string;
      telaahNotes?: string;
      etiketPrinted?: boolean;
      allowPartial?: boolean;
      dispenseItems?: Array<{ kfaCode: string; dispensedQty: number; notes?: string; etiketPrinted?: boolean }>;
    }
  ): Observable<PrescriptionOrder> {
    return this.http.put<PrescriptionOrder>(`${this.localApi}/prescriptions/${encodeURIComponent(rxNo)}/status`, body, { headers: this.headers() });
  }

  // Narcotics
  submitNarcotic(body: unknown): Observable<NarcoticRegister> {
    return this.http.post<NarcoticRegister>(`${this.localApi}/pharmacy/narcotics`, body, { headers: this.headers() });
  }

  // Opname & Damaged/Expired
  createOpname(body: { kfaCode: string; batchNo: string; physicalStock: number; reason: string }): Observable<StockOpnameRecord> {
    return this.http.post<StockOpnameRecord>(`${this.localApi}/stock-opnames`, body, { headers: this.headers() });
  }
  approveOpname(opnameId: string): Observable<StockOpnameRecord> {
    return this.http.post<StockOpnameRecord>(`${this.localApi}/stock-opnames/${encodeURIComponent(opnameId)}/approve`, {}, { headers: this.headers() });
  }
  rejectOpname(opnameId: string): Observable<StockOpnameRecord> {
    return this.http.post<StockOpnameRecord>(`${this.localApi}/stock-opnames/${encodeURIComponent(opnameId)}/reject`, {}, { headers: this.headers() });
  }
  createDamagedExpired(body: { kfaCode: string; batchNo: string; qty: number; condition: string; reason: string }): Observable<DamagedExpiredRecord> {
    return this.http.post<DamagedExpiredRecord>(`${this.localApi}/damaged-expired`, body, { headers: this.headers() });
  }

  // Reports
  getReport(type: string, from?: string, to?: string, filter?: string, shift?: string): Observable<Record<string, unknown>> {
    const params = new URLSearchParams();
    if (from) params.set('from', from);
    if (to) params.set('to', to);
    if (filter) params.set('filter', filter);
    if (shift && shift !== 'Semua Shift') params.set('shift', shift);
    const qs = params.toString() ? `?${params.toString()}` : '';
    return this.http.get<Record<string, unknown>>(`${this.localApi}/reports/${type}${qs}`, { headers: this.headers() });
  }
  exportCsvUrl(type: string, from?: string, to?: string): string {
    const params = new URLSearchParams({ type });
    if (from) params.set('from', from);
    if (to) params.set('to', to);
    return `${this.localApi}/reports/export?${params.toString()}`;
  }

  // Users & Access Requests
  createUser(body: { name: string; username: string; role: string; strSip?: string }): Observable<UserOutlet> {
    return this.http.post<UserOutlet>(`${this.localApi}/users`, body, { headers: this.headers() });
  }
  updateUser(name: string, body: { role?: string; status?: string }): Observable<UserOutlet> {
    return this.http.put<UserOutlet>(`${this.localApi}/users/${encodeURIComponent(name)}`, body, { headers: this.headers() });
  }
  deleteUser(name: string): Observable<unknown> {
    return this.http.delete(`${this.localApi}/users/${encodeURIComponent(name)}`, { headers: this.headers() });
  }
  createAccessRequest(body: { userName: string; currentRole: string; requestedRole: string; reason: string }): Observable<AccessChangeRequest> {
    return this.http.post<AccessChangeRequest>(`${this.localApi}/access-requests`, body, { headers: this.headers() });
  }

  // Sync & Cloud
  getSyncStatus(probe = false): Observable<SyncStatusSummary> {
    return this.http.get<SyncStatusSummary>(`${this.localApi}/sync/status${probe ? '?probe=true' : ''}`, { headers: this.headers() });
  }
  checkConnection(): Observable<{ cloudReachable: boolean; isOnline: boolean; simulatedOffline: boolean; lastConnectionCheckAt?: string; error?: string }> {
    return this.http.post<{ cloudReachable: boolean; isOnline: boolean; simulatedOffline: boolean; lastConnectionCheckAt?: string; error?: string }>(`${this.localApi}/sync/check-connection`, {}, { headers: this.headers() });
  }
  toggleOnline(isOnline: boolean): Observable<{ isOnline: boolean; simulatedOffline: boolean; cloudReachable: boolean }> {
    return this.http.post<{ isOnline: boolean; simulatedOffline: boolean; cloudReachable: boolean }>(`${this.localApi}/sync/toggle`, { isOnline }, { headers: this.headers() });
  }
  pushNow(): Observable<{ pushed: number; accepted: number; failed: number; synced: boolean; message?: string }> {
    return this.http.post<{ pushed: number; accepted: number; failed: number; synced: boolean; message?: string }>(`${this.localApi}/sync/push-now`, {}, { headers: this.headers() });
  }
  retryOutboxItem(id: string): Observable<{ pushed: number; accepted: number; failed: number; synced: boolean; message?: string }> {
    return this.http.post<{ pushed: number; accepted: number; failed: number; synced: boolean; message?: string }>(`${this.localApi}/sync/retry/${encodeURIComponent(id)}`, {}, { headers: this.headers() });
  }
  pullNow(): Observable<{ pulled: boolean; masterVersion?: number; drugsUpdated?: number; usersSynced?: number; transfersApplied?: number; message?: string }> {
    return this.http.post<{ pulled: boolean; masterVersion?: number; drugsUpdated?: number; usersSynced?: number; transfersApplied?: number; message?: string }>(`${this.localApi}/sync/pull-now`, {}, { headers: this.headers() });
  }
  pushReportNow(): Observable<{ pushed: number; accepted: number; failed: number; synced: boolean; message?: string }> {
    return this.http.post<{ pushed: number; accepted: number; failed: number; synced: boolean; message?: string }>(`${this.localApi}/sync/push-report`, {}, { headers: this.headers() });
  }
  getSyncLogs(): Observable<SyncLogEntry[]> {
    return this.http.get<SyncLogEntry[]>(`${this.localApi}/sync/logs`, { headers: this.headers() });
  }
  cloudStatus(outletId: string, outletName: string, isOnline: boolean, pendingCount: number): Observable<unknown> {
    return this.http.post(`${this.cloudSyncApi}/sync/status`, { outletId, outletName, isOnline, pendingCount });
  }
  cloudPull(outletId: string, outletName: string): Observable<{ masterVersion: number; outletUsers?: UserOutlet[] }> {
    return this.http.get<{ masterVersion: number; outletUsers?: UserOutlet[] }>(
      `${this.cloudSyncApi}/sync/pull?outletId=${outletId}&outletName=${encodeURIComponent(outletName)}`
    );
  }
  requestCentralStock(_outletId: string, _outletName: string, itemCode: string, qty: number): Observable<unknown> {
    return this.http.post(`${this.localApi}/stock-requests`, { itemCode, qty }, { headers: this.headers() });
  }
  verifyLicense(activationCode: string): Observable<{ outletName?: string }> {
    return this.http.post<{ outletName?: string }>(`${this.cloudSyncApi}/outlets/verify-license`, { activationCode });
  }
}

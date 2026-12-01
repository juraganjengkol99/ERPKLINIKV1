import { Component, EventEmitter, Input, OnChanges, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DrugMaster } from '../core/models/apotek.models';

export interface PosCartItem {
  kfaCode: string;
  drugName: string;
  qty: number;
  unitPriceRp: number;
  availableStock: number;
  signa: string;
}

export interface ApotekSaleModel {
  saleType: string;
  buyerName: string;
  paymentMethod: string;
  paymentReference: string;
  discountRp: number;
  paidRp: number;
  rxNo?: string;
  items: PosCartItem[];
}

@Component({
  selector: 'app-apotek-sale-form',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="panel inline-form-panel">
      <h2>
        {{ model.rxNo ? ('Pembayaran Resep ' + model.rxNo) : 'Transaksi Penjualan POS Multi-Item' }}
        <span class="sp"></span><button class="ib btn-sm" type="button" (click)="cancelled.emit()">Tutup</button>
      </h2>
      <div class="form">
        <label>Jenis Penjualan
          <select [(ngModel)]="model.saleType" [disabled]="!!model.rxNo">
            <option value="Penjualan Bebas (OTC)">Penjualan Bebas (OTC)</option>
            <option value="Resep Dokter">Resep Dokter</option>
            <option value="BPJS PRB">BPJS PRB</option>
          </select>
        </label>
        <label>Nama Pembeli / Pasien <input [(ngModel)]="model.buyerName" [disabled]="!!model.rxNo" placeholder="Pelanggan Umum / Nama Pasien" /></label>
        <label>Metode Bayar
          <select [(ngModel)]="model.paymentMethod" (ngModelChange)="onMethodChange($event)">
            <option value="Tunai">Tunai</option>
            <option value="QRIS">QRIS</option>
            <option value="Debit / Kartu">Debit / Kartu</option>
            <option value="Transfer Bank">Transfer Bank</option>
            <option value="Klaim BPJS PRB">Klaim BPJS PRB</option>
          </select>
        </label>
      </div>

      @if (!model.rxNo) {
        <div style="margin-top:12px;padding:10px;border:1px solid var(--line);border-radius:8px;background:var(--bg)">
          <div style="font-weight:600;margin-bottom:8px">Tambah Item Obat (Stok FEFO Otomatis)</div>
          <div class="form">
            <label>Pilih Obat
              <select [(ngModel)]="selectedCode">
                @for (d of drugs; track d.code) {
                  <option [value]="d.code">{{ d.name }} (Stok: {{ d.totalStock ?? 0 }} · Rp {{ d.sellPriceRp | number:'1.0-0' }})</option>
                }
              </select>
            </label>
            <label>Jumlah <input type="number" min="1" [(ngModel)]="itemQty" /></label>
            <label>Aturan Pakai (Etiket) <input [(ngModel)]="itemSigna" placeholder="3x1 sesudah makan" /></label>
            <div style="display:flex;align-items:flex-end">
              <button class="btn btn-sm" type="button" (click)="addItem()">+ Tambah ke Keranjang</button>
            </div>
          </div>
        </div>
      }

      @if (model.items.length > 0) {
        <div class="tw" style="margin-top:12px">
          <table>
            <thead>
              <tr><th>Kode</th><th>Nama Obat</th><th class="num">Qty</th><th class="num">Harga</th><th class="num">Subtotal</th><th>Signa</th>@if (!model.rxNo) { <th>Aksi</th> }</tr>
            </thead>
            <tbody>
              @for (it of model.items; track it.kfaCode; let i = $index) {
                <tr>
                  <td><code>{{ it.kfaCode }}</code></td>
                  <td><b>{{ it.drugName }}</b></td>
                  <td class="num">{{ it.qty }}</td>
                  <td class="num">Rp {{ it.unitPriceRp | number:'1.0-0' }}</td>
                  <td class="num"><b>Rp {{ (it.qty * it.unitPriceRp) | number:'1.0-0' }}</b></td>
                  <td>{{ it.signa }}</td>
                  @if (!model.rxNo) { <td><button class="ib btn-sm" type="button" (click)="removeItem(i)">Hapus</button></td> }
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <div class="form" style="margin-top:12px">
        <label>Diskon (Rp) <input type="number" min="0" [(ngModel)]="model.discountRp" (ngModelChange)="syncNonCashPaid()" /></label>
        <label>Total Tagihan <input [value]="'Rp ' + totalAfterDiscount.toLocaleString('id-ID')" disabled /></label>
        @if (isCash) {
          <label>Uang Diterima (Rp) <input type="number" min="0" [(ngModel)]="model.paidRp" /></label>
          <label>Kembalian <input [value]="'Rp ' + changeRp.toLocaleString('id-ID')" disabled /></label>
        } @else {
          <label>Referensi Pembayaran (Wajib) <input [(ngModel)]="model.paymentReference" placeholder="No. Ref QRIS / EDC / SEP BPJS" /></label>
          <label>Nominal Non-Tunai <input [value]="'Rp ' + totalAfterDiscount.toLocaleString('id-ID')" disabled /></label>
        }
      </div>

      @if (localError) {
        <div class="pill bad" style="margin-top:8px;display:inline-block">{{ localError }}</div>
      }

      <div class="inline-form-actions">
        <button class="ib" type="button" (click)="cancelled.emit()">Batal</button>
        <button class="btn" type="button" [disabled]="model.items.length === 0 || submitting" (click)="onSubmit()">
          {{ submitting ? 'Memproses...' : 'Bayar & Simpan Lunas' }}
        </button>
      </div>
    </div>
  `
})
export class ApotekSaleFormComponent implements OnChanges {
  @Input({ required: true }) model!: ApotekSaleModel;
  @Input() drugs: DrugMaster[] = [];
  @Input() submitting = false;
  @Output() submitted = new EventEmitter<void>();
  @Output() cancelled = new EventEmitter<void>();

  selectedCode = '';
  itemQty = 1;
  itemSigna = '3x1 sesudah makan';
  localError = '';

  ngOnChanges(): void {
    if (!this.selectedCode && this.drugs.length > 0) {
      this.selectedCode = this.drugs[0].code;
    }
  }

  get subtotal(): number {
    return this.model.items.reduce((s, i) => s + i.qty * i.unitPriceRp, 0);
  }

  get totalAfterDiscount(): number {
    return Math.max(0, this.subtotal - (Number(this.model.discountRp) || 0));
  }

  get isCash(): boolean {
    return (this.model.paymentMethod || 'Tunai').toLowerCase() === 'tunai';
  }

  onMethodChange(_method: string): void {
    this.localError = '';
    this.syncNonCashPaid();
  }

  syncNonCashPaid(): void {
    if (!this.isCash) {
      this.model.paidRp = this.totalAfterDiscount;
    }
  }

  get changeRp(): number {
    if (!this.isCash) return 0;
    return Math.max(0, (Number(this.model.paidRp) || 0) - this.totalAfterDiscount);
  }

  addItem(): void {
    this.localError = '';
    const drug = this.drugs.find((d) => d.code === this.selectedCode);
    if (!drug) return;
    if (this.itemQty <= 0) {
      this.localError = 'Jumlah harus lebih dari 0.';
      return;
    }
    const existing = this.model.items.find((i) => i.kfaCode === drug.code);
    const totalReq = (existing?.qty ?? 0) + this.itemQty;
    if (totalReq > (drug.totalStock ?? 0)) {
      this.localError = `Stok ${drug.name} tidak mencukupi (tersedia: ${drug.totalStock ?? 0}).`;
      return;
    }
    if (existing) {
      existing.qty += this.itemQty;
    } else {
      this.model.items.push({
        kfaCode: drug.code,
        drugName: drug.name,
        qty: this.itemQty,
        unitPriceRp: drug.sellPriceRp,
        availableStock: drug.totalStock ?? 0,
        signa: this.itemSigna || 'Sesuai petunjuk'
      });
    }
    this.model.paidRp = this.totalAfterDiscount;
  }

  removeItem(idx: number): void {
    this.model.items.splice(idx, 1);
    this.model.paidRp = this.totalAfterDiscount;
  }

  onSubmit(): void {
    this.localError = '';
    if (this.model.items.length === 0) {
      this.localError = 'Tambahkan minimal 1 obat ke keranjang.';
      return;
    }
    if (this.isCash) {
      if ((Number(this.model.paidRp) || 0) < this.totalAfterDiscount) {
        this.localError = 'Uang diterima kurang dari total tagihan.';
        return;
      }
    } else {
      this.model.paidRp = this.totalAfterDiscount;
      if (!this.model.paymentReference?.trim()) {
        this.localError = 'Referensi pembayaran wajib diisi untuk metode non-tunai.';
        return;
      }
    }
    this.submitted.emit();
  }
}

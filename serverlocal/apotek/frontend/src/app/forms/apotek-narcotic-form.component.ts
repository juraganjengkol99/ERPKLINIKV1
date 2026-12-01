import { Component, EventEmitter, Input, OnChanges, Output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DrugMaster } from '../core/models/apotek.models';

export interface ApotekNarcoticModel {
  kfaCode: string;
  drugName: string;
  patientName: string;
  patientAddress: string;
  doctorName: string;
  qtyOut: number;
}

@Component({
  selector: 'app-apotek-narcotic-form',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="panel inline-form-panel">
      <h2>Catat Pengeluaran Narkotika (SIPNAP) <span class="sp"></span><button class="ib btn-sm" type="button" (click)="cancelled.emit()">Tutup</button></h2>
      <div class="form">
        <label>Obat Narkotika / Psikotropika
          <select [(ngModel)]="model.kfaCode" (ngModelChange)="onDrugChange($event)">
            @for (d of narcoticDrugs; track d.code) {
              <option [value]="d.code">{{ d.name }} (Stok: {{ d.totalStock ?? 0 }})</option>
            }
          </select>
        </label>
        <label>Nama Pasien <input [(ngModel)]="model.patientName" placeholder="Nama lengkap pasien" /></label>
        <label>Alamat Pasien (Wajib) <input [(ngModel)]="model.patientAddress" placeholder="Alamat lengkap sesuai KTP" /></label>
        <label>Dokter Penulis Resep <input [(ngModel)]="model.doctorName" /></label>
        <label>Qty Keluar <input type="number" min="1" [(ngModel)]="model.qtyOut" /></label>
      </div>
      <div class="inline-form-actions">
        <button class="ib" type="button" (click)="cancelled.emit()">Batal</button>
        <button class="btn" type="button" [disabled]="submitting" (click)="submitted.emit()">
          {{ submitting ? 'Menyimpan...' : 'Simpan Register SIPNAP' }}
        </button>
      </div>
    </div>
  `
})
export class ApotekNarcoticFormComponent implements OnChanges {
  @Input({ required: true }) model!: ApotekNarcoticModel;
  @Input() drugs: DrugMaster[] = [];
  @Input() submitting = false;
  @Output() submitted = new EventEmitter<void>();
  @Output() cancelled = new EventEmitter<void>();

  get narcoticDrugs(): DrugMaster[] {
    const narcs = this.drugs.filter((d) => d.isNarcotic);
    return narcs.length > 0 ? narcs : this.drugs;
  }

  ngOnChanges(): void {
    const list = this.narcoticDrugs;
    if (list.length > 0 && !list.some((d) => d.code === this.model.kfaCode)) {
      this.model.kfaCode = list[0].code;
      this.model.drugName = list[0].name;
    }
  }

  onDrugChange(code: string): void {
    const found = this.drugs.find((d) => d.code === code);
    if (found) this.model.drugName = found.name;
  }
}

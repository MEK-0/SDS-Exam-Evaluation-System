// Rapor ekranlarının ortak hata kartını, sayfa başlığını ve yatay kaydırılabilir tablosunu sunar.
import type { ReactNode } from 'react';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';

export function ReportErrorCard({ message, onRetry }: { message: string; onRetry: () => void }) {
  return (
    <Card className="p-6">
      <p role="alert" className="text-sm text-red-700">{message}</p>
      <Button className="mt-4" onClick={onRetry}>Tekrar Dene</Button>
    </Card>
  );
}

export function ReportHeading({ title, subtitle, actions }: { title: string; subtitle?: string; actions?: ReactNode }) {
  return (
    <div className="flex flex-wrap items-start justify-between gap-4">
      <div>
        <h1 className="text-[28px] font-semibold text-ink">{title}</h1>
        {subtitle && <p className="mt-1 text-sm text-slate-500">{subtitle}</p>}
      </div>
      {actions}
    </div>
  );
}

export function ReportTable({ label, columns, rows }: { label: string; columns: string[]; rows: Array<{ key: string; cells: ReactNode[] }> }) {
  return (
    <div className="mt-4 overflow-x-auto">
      <table aria-label={label} className="w-full min-w-[640px] text-left text-sm">
        <thead className="bg-amber-50 text-slate-700">
          <tr>
            {columns.map(column => <th key={column} className="px-4 py-3">{column}</th>)}
          </tr>
        </thead>
        <tbody>
          {rows.map(row => (
            <tr key={row.key} className="border-t border-slate-100 align-top">
              {row.cells.map((cell, index) => <td key={columns[index]} className="px-4 py-3">{cell}</td>)}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

// Denetim Kaydı sekmesi: kapsam dahilindeki işlem kayıtlarını filtreler, sayfalar ve izinli işlemleri gerekçeyle geri alır.
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Modal } from '../../components/ui/Modal';
import { ReasonField, validateReason } from '../../components/ui/ReasonField';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useAuditEntries, useExportAuditEntries, useUndoAuditEntry } from '../../hooks/useAudit';
import type { AuditEntry } from '../../types/api';
import { ACTION_LABELS, TARGET_TYPE_LABELS, actionLabel, describeAuditValues, targetTypeLabel } from './auditLabels';
import { downloadBlob } from '../exams/downloadBlob';
import { ErrorText } from './ErrorText';

const PAGE_SIZE = 25;
const UNDO_REASON_MESSAGE = 'Geri alma için gerekçe girilmelidir.';
const FIELD_CLASS = 'h-11 w-full min-w-0 truncate rounded-md border border-slate-300 bg-white px-3 text-sm outline-none focus:border-brand-500 focus:ring-2 focus:ring-brand-100';

function startOfDayIso(date: string): string | undefined {
  return date ? new Date(`${date}T00:00:00`).toISOString() : undefined;
}

function endOfDayIso(date: string): string | undefined {
  return date ? new Date(`${date}T23:59:59.999`).toISOString() : undefined;
}

interface AuditPageProps {
  title?: string;
  description?: string;
}

export function AuditPage({ title = 'Denetim Kaydı', description = 'Kapsamınızdaki işlemleri izleyin; izin verilen işlemleri gerekçeyle geri alın.' }: AuditPageProps = {}) {
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [action, setAction] = useState('');
  const [targetType, setTargetType] = useState('');
  const [page, setPage] = useState(1);
  const [undoTarget, setUndoTarget] = useState<AuditEntry | null>(null);
  const filters = {
    from: startOfDayIso(from),
    to: endOfDayIso(to),
    action: action || undefined,
    targetType: targetType || undefined,
  };
  const entries = useAuditEntries({ page, pageSize: PAGE_SIZE, ...filters });
  const exportPdf = useExportAuditEntries();
  const totalPages = entries.data ? Math.max(1, Math.ceil(entries.data.totalCount / entries.data.pageSize)) : 1;

  function changeFilter(update: () => void) {
    update();
    setPage(1);
  }

  function downloadPdf() {
    exportPdf.mutate(filters, { onSuccess: file => downloadBlob(file.blob, file.fileName) });
  }

  return (
    <Card>
      <div className="grid gap-4 border-b border-slate-200 p-5">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h2 className="font-bold text-ink">{title}</h2>
            <p className="mt-1 text-sm text-slate-500">{description}</p>
          </div>
          <Button variant="secondary" disabled={exportPdf.isPending} onClick={downloadPdf}>
            {exportPdf.isPending ? 'PDF hazırlanıyor...' : 'PDF İndir'}
          </Button>
        </div>
        {exportPdf.isError ? <ErrorText error={exportPdf.error} /> : null}
        <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
          <label className="grid min-w-0 gap-1.5 whitespace-nowrap text-sm font-medium text-slate-700">Başlangıç tarihi
            <input type="date" value={from} onChange={event => changeFilter(() => setFrom(event.target.value))} className={FIELD_CLASS} />
          </label>
          <label className="grid min-w-0 gap-1.5 whitespace-nowrap text-sm font-medium text-slate-700">Bitiş tarihi
            <input type="date" value={to} onChange={event => changeFilter(() => setTo(event.target.value))} className={FIELD_CLASS} />
          </label>
          <label className="grid min-w-0 gap-1.5 whitespace-nowrap text-sm font-medium text-slate-700">İşlem
            <select value={action} onChange={event => changeFilter(() => setAction(event.target.value))} className={FIELD_CLASS}>
              <option value="">Tümü</option>
              {Object.entries(ACTION_LABELS).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select>
          </label>
          <label className="grid min-w-0 gap-1.5 whitespace-nowrap text-sm font-medium text-slate-700">Hedef türü
            <select value={targetType} onChange={event => changeFilter(() => setTargetType(event.target.value))} className={FIELD_CLASS}>
              <option value="">Tümü</option>
              {Object.entries(TARGET_TYPE_LABELS).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select>
          </label>
        </div>
      </div>
      {entries.isLoading ? <LoadingState label="Denetim kayıtları yükleniyor..." /> : null}
      {entries.isError ? (
        <div>
          <ErrorText error={entries.error} />
          <div className="px-5 pb-5"><Button variant="secondary" onClick={() => entries.refetch()}>Tekrar Dene</Button></div>
        </div>
      ) : null}
      {entries.data && entries.data.items.length === 0 ? <EmptyState title="Denetim kaydı bulunamadı." description="Seçili filtrelerde kayıt yok." /> : null}
      {entries.data && entries.data.items.length > 0 ? (
        <>
          <div className="overflow-x-auto">
            <table className="w-full min-w-[900px] text-left text-sm">
              <thead className="bg-slate-50 text-xs text-slate-600">
                <tr>
                  <th className="px-4 py-3">Tarih</th>
                  <th className="px-4 py-3">Kullanıcı</th>
                  <th className="px-4 py-3">İşlem</th>
                  <th className="px-4 py-3">Hedef</th>
                  <th className="px-4 py-3">Ders</th>
                  <th className="px-4 py-3">Eski / Yeni Değer</th>
                  <th className="px-4 py-3">Gerekçe</th>
                  <th className="px-4 py-3"><span className="sr-only">İşlemler</span></th>
                </tr>
              </thead>
              <tbody>
                {entries.data.items.map(item => <AuditRow key={item.id} item={item} onUndo={() => setUndoTarget(item)} />)}
              </tbody>
            </table>
          </div>
          <div className="flex flex-wrap items-center justify-between gap-3 border-t border-slate-200 p-4 text-sm text-slate-600">
            <span>Toplam {entries.data.totalCount} kayıt · Sayfa {entries.data.page} / {totalPages}</span>
            <div className="flex gap-2">
              <Button variant="secondary" disabled={page <= 1} onClick={() => setPage(page - 1)}>Önceki</Button>
              <Button variant="secondary" disabled={page >= totalPages} onClick={() => setPage(page + 1)}>Sonraki</Button>
            </div>
          </div>
        </>
      ) : null}
      {undoTarget ? <UndoDialog entry={undoTarget} onClose={() => setUndoTarget(null)} /> : null}
    </Card>
  );
}

function AuditRow({ item, onUndo }: { item: AuditEntry; onUndo: () => void }) {
  const values = describeAuditValues(item.action, item.oldValue, item.newValue);
  const course = item.courseCode ? `${item.courseCode}${item.courseName ? ` · ${item.courseName}` : ''}` : '-';
  return (
    <tr className="border-t border-slate-100 align-top">
      <td className="whitespace-nowrap px-4 py-3 text-slate-600">{new Date(item.createdAt).toLocaleString('tr-TR')}</td>
      <td className="px-4 py-3">{item.actorName ?? 'Sistem'}</td>
      <td className="px-4 py-3 font-medium text-ink">
        {actionLabel(item.action)}
        {item.reversedByEntryId ? <span className="ml-2 rounded-full bg-slate-100 px-2 py-0.5 text-xs text-slate-600">Geri alındı</span> : null}
      </td>
      <td className="px-4 py-3">{targetTypeLabel(item.targetType)}</td>
      <td className="px-4 py-3">{course}</td>
      <td className="px-4 py-3 text-slate-600">
        {values.text || '-'}
        {values.items.length > 0 ? (
          <ul aria-label="Silinen notlar" className="mt-1 max-h-32 list-disc overflow-y-auto pl-4">
            {values.items.map(value => <li key={value}>{value}</li>)}
          </ul>
        ) : null}
      </td>
      <td className="px-4 py-3 text-slate-600">{item.reason ?? '-'}</td>
      <td className="px-4 py-3 text-right">
        {item.canUndo ? <Button variant="secondary" onClick={onUndo}>Geri Al</Button> : null}
      </td>
    </tr>
  );
}

function UndoDialog({ entry, onClose }: { entry: AuditEntry; onClose: () => void }) {
  const undo = useUndoAuditEntry();
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);

  function submit() {
    const validation = validateReason(reason, UNDO_REASON_MESSAGE);
    setError(validation);
    if (validation !== null) return;
    undo.mutate({ id: entry.id, reason: reason.trim() }, { onSuccess: onClose });
  }

  return (
    <Modal open title="İşlemi Geri Al" onClose={onClose}>
      <p className="text-sm text-slate-500">{actionLabel(entry.action)} işlemi yeni bir ters kayıtla geri alınacak. Eski kayıt silinmez.</p>
      <ReasonField value={reason} onChange={value => { setReason(value); setError(null); }} error={error} label="Geri alma gerekçesi" />
      {undo.isError ? <p role="alert" className="mt-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{undo.error instanceof Error ? undo.error.message : 'İşlem geri alınamadı.'}</p> : null}
      <div className="mt-5 flex justify-end gap-3">
        <Button variant="ghost" onClick={onClose}>Vazgeç</Button>
        <Button onClick={submit} disabled={undo.isPending}>Geri Al</Button>
      </div>
    </Modal>
  );
}

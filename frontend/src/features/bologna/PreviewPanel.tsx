// Önizleme özetini ve eski/yeni fark listesini gösterir; seçilen dersleri onay penceresiyle uygulatır.
import { useState } from 'react';
import { Badge } from '../../components/ui/Badge';
import { Button } from '../../components/ui/Button';
import { Modal } from '../../components/ui/Modal';
import { EmptyState } from '../../components/ui/State';
import type { BolognaCourseDiff, BolognaPreview } from '../../types/api';
import { CHANGE_KIND_LABELS, OUTCOME_KIND_LABELS, SOURCE_LABELS, fieldLabel, fieldValue, formatDateTime } from './labels';
import { ErrorBox, WarningBox } from './Messages';

interface PreviewPanelProps {
  preview: BolognaPreview;
  applying: boolean;
  applyError: Error | null;
  onApply: (courseCodes: string[], close: () => void) => void;
  onCancelConfirm: () => void;
}

export function PreviewPanel({ preview, applying, applyError, onApply, onCancelConfirm }: PreviewPanelProps) {
  const [selected, setSelected] = useState<string[]>([]);
  const [confirming, setConfirming] = useState(false);
  const chosen = preview.courses.filter(course => selected.includes(course.code));
  const allSelected = preview.courses.length > 0 && selected.length === preview.courses.length;

  const toggle = (code: string) => setSelected(current => current.includes(code)
    ? current.filter(item => item !== code)
    : [...current, code]);

  const closeConfirm = () => {
    setConfirming(false);
    onCancelConfirm();
  };

  return (
    <section className="grid gap-4 border-t border-slate-200 pt-4" aria-label="Fark önizlemesi">
      <dl className="grid gap-3 rounded-lg bg-slate-50 p-4 text-sm sm:grid-cols-2 lg:grid-cols-4">
        <Fact label="Kaynak" value={SOURCE_LABELS[preview.source]} />
        <Fact label={preview.source === 'Snapshot' ? 'Kopya tarihi' : 'Veri tarihi'} value={formatDateTime(preview.retrievedAt)} />
        <Fact label="Kaynaktaki ders" value={String(preview.totalCourses)} />
        <Fact label="Değişmeyen ders" value={String(preview.unchangedCount)} />
      </dl>
      {preview.fallbackReason && (
        <WarningBox>Canlı sayfadan okunamadı, kayıtlı kopya gösteriliyor. Neden: {preview.fallbackReason}</WarningBox>
      )}
      {preview.warnings.map(warning => <WarningBox key={warning}>{warning}</WarningBox>)}
      {preview.missingCoordinators.length > 0 && (
        <WarningBox>
          Kaynakta hesabı olmayan {preview.missingCoordinators.length} koordinatör var. Farkları uyguladıktan sonra
          dersleri açmadan önce hesaplarını oluşturun.
        </WarningBox>
      )}
      {preview.courses.length === 0 ? (
        <EmptyState title="Fark bulunmuyor" description="Katalog kaynaktaki veriyle aynı." />
      ) : (
        <>
          <div className="flex flex-wrap items-center justify-between gap-3">
            <label className="flex items-center gap-2 text-sm font-semibold text-slate-700">
              <input
                type="checkbox"
                className="h-4 w-4 accent-brand-500"
                checked={allSelected}
                onChange={() => setSelected(allSelected ? [] : preview.courses.map(course => course.code))}
              />
              Tümünü seç ({preview.courses.length})
            </label>
            <Button onClick={() => setConfirming(true)} disabled={chosen.length === 0}>Seçilenleri Uygula ({chosen.length})</Button>
          </div>
          <ul className="divide-y divide-slate-100 rounded-lg border border-slate-200">
            {preview.courses.map(course => (
              <DiffRow key={course.code} course={course} checked={selected.includes(course.code)} onToggle={() => toggle(course.code)} />
            ))}
          </ul>
        </>
      )}
      <Modal open={confirming} title="Değişiklikleri Onayla" onClose={closeConfirm}>
        <div className="grid gap-4 text-sm text-slate-600">
          <p>
            Seçilen {chosen.length} ders kataloğa uygulanacak: {countKind(chosen, 'New')} yeni, {countKind(chosen, 'Changed')} değişen,
            {' '}{countKind(chosen, 'Removed')} kalkan.
          </p>
          <p>Öğrenme çıktısı değişen derslerde yeni sürüm açılır; eski sürümler ve tamamlanmış sınavlar değişmez. Kalkan dersler silinmez, pasife alınır.</p>
          {applyError && <ErrorBox error={applyError} />}
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={closeConfirm}>Vazgeç</Button>
            <Button onClick={() => onApply(chosen.map(course => course.code), () => setConfirming(false))} disabled={applying}>
              {applying ? 'Uygulanıyor...' : 'Onayla ve Uygula'}
            </Button>
          </div>
        </div>
      </Modal>
    </section>
  );
}

function countKind(courses: BolognaCourseDiff[], kind: BolognaCourseDiff['kind']): number {
  return courses.filter(course => course.kind === kind).length;
}

function Fact({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <dt className="text-xs text-slate-500">{label}</dt>
      <dd className="font-semibold text-ink">{value}</dd>
    </div>
  );
}

function DiffRow({ course, checked, onToggle }: { course: BolognaCourseDiff; checked: boolean; onToggle: () => void }) {
  const tone = course.kind === 'New' ? 'success' : course.kind === 'Removed' ? 'warning' : 'neutral';
  const detailCount = course.fieldChanges.length + course.outcomeChanges.length;
  return (
    <li className="grid gap-2 p-3">
      <label className="flex items-start gap-3">
        <input
          type="checkbox"
          className="mt-1 h-4 w-4 accent-brand-500"
          checked={checked}
          onChange={onToggle}
          aria-label={`${course.code} ${course.name} seç`}
        />
        <span className="min-w-0 flex-1 break-words text-sm font-semibold text-ink">{course.code} · {course.name}</span>
        <Badge tone={tone}>{CHANGE_KIND_LABELS[course.kind]}</Badge>
      </label>
      {course.coordinatorChanged && <p className="pl-7 text-xs text-slate-500">Koordinatör bilgisi değişiyor.</p>}
      {course.warnings.map(warning => <p key={warning} className="pl-7 text-xs text-amber-700">{warning}</p>)}
      {detailCount > 0 && (
        <details className="pl-7">
          <summary className="cursor-pointer text-sm text-brand-700">Ayrıntıları göster ({detailCount})</summary>
          <div className="mt-2 grid gap-2">
            {course.fieldChanges.map(change => (
              <Change
                key={change.field}
                title={fieldLabel(change.field)}
                before={fieldValue(change, change.oldValue)}
                after={fieldValue(change, change.newValue)}
              />
            ))}
            {course.outcomeChanges.map((change, index) => (
              <Change
                key={index}
                title={OUTCOME_KIND_LABELS[change.kind]}
                before={outcomeText(change.oldCode, change.oldDescription)}
                after={outcomeText(change.newCode, change.newDescription)}
              />
            ))}
          </div>
        </details>
      )}
    </li>
  );
}

function outcomeText(code: string | null, description: string | null): string {
  return description === null ? '—' : `${code ?? ''} ${description}`.trim();
}

function Change({ title, before, after }: { title: string; before: string; after: string }) {
  return (
    <div className="rounded-lg bg-slate-50 p-3 text-sm">
      <p className="text-xs font-semibold text-slate-500">{title}</p>
      <div className="mt-1 grid gap-2 sm:grid-cols-2">
        <p className="break-words text-slate-500"><span className="font-semibold">Eski: </span>{before}</p>
        <p className="break-words text-ink"><span className="font-semibold">Yeni: </span>{after}</p>
      </div>
    </div>
  );
}

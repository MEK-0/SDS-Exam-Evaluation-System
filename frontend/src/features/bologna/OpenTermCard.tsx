// Bölümün seçilen açık dönemdeki katalog derslerini onayla toplu açar ve sorumlusuz kalanları raporlar.
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Modal } from '../../components/ui/Modal';
import { Select } from '../../components/ui/Select';
import { EmptyState } from '../../components/ui/State';
import { useMissingCoordinators } from '../../hooks/useBologna';
import { useOpenTermCourses } from '../../hooks/useCourses';
import type { TermOption } from '../courses/termOptions';
import { ErrorBox, SuccessBox, WarningBox } from './Messages';

export function OpenTermCard({ departmentId, terms }: { departmentId: string; terms: TermOption[] }) {
  const [chosenTermId, setChosenTermId] = useState('');
  const [confirming, setConfirming] = useState(false);
  const missing = useMissingCoordinators(departmentId);
  const openTerm = useOpenTermCourses();
  const term = terms.find(item => item.id === chosenTermId) ?? terms[0];
  const missingCount = missing.data?.length ?? 0;
  const result = openTerm.data;
  const warning = missingCount > 0
    ? `${missingCount} koordinatörün hesabı yok. Önce hesapları oluşturun; aksi halde dersleri sorumlusuz açılır ve yeniden toplu açmak atama yapmaz.`
    : null;

  const submit = () => {
    if (!term) return;
    openTerm.mutate({ departmentId, termId: term.id }, { onSettled: () => setConfirming(false) });
  };

  return (
    <Card className="grid gap-4 p-5 sm:p-6">
      <div>
        <h2 className="text-lg font-semibold text-ink">3. Dönemin derslerini aç</h2>
        <p className="mt-1 text-sm text-slate-500">Dönemin mevsimine uyan aktif katalog dersleri açılır; daha önce açılanlar atlanır.</p>
      </div>
      {!term ? (
        <EmptyState title="Açık dönem yok" description="Ders açmak için Dekanlığın açık bir dönem tanımlaması gerekir." />
      ) : (
        <>
          {warning && <WarningBox>{warning}</WarningBox>}
          <div className="flex flex-col gap-3 sm:flex-row sm:items-end">
            <Select
              label="Dönem"
              value={term.id}
              onChange={event => {
                setChosenTermId(event.target.value);
                openTerm.reset();
              }}
            >
              {terms.map(item => <option key={item.id} value={item.id}>{item.label}</option>)}
            </Select>
            <Button className="min-h-11" onClick={() => setConfirming(true)} disabled={openTerm.isPending || missing.isLoading}>
              Dönemin Derslerini Aç
            </Button>
          </div>
        </>
      )}
      {openTerm.isError && <ErrorBox error={openTerm.error} />}
      {result && (
        <SuccessBox>
          {result.candidateCount} aday dersten {result.openedCount} ders açıldı, {result.skippedCount} ders zaten açık olduğu için atlandı.
        </SuccessBox>
      )}
      {result && result.withoutResponsible.length > 0 && (
        <WarningBox>
          <p className="font-semibold">Sorumlusuz açılan dersler ({result.withoutResponsible.length})</p>
          <ul className="mt-2 list-disc pl-5">
            {result.withoutResponsible.map(course => (
              <li key={course.courseId}>{course.code} · {course.name}{course.coordinatorName ? ` (${course.coordinatorName})` : ''}</li>
            ))}
          </ul>
        </WarningBox>
      )}
      <Modal open={confirming} title="Dönemin Derslerini Aç" onClose={() => setConfirming(false)}>
        <div className="grid gap-4 text-sm text-slate-600">
          <p>{term?.label} döneminin dersleri açılacak. Bu işlem geri alınamaz.</p>
          {warning && <WarningBox>{warning}</WarningBox>}
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={() => setConfirming(false)}>Vazgeç</Button>
            <Button onClick={submit} disabled={openTerm.isPending}>{openTerm.isPending ? 'Açılıyor...' : 'Onayla ve Aç'}</Button>
          </div>
        </div>
      </Modal>
    </Card>
  );
}

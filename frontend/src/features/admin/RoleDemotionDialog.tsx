// Yönetim rolü düşürülürken kaldırılacak atamaları listeler ve zorunlu gerekçeyi alan onay penceresini sunar.
import { useState } from 'react';
import { Modal } from '../../components/ui/Modal';
import { Button } from '../../components/ui/Button';
import { LoadingState, EmptyState } from '../../components/ui/State';
import { useUserRoleAssignments } from '../../hooks/useAdmin';
import { ErrorText } from './ErrorText';

const ROLE_NAMES: Record<string, string> = { Dean: 'Dekanlık', DepartmentHead: 'Bölüm Başkanlığı' };

interface RoleDemotionDialogProps {
  open: boolean;
  userId: string;
  isSaving: boolean;
  error: unknown;
  onCancel: () => void;
  onConfirm: (revokedAssignmentIds: string[], reason: string) => void;
}

export function RoleDemotionDialog({ open, userId, isSaving, error, onCancel, onConfirm }: RoleDemotionDialogProps) {
  const [reason, setReason] = useState('');
  const assignments = useUserRoleAssignments(userId, open);
  const trimmedReason = reason.trim();
  const items = assignments.data ?? [];
  const canSubmit = trimmedReason.length > 0 && items.length > 0 && !isSaving;

  return (
    <Modal open={open} title="Yönetim rolünü kaldır" onClose={onCancel}>
      {assignments.isLoading && <LoadingState label="Atamalar yükleniyor..." />}
      {assignments.isError && (
        <div>
          <ErrorText error={assignments.error} />
          <Button variant="secondary" onClick={() => assignments.refetch()}>Tekrar Dene</Button>
        </div>
      )}
      {assignments.isSuccess && items.length === 0 && (
        <EmptyState title="Kaldırılacak atama yok" description="Bu kullanıcının yönetebileceğiniz bir rol ataması bulunmuyor." />
      )}
      {assignments.isSuccess && items.length > 0 && (
        <div className="grid gap-4">
          <p className="text-sm text-slate-600">Aşağıdaki atamalar kalıcı olarak kaldırılacak ve denetim kaydına yazılacak.</p>
          <ul className="grid gap-2" aria-label="Kaldırılacak atamalar">
            {items.map(item => (
              <li key={item.id} className="rounded-lg border border-slate-200 p-3 text-sm">
                <strong>{ROLE_NAMES[item.role] ?? item.role}</strong>
                {' · '}
                {item.departmentName ?? item.facultyName ?? 'Kapsam yok'}
              </li>
            ))}
          </ul>
          <label className="grid gap-1 text-sm font-semibold text-slate-700">
            Gerekçe
            <textarea
              className="min-h-20 rounded-lg border border-slate-300 p-2 text-sm font-normal"
              value={reason}
              onChange={event => setReason(event.target.value)}
              required
            />
          </label>
          {error != null && <ErrorText error={error} />}
          <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <Button variant="secondary" onClick={onCancel}>Vazgeç</Button>
            <Button disabled={!canSubmit} onClick={() => onConfirm(items.map(item => item.id), trimmedReason)}>
              {isSaving ? 'Kaydediliyor...' : 'Onayla ve kaydet'}
            </Button>
          </div>
        </div>
      )}
    </Modal>
  );
}

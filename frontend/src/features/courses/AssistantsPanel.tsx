// Ders sayfasında Sorumlu ve Yardımcı listesini gösterir; yetkili kullanıcıya Yardımcı ekleme ve kaldırma sunar.
import { useQuery } from '@tanstack/react-query';
import { useState, type FormEvent } from 'react';
import { canAccessManagement, canManageCourseStaff } from '../../app/permissions';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Input } from '../../components/ui/Input';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useAssistantActions, useCourseStaff } from '../../hooks/useCourses';
import { getManagedUsers } from '../../services/adminApi';
import { authStore } from '../../services/authStore';
import type { Course } from '../../types/api';

const KIND_LABELS = { Responsible: 'Sorumlu', Assistant: 'Yardımcı' } as const;

function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'İşlem sırasında hata oluştu.';
}

export function AssistantsPanel({ course }: { course: Course }) {
  const user = authStore.getUser();
  const staff = useCourseStaff(course.id);
  const actions = useAssistantActions(course.id);
  const [candidateId, setCandidateId] = useState('');
  const canPickFromList = canAccessManagement(user);
  const candidates = useQuery({
    queryKey: ['admin-users', ''],
    queryFn: () => getManagedUsers(''),
    enabled: canPickFromList,
    retry: false,
  });

  if (staff.isLoading) return <LoadingState label="Ders personeli yükleniyor..." />;
  if (staff.isError) {
    return (
      <Card className="p-6">
        <EmptyState title="Yardımcılar yüklenemedi" description={errorMessage(staff.error)} />
        <div className="flex justify-center pb-4">
          <Button variant="secondary" onClick={() => void staff.refetch()}>Tekrar Dene</Button>
        </div>
      </Card>
    );
  }

  const members = staff.data ?? [];
  const canEdit = canManageCourseStaff(user, course, members);
  const memberIds = members.map(member => member.userId);
  const availableUsers = (candidates.data ?? []).filter(item => item.isActive && !memberIds.includes(item.id));

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const userId = candidateId.trim();
    if (!userId) return;
    actions.add.mutate(userId, { onSuccess: () => setCandidateId('') });
  };

  return (
    <Card className="p-6">
      <h2 className="text-lg font-semibold text-ink">Yardımcılar</h2>
      <p className="mt-1 text-sm text-slate-500">Dersin Sorumlusu ve Yardımcıları.</p>
      {members.length === 0 ? (
        <EmptyState title="Ders personeli bulunmuyor" description="Bu derse henüz kimse atanmamış." />
      ) : (
        <ul className="mt-4 grid gap-2">
          {members.map(member => (
            <li key={member.userId} className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-slate-200 p-3 text-sm">
              <span>
                <span className="font-semibold text-ink">{member.displayName}</span>
                <span className="ml-2 text-slate-500">{member.username}</span>
              </span>
              <span className="flex items-center gap-2">
                <span className="rounded-full bg-slate-100 px-3 py-1 text-xs font-semibold text-slate-600">{KIND_LABELS[member.kind]}</span>
                {canEdit && member.kind === 'Assistant' && (
                  <Button variant="secondary" disabled={actions.remove.isPending} onClick={() => actions.remove.mutate(member.userId)}>
                    Yardımcıyı Kaldır
                  </Button>
                )}
              </span>
            </li>
          ))}
        </ul>
      )}
      {canEdit && (
        <form className="mt-5 flex flex-col gap-3 sm:flex-row sm:items-end" onSubmit={submit}>
          {canPickFromList ? (
            <label className="grid flex-1 gap-1.5 text-sm font-medium text-slate-700">
              Yardımcı seç
              <select className="h-11 rounded-md border border-slate-300 bg-white px-3" value={candidateId} onChange={event => setCandidateId(event.target.value)}>
                <option value="">Kullanıcı seçiniz</option>
                {availableUsers.map(item => <option key={item.id} value={item.id}>{item.displayName}</option>)}
              </select>
            </label>
          ) : (
            <div className="flex-1">
              <Input label="Kullanıcı kimliği" value={candidateId} onChange={event => setCandidateId(event.target.value)} />
            </div>
          )}
          <Button type="submit" disabled={!candidateId.trim() || actions.add.isPending}>
            {actions.add.isPending ? 'Ekleniyor...' : 'Yardımcı Ekle'}
          </Button>
        </form>
      )}
      {(actions.add.isError || actions.remove.isError) && (
        <p className="mt-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700" role="alert">
          {errorMessage(actions.add.error ?? actions.remove.error)}
        </p>
      )}
    </Card>
  );
}

// Ders sayfasında Sorumlu ve Yardımcı listesini gösterir; yetkili kullanıcıya Yardımcı ekleme ve kaldırma sunar.
import { useEffect, useState, type FormEvent } from 'react';
import { canManageCourseStaff } from '../../app/permissions';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Input } from '../../components/ui/Input';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { ASSISTANT_SEARCH_MIN_LENGTH, useAssistantActions, useAssistantCandidates, useCourseStaff } from '../../hooks/useCourses';
import { authStore } from '../../services/authStore';
import type { AssistantCandidate, Course } from '../../types/api';

const SEARCH_DELAY_MS = 300;
const KIND_LABELS = { Responsible: 'Sorumlu', Assistant: 'Yardımcı' } as const;

function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'İşlem sırasında hata oluştu.';
}

export function AssistantsPanel({ course }: { course: Course }) {
  const user = authStore.getUser();
  const staff = useCourseStaff(course.id);
  const actions = useAssistantActions(course.id);
  const [searchText, setSearchText] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [selected, setSelected] = useState<AssistantCandidate | null>(null);
  const candidates = useAssistantCandidates(course.id, debouncedSearch);

  useEffect(() => {
    const handle = window.setTimeout(() => setDebouncedSearch(searchText.trim()), SEARCH_DELAY_MS);
    return () => window.clearTimeout(handle);
  }, [searchText]);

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
  const tooShort = searchText.trim().length < ASSISTANT_SEARCH_MIN_LENGTH;
  const results = tooShort ? [] : candidates.data ?? [];

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!selected) return;
    actions.add.mutate(selected.id, {
      onSuccess: () => {
        setSelected(null);
        setSearchText('');
      },
    });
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
        <form className="mt-5 grid gap-3" onSubmit={submit}>
          <Input
            label="Yardımcı ara (ad, soyad veya kullanıcı adı)"
            value={searchText}
            onChange={event => {
              setSearchText(event.target.value);
              setSelected(null);
            }}
          />
          {tooShort ? (
            <p className="text-sm text-slate-500">Aramak için en az {ASSISTANT_SEARCH_MIN_LENGTH} karakter yazın.</p>
          ) : candidates.isFetching ? (
            <p className="text-sm text-slate-500">Aranıyor...</p>
          ) : candidates.isError ? (
            <p className="text-sm text-red-700" role="alert">{errorMessage(candidates.error)}</p>
          ) : results.length === 0 ? (
            <p className="text-sm text-slate-500">Eşleşen kullanıcı bulunamadı.</p>
          ) : (
            <ul className="grid gap-2">
              {results.map(item => (
                <li key={item.id}>
                  <button
                    type="button"
                    aria-pressed={selected?.id === item.id}
                    className={`w-full rounded-lg border p-3 text-left text-sm ${selected?.id === item.id ? 'border-brand-500 bg-brand-50' : 'border-slate-200'}`}
                    onClick={() => setSelected(item)}
                  >
                    <span className="font-semibold text-ink">{item.displayName}</span>
                    <span className="ml-2 text-slate-500">{item.username}</span>
                    {item.departmentName && <span className="ml-2 text-slate-400">{item.departmentName}</span>}
                  </button>
                </li>
              ))}
            </ul>
          )}
          <div>
            <Button type="submit" disabled={!selected || actions.add.isPending}>
              {actions.add.isPending ? 'Ekleniyor...' : 'Yardımcı Ekle'}
            </Button>
          </div>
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

// Dekanlık için akademik yıl/dönem durumu, bölüm, bölüm başkanı ve Dekanlık atama sekmesini sunar.
import { useQuery } from '@tanstack/react-query';
import { useState, type FormEvent } from 'react';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Input } from '../../components/ui/Input';
import { Select } from '../../components/ui/Select';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useOrganization, useOrganizationActions } from '../../hooks/useOrganization';
import { getManagedUsers } from '../../services/adminApi';
import type { DepartmentNode, FacultyNode, OrganizationUserRef, TermNode, TermSeason, TermStatus } from '../../types/api';
import { ErrorText } from './ErrorText';
import { TermCloseDialog } from './TermCloseDialog';

const SEASON_LABELS: Record<TermSeason, string> = { Fall: 'Güz', Spring: 'Bahar' };
const STATUS_LABELS: Record<TermStatus, string> = { Open: 'Açık', Closed: 'Kapalı', Archived: 'Arşiv' };

function nextStatuses(status: TermStatus): TermStatus[] {
  if (status === 'Open') return ['Closed'];
  if (status === 'Closed') return ['Open', 'Archived'];
  return [];
}

type Actions = ReturnType<typeof useOrganizationActions>;
type UserOption = { id: string; displayName: string };

function lastError(actions: Actions): unknown {
  const all = Object.values(actions);
  return all.find(action => action.isError)?.error ?? null;
}

export function DepartmentsPanel() {
  const organization = useOrganization();
  const actions = useOrganizationActions();
  const users = useQuery({ queryKey: ['admin-users', ''], queryFn: () => getManagedUsers(''), retry: false });
  const userOptions: UserOption[] = (users.data ?? []).filter(user => user.isActive);
  const error = lastError(actions);

  if (organization.isLoading) return <LoadingState label="Kurum bilgileri yükleniyor..." />;
  if (organization.isError) {
    return (
      <Card className="p-6">
        <ErrorText error={organization.error} />
        <div className="flex justify-center pb-4"><Button variant="secondary" onClick={() => void organization.refetch()}>Tekrar Dene</Button></div>
      </Card>
    );
  }
  const faculties = organization.data?.faculties ?? [];
  if (faculties.length === 0) return <Card><EmptyState title="Fakülte bulunamadı" description="Yönettiğiniz bir fakülte görünmüyor." /></Card>;

  return (
    <div className="grid gap-6">
      {faculties.map(faculty => <FacultySection key={faculty.id} faculty={faculty} actions={actions} userOptions={userOptions} />)}
      {error !== null && <ErrorText error={error} />}
    </div>
  );
}

function FacultySection({ faculty, actions, userOptions }: { faculty: FacultyNode; actions: Actions; userOptions: UserOption[] }) {
  return (
    <Card className="grid gap-6 p-6">
      <h2 className="text-lg font-bold text-ink">{faculty.name}</h2>
      <DeansBlock faculty={faculty} actions={actions} userOptions={userOptions} />
      <DepartmentsBlock faculty={faculty} actions={actions} userOptions={userOptions} />
      <YearsBlock faculty={faculty} actions={actions} />
    </Card>
  );
}

function UserRefList({ items, onRemove, removeLabel }: { items: OrganizationUserRef[]; onRemove: (userId: string) => void; removeLabel: string }) {
  if (items.length === 0) return <p className="text-sm text-slate-500">Kayıt yok.</p>;
  return (
    <ul className="grid gap-2">
      {items.map(item => (
        <li key={item.userId} className="flex items-center justify-between rounded-lg border border-slate-200 p-3 text-sm">
          <span>{item.displayName}</span>
          <Button variant="secondary" onClick={() => onRemove(item.userId)}>{removeLabel}</Button>
        </li>
      ))}
    </ul>
  );
}

function UserPicker({ label, options, exclude, buttonLabel, onSubmit }: { label: string; options: UserOption[]; exclude: OrganizationUserRef[]; buttonLabel: string; onSubmit: (userId: string) => void }) {
  const [userId, setUserId] = useState('');
  const excluded = exclude.map(item => item.userId);
  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!userId) return;
    onSubmit(userId);
    setUserId('');
  };
  return (
    <form className="mt-3 flex items-end gap-2" onSubmit={submit}>
      <div className="flex-1">
        <Select label={label} value={userId} onChange={event => setUserId(event.target.value)}>
          <option value="">Kullanıcı seçiniz</option>
          {options.filter(option => !excluded.includes(option.id)).map(option => <option key={option.id} value={option.id}>{option.displayName}</option>)}
        </Select>
      </div>
      <Button type="submit" disabled={!userId}>{buttonLabel}</Button>
    </form>
  );
}

function DeansBlock({ faculty, actions, userOptions }: { faculty: FacultyNode; actions: Actions; userOptions: UserOption[] }) {
  return (
    <section>
      <h3 className="font-bold text-ink">Dekanlık</h3>
      <div className="mt-2">
        <UserRefList items={faculty.deans} removeLabel="Dekanlığı Al" onRemove={userId => actions.revokeDean.mutate({ facultyId: faculty.id, userId })} />
      </div>
      <UserPicker label="Dekanlık ver" options={userOptions} exclude={faculty.deans} buttonLabel="Dekanlık Ver" onSubmit={userId => actions.grantDean.mutate({ facultyId: faculty.id, userId })} />
    </section>
  );
}

function DepartmentsBlock({ faculty, actions, userOptions }: { faculty: FacultyNode; actions: Actions; userOptions: UserOption[] }) {
  const [name, setName] = useState('');
  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    actions.createDepartment.mutate({ facultyId: faculty.id, name: name.trim() }, { onSuccess: () => setName('') });
  };
  return (
    <section>
      <h3 className="font-bold text-ink">Bölümler</h3>
      <div className="mt-2 grid gap-4">
        {faculty.departments.map(department => <DepartmentRow key={department.id} department={department} actions={actions} userOptions={userOptions} />)}
      </div>
      <form className="mt-4 flex items-end gap-2" onSubmit={submit}>
        <div className="flex-1"><Input label="Yeni bölüm adı" value={name} onChange={event => setName(event.target.value)} required /></div>
        <Button type="submit" disabled={name.trim().length < 2 || actions.createDepartment.isPending}>Bölüm Oluştur</Button>
      </form>
    </section>
  );
}

function DepartmentRow({ department, actions, userOptions }: { department: DepartmentNode; actions: Actions; userOptions: UserOption[] }) {
  const [name, setName] = useState(department.name);
  return (
    <div className="rounded-lg border border-slate-200 p-4">
      <div className="flex items-end gap-2">
        <div className="flex-1"><Input label="Bölüm adı" value={name} onChange={event => setName(event.target.value)} /></div>
        <Button variant="secondary" disabled={name.trim() === department.name || name.trim().length < 2} onClick={() => actions.renameDepartment.mutate({ departmentId: department.id, name: name.trim() })}>Yeniden Adlandır</Button>
      </div>
      <h4 className="mt-4 text-sm font-semibold text-slate-600">Bölüm Başkanları</h4>
      {department.heads.length === 0 ? <p role="alert" className="mt-2 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">Önce bölüm başkanı atayın: başkan atanmadan bu bölümde Bologna içe aktarma ve ders oluşturma yapılamaz.</p> : null}
      <div className="mt-2">
        <UserRefList items={department.heads} removeLabel="Başkanlığı Kaldır" onRemove={userId => actions.removeHead.mutate({ departmentId: department.id, userId })} />
      </div>
      <UserPicker label="Bölüm başkanı ata" options={userOptions} exclude={department.heads} buttonLabel="Başkan Ata" onSubmit={userId => actions.assignHead.mutate({ departmentId: department.id, userId })} />
    </div>
  );
}

function YearsBlock({ faculty, actions }: { faculty: FacultyNode; actions: Actions }) {
  const [yearName, setYearName] = useState('');
  const [termYearId, setTermYearId] = useState('');
  const [season, setSeason] = useState<TermSeason>('Fall');
  const selectedYearId = termYearId || faculty.academicYears[0]?.id || '';
  const submitYear = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    actions.createYear.mutate({ name: yearName.trim(), isActive: false }, { onSuccess: () => setYearName('') });
  };
  const submitTerm = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    actions.createTerm.mutate({ academicYearId: selectedYearId, season });
  };
  return (
    <section>
      <h3 className="font-bold text-ink">Akademik Yıllar ve Dönemler</h3>
      <div className="mt-2 grid gap-3">
        {faculty.academicYears.map(year => (
          <div key={year.id} className="rounded-lg border border-slate-200 p-4">
            <p className="font-semibold text-ink">{year.name}{year.isActive ? ' (aktif)' : ''}</p>
            {year.terms.length === 0 && <p className="mt-1 text-sm text-slate-500">Dönem yok.</p>}
            {year.terms.map(term => <TermRow key={term.id} term={term} actions={actions} />)}
          </div>
        ))}
      </div>
      <form className="mt-4 flex items-end gap-2" onSubmit={submitYear}>
        <div className="flex-1"><Input label="Yeni akademik yıl (ör. 2027-2028)" value={yearName} onChange={event => setYearName(event.target.value)} required /></div>
        <Button type="submit" disabled={!yearName.trim() || actions.createYear.isPending}>Yıl Oluştur</Button>
      </form>
      <form className="mt-4 grid gap-2 sm:grid-cols-[1fr_1fr_auto] sm:items-end" onSubmit={submitTerm}>
        <Select label="Akademik yıl" value={selectedYearId} onChange={event => setTermYearId(event.target.value)}>
          {faculty.academicYears.map(year => <option key={year.id} value={year.id}>{year.name}</option>)}
        </Select>
        <Select label="Dönem" value={season} onChange={event => setSeason(event.target.value as TermSeason)}>
          <option value="Fall">Güz</option>
          <option value="Spring">Bahar</option>
        </Select>
        <Button type="submit" disabled={!selectedYearId || actions.createTerm.isPending}>Dönem Oluştur</Button>
      </form>
    </section>
  );
}

function TermRow({ term, actions }: { term: TermNode; actions: Actions }) {
  const [closing, setClosing] = useState<'Closed' | 'Archived' | null>(null);
  const changeStatus = (status: TermStatus) => {
    if (status === 'Open') {
      actions.changeTermStatus.mutate({ termId: term.id, status });
      return;
    }
    setClosing(status);
  };
  return (
    <div className="mt-2 flex flex-wrap items-center justify-between gap-2 text-sm">
      <span>{SEASON_LABELS[term.season]} · <strong>{STATUS_LABELS[term.status]}</strong></span>
      <span className="flex gap-2">
        {nextStatuses(term.status).map(status => (
          <Button key={status} variant="secondary" onClick={() => changeStatus(status)}>
            {STATUS_LABELS[status]} Yap
          </Button>
        ))}
      </span>
      {closing && (
        <TermCloseDialog termId={term.id} status={closing} termLabel={`${term.academicYear} ${SEASON_LABELS[term.season]}`} onClose={() => setClosing(null)} />
      )}
    </div>
  );
}

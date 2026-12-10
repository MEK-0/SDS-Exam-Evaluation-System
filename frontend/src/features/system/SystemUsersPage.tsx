// Sistem Yöneticisi: dekan ve bölüm başkanı hesaplarını açar, şifrelerini sıfırlar ve fakülte dekanlarını atar.
import { useState, type FormEvent } from 'react';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Input } from '../../components/ui/Input';
import { Select } from '../../components/ui/Select';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useCreateSystemAccount, useDeanActions, useResetSystemPassword, useSystemOrganization, useSystemUsers } from '../../hooks/useSystem';
import { TemporaryPasswordDialog } from '../admin/TemporaryPasswordDialog';
import type { SystemAccountRole, SystemFaculty, SystemUser } from '../../types/api';

const ROLE_LABELS: Record<string, string> = {
  SystemAdmin: 'Sistem Yöneticisi',
  Dean: 'Dekan',
  DepartmentHead: 'Bölüm Başkanı',
  Instructor: 'Öğretim Elemanı',
};

interface PasswordNotice {
  username: string;
  temporaryPassword: string;
}

function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'İşlem sırasında hata oluştu.';
}

function roleText(user: SystemUser): string {
  return user.roles.length > 0 ? user.roles.map(role => ROLE_LABELS[role] ?? role).join(', ') : 'Rolsüz';
}

function canResetPassword(user: SystemUser): boolean {
  return user.roles.includes('Dean') || user.roles.includes('DepartmentHead');
}

export function SystemUsersPage() {
  const users = useSystemUsers();
  const organization = useSystemOrganization();
  const [notice, setNotice] = useState<PasswordNotice | null>(null);

  if (users.isLoading || organization.isLoading) return <LoadingState label="Kullanıcılar yükleniyor..." />;
  if (users.isError || organization.isError) {
    return (
      <Card className="p-6">
        <EmptyState title="Kullanıcılar yüklenemedi" description={errorMessage(users.error ?? organization.error)} />
        <div className="flex justify-center pb-4">
          <Button variant="secondary" onClick={() => { void users.refetch(); void organization.refetch(); }}>Tekrar Dene</Button>
        </div>
      </Card>
    );
  }

  const faculties = organization.data?.faculties ?? [];
  return (
    <div className="grid gap-6">
      <div>
        <h1 className="text-2xl font-semibold text-ink">Kullanıcılar</h1>
        <p className="mt-1 text-sm text-slate-500">Dekan ve bölüm başkanı hesaplarını yönetin. Akademik verilere erişiminiz yoktur.</p>
      </div>
      <CreateAccountCard faculties={faculties} onCreated={setNotice} />
      <DeanCard faculties={faculties} users={users.data ?? []} />
      <UsersTable users={users.data ?? []} onReset={setNotice} />
      {notice ? <TemporaryPasswordDialog username={notice.username} temporaryPassword={notice.temporaryPassword} onClose={() => setNotice(null)} /> : null}
    </div>
  );
}

function CreateAccountCard({ faculties, onCreated }: { faculties: SystemFaculty[]; onCreated: (notice: PasswordNotice) => void }) {
  const create = useCreateSystemAccount();
  const [role, setRole] = useState<SystemAccountRole>('Dean');
  const [firstName, setFirstName] = useState('');
  const [lastName, setLastName] = useState('');
  const [username, setUsername] = useState('');
  const [facultyId, setFacultyId] = useState('');
  const [departmentId, setDepartmentId] = useState('');
  const departments = faculties.flatMap(faculty => faculty.departments);
  const targetMissing = role === 'Dean' ? !facultyId : !departmentId;

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    create.mutate(
      { firstName, lastName, username, role, facultyId: role === 'Dean' ? facultyId : undefined, departmentId: role === 'DepartmentHead' ? departmentId : undefined },
      {
        onSuccess: result => {
          onCreated({ username: result.user.username, temporaryPassword: result.temporaryPassword });
          setFirstName('');
          setLastName('');
          setUsername('');
        },
      },
    );
  }

  return (
    <Card className="p-6">
      <h2 className="text-lg font-semibold text-ink">Yeni Hesap Aç</h2>
      <p className="mt-1 text-sm text-slate-500">Hesap geçici şifreyle açılır; kullanıcı ilk girişte şifresini değiştirir.</p>
      <form className="mt-4 grid gap-3 sm:grid-cols-2" onSubmit={submit}>
        <Select label="Rol" value={role} onChange={event => setRole(event.target.value as SystemAccountRole)}>
          <option value="Dean">Dekan</option>
          <option value="DepartmentHead">Bölüm Başkanı</option>
        </Select>
        {role === 'Dean' ? (
          <Select label="Fakülte" value={facultyId} onChange={event => setFacultyId(event.target.value)}>
            <option value="">Seçiniz</option>
            {faculties.map(faculty => <option key={faculty.id} value={faculty.id}>{faculty.name}</option>)}
          </Select>
        ) : (
          <Select label="Bölüm" value={departmentId} onChange={event => setDepartmentId(event.target.value)}>
            <option value="">Seçiniz</option>
            {departments.map(department => <option key={department.id} value={department.id}>{department.name}</option>)}
          </Select>
        )}
        <Input label="Ad" value={firstName} onChange={event => setFirstName(event.target.value)} required />
        <Input label="Soyad" value={lastName} onChange={event => setLastName(event.target.value)} required />
        <Input label="E-posta (kullanıcı adı)" type="email" value={username} onChange={event => setUsername(event.target.value)} required />
        <div className="flex items-end">
          <Button type="submit" disabled={create.isPending || targetMissing}>{create.isPending ? 'Oluşturuluyor...' : 'Hesap Aç'}</Button>
        </div>
      </form>
      {create.isError ? <p className="mt-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700" role="alert">{errorMessage(create.error)}</p> : null}
    </Card>
  );
}

function DeanCard({ faculties, users }: { faculties: SystemFaculty[]; users: SystemUser[] }) {
  const actions = useDeanActions();
  const [selection, setSelection] = useState<Record<string, string>>({});
  const candidates = users.filter(user => user.isActive && !user.roles.includes('SystemAdmin'));

  return (
    <Card className="p-6">
      <h2 className="text-lg font-semibold text-ink">Fakülte Dekanları</h2>
      <p className="mt-1 text-sm text-slate-500">Dekan atayın veya dekanlık yetkisini kaldırın.</p>
      <div className="mt-4 grid gap-4">
        {faculties.map(faculty => (
          <div key={faculty.id} className="rounded-lg border border-slate-200 p-4">
            <p className="font-semibold text-ink">{faculty.name}</p>
            {faculty.deans.length === 0 ? <p className="mt-2 text-sm text-amber-700">Bu fakültede dekan atanmamış.</p> : (
              <ul className="mt-2 grid gap-2">
                {faculty.deans.map(dean => (
                  <li key={dean.userId} className="flex flex-wrap items-center justify-between gap-2 text-sm">
                    <span>{dean.displayName}</span>
                    <Button variant="secondary" disabled={actions.remove.isPending} onClick={() => actions.remove.mutate({ userId: dean.userId, facultyId: faculty.id })}>Dekanlığı Kaldır</Button>
                  </li>
                ))}
              </ul>
            )}
            <div className="mt-3 flex flex-wrap items-end gap-2">
              <Select label="Dekan ata" value={selection[faculty.id] ?? ''} onChange={event => setSelection({ ...selection, [faculty.id]: event.target.value })}>
                <option value="">Kullanıcı seçiniz</option>
                {candidates.filter(user => !faculty.deans.some(dean => dean.userId === user.id)).map(user => <option key={user.id} value={user.id}>{user.displayName} ({user.username})</option>)}
              </Select>
              <Button disabled={!selection[faculty.id] || actions.assign.isPending} onClick={() => actions.assign.mutate({ userId: selection[faculty.id], facultyId: faculty.id }, { onSuccess: () => setSelection({ ...selection, [faculty.id]: '' }) })}>Dekan Ata</Button>
            </div>
          </div>
        ))}
      </div>
      {(actions.assign.isError || actions.remove.isError) ? <p className="mt-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700" role="alert">{errorMessage(actions.assign.error ?? actions.remove.error)}</p> : null}
    </Card>
  );
}

function UsersTable({ users, onReset }: { users: SystemUser[]; onReset: (notice: PasswordNotice) => void }) {
  const reset = useResetSystemPassword();
  return (
    <Card>
      <div className="border-b border-slate-200 p-5">
        <h2 className="font-bold text-ink">Tüm Kullanıcılar</h2>
      </div>
      {users.length === 0 ? <EmptyState title="Kullanıcı bulunamadı" description="Henüz kayıtlı kullanıcı yok." /> : (
        <div className="overflow-x-auto">
          <table className="w-full min-w-[640px] text-left text-sm">
            <thead className="bg-slate-50 text-xs text-slate-600">
              <tr>
                <th className="px-4 py-3">Ad Soyad</th>
                <th className="px-4 py-3">Kullanıcı adı</th>
                <th className="px-4 py-3">Roller</th>
                <th className="px-4 py-3">Durum</th>
                <th className="px-4 py-3"><span className="sr-only">İşlemler</span></th>
              </tr>
            </thead>
            <tbody>
              {users.map(user => (
                <tr key={user.id} className="border-t border-slate-100">
                  <td className="px-4 py-3 font-medium text-ink">{user.displayName}</td>
                  <td className="px-4 py-3 text-slate-600">{user.username}</td>
                  <td className="px-4 py-3">{roleText(user)}</td>
                  <td className="px-4 py-3">{user.isActive ? (user.mustChangePassword ? 'Şifre değişimi bekliyor' : 'Aktif') : 'Pasif'}</td>
                  <td className="px-4 py-3 text-right">
                    {canResetPassword(user) ? (
                      <Button
                        variant="secondary"
                        disabled={reset.isPending}
                        onClick={() => reset.mutate(user.id, { onSuccess: result => onReset({ username: result.user.username, temporaryPassword: result.temporaryPassword }) })}
                      >
                        Şifre Sıfırla
                      </Button>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {reset.isError ? <p className="m-4 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700" role="alert">{errorMessage(reset.error)}</p> : null}
    </Card>
  );
}

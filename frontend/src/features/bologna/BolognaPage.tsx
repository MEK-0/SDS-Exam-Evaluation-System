// Bölüm Başkanı ve Dekanlık için Bologna içe aktarma, koordinatör hesabı ve toplu ders açma akışını sunar.
import { useState } from 'react';
import { canCreateCourse } from '../../app/permissions';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Select } from '../../components/ui/Select';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useOrganization } from '../../hooks/useOrganization';
import { authStore } from '../../services/authStore';
import { openTermOptions } from '../courses/termOptions';
import { CoordinatorAccountsCard } from './CoordinatorAccountsCard';
import { ImportCard } from './ImportCard';
import { ErrorBox } from './Messages';
import { OpenTermCard } from './OpenTermCard';

export function BolognaPage() {
  const user = authStore.getUser();
  const organization = useOrganization();
  const [chosenDepartmentId, setChosenDepartmentId] = useState('');
  const departments = (organization.data?.faculties ?? []).flatMap(faculty => faculty.departments
    .filter(department => canCreateCourse(user, department))
    .map(department => ({ id: department.id, name: department.name, terms: openTermOptions(faculty) })));
  const department = departments.find(item => item.id === chosenDepartmentId) ?? departments[0];

  return (
    <div className="grid gap-6">
      <div>
        <h1 className="text-2xl font-semibold text-ink">Bologna İçe Aktarma</h1>
        <p className="mt-1 text-sm text-slate-500">Katalog derslerini güncelleyin, koordinatör hesaplarını açın ve dönemin derslerini oluşturun.</p>
      </div>
      {organization.isLoading && <LoadingState label="Bölümler yükleniyor..." />}
      {organization.isError && (
        <Card className="grid justify-items-start gap-3 p-5">
          <ErrorBox error={organization.error} />
          <Button variant="secondary" onClick={() => void organization.refetch()}>Tekrar Dene</Button>
        </Card>
      )}
      {organization.isSuccess && !department && (
        <Card><EmptyState title="Yönettiğiniz bölüm yok" description="İçe aktarma yalnız Bölüm Başkanı ve Dekanlık içindir." /></Card>
      )}
      {department && (
        <>
          <div className="max-w-md">
            <Select label="Bölüm" value={department.id} onChange={event => setChosenDepartmentId(event.target.value)}>
              {departments.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
            </Select>
          </div>
          <div className="grid gap-6" key={department.id}>
            <ImportCard departmentId={department.id} />
            <CoordinatorAccountsCard departmentId={department.id} />
            <OpenTermCard departmentId={department.id} terms={department.terms} />
          </div>
        </>
      )}
    </div>
  );
}

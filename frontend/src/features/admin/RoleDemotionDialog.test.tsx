/* Rol düşürme onay penceresinin atama listesini, zorunlu gerekçeyi ve gönderilen yükü sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as adminApi from '../../services/adminApi';
import { UserEditor } from './AdminUsersPanel';
import type { ManagedUser } from '../../types/api';

vi.mock('../../services/adminApi', () => ({
  getUserCourses: vi.fn(),
  getUserRoleAssignments: vi.fn(),
  updateManagedUser: vi.fn(),
  assignCourse: vi.fn(),
  removeCourse: vi.fn(),
}));

const user: ManagedUser = {
  id: 'u1',
  username: 'ali@selcuk.edu.tr',
  displayName: 'Ali Veli',
  personnelNumber: null,
  role: 'Admin',
  isActive: true,
  mustChangePassword: false,
  departmentId: null,
};

function renderEditor() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <UserEditor user={user} onClose={vi.fn()} onSaved={vi.fn()} />
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(adminApi.getUserCourses).mockResolvedValue([]);
  vi.mocked(adminApi.updateManagedUser).mockResolvedValue(user);
  vi.mocked(adminApi.getUserRoleAssignments).mockResolvedValue([
    { id: 'a1', role: 'Dean', facultyId: 'f1', facultyName: 'Teknoloji Fakültesi', departmentId: null, departmentName: null },
    { id: 'a2', role: 'DepartmentHead', facultyId: 'f1', facultyName: 'Teknoloji Fakültesi', departmentId: 'd1', departmentName: 'Bilgisayar Mühendisliği' },
  ]);
});

async function startDemotion() {
  const actor = userEvent.setup();
  renderEditor();
  await actor.selectOptions(screen.getByLabelText('Rol'), 'Instructor');
  await actor.click(screen.getByRole('button', { name: 'Değişiklikleri kaydet' }));
  return actor;
}

describe('RoleDemotionDialog', () => {
  it('T2_Y6_2_DemotionDialogListsAssignmentsToRevoke', async () => {
    await startDemotion();
    const items = await screen.findAllByRole('listitem');
    expect(items).toHaveLength(2);
    expect(items[0]).toHaveTextContent('Dekanlık · Teknoloji Fakültesi');
    expect(items[1]).toHaveTextContent('Bölüm Başkanlığı · Bilgisayar Mühendisliği');
    expect(adminApi.updateManagedUser).not.toHaveBeenCalled();
  });

  it('T2_Y6_2_DemotionDialogBlocksSubmitWithoutReason', async () => {
    const actor = await startDemotion();
    const confirm = await screen.findByRole('button', { name: 'Onayla ve kaydet' });
    expect(confirm).toBeDisabled();
    await actor.type(screen.getByLabelText('Gerekçe'), '   ');
    expect(confirm).toBeDisabled();
    expect(adminApi.updateManagedUser).not.toHaveBeenCalled();
  });

  it('T2_Y6_2_DemotionConfirmSendsRevokedIdsAndReason', async () => {
    const actor = await startDemotion();
    await actor.type(await screen.findByLabelText('Gerekçe'), 'Görev değişikliği');
    await actor.click(screen.getByRole('button', { name: 'Onayla ve kaydet' }));
    expect(adminApi.updateManagedUser).toHaveBeenCalledWith(
      'u1',
      expect.objectContaining({ role: 'Instructor', revokedAssignmentIds: ['a1', 'a2'], reason: 'Görev değişikliği' }),
    );
  });

  it('T2_Y6_2_NonDemotionSavesWithoutDialog', async () => {
    const actor = userEvent.setup();
    renderEditor();
    await actor.click(screen.getByRole('button', { name: 'Değişiklikleri kaydet' }));
    expect(adminApi.getUserRoleAssignments).not.toHaveBeenCalled();
    expect(adminApi.updateManagedUser).toHaveBeenCalledTimes(1);
  });
});

/* Değerlendirme planı ekranında toplam denetimi, gerekçeli kayıt, salt okunur ve kilitli durumları sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as courseApi from '../../services/courseApi';
import type { AssessmentPlan } from '../../types/api';
import { AssessmentPlanPanel } from './AssessmentPlanPanel';
import { termEvaluationHint } from './assessmentPlan';

vi.mock('../../services/courseApi', () => ({ getAssessmentPlan: vi.fn(), saveAssessmentPlan: vi.fn() }));

const plan: AssessmentPlan = {
  courseId: 'c1',
  isDefault: true,
  versionId: null,
  versionNo: 0,
  midtermWeight: 40,
  finalWeight: 60,
  projectWeight: 0,
  homeworkWeight: 0,
  practiceWeight: 0,
  quizWeight: 0,
  makeUpRule: 'FacultyRule',
  effectiveMakeUpPolicy: 'ReplacesFinal',
  combineRule: 'Average',
  canEdit: true,
  isLocked: false,
  versions: [],
};

function renderPanel() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <AssessmentPlanPanel courseId="c1" />
    </QueryClientProvider>,
  );
}

async function setWeight(user: ReturnType<typeof userEvent.setup>, label: string, value: string) {
  const input = screen.getByLabelText(label);
  await user.clear(input);
  await user.type(input, value);
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(courseApi.getAssessmentPlan).mockResolvedValue(plan);
});

describe('AssessmentPlanPanel', () => {
  it('Y3_25_SaveDisabledUntilTotalIsHundred', async () => {
    const user = userEvent.setup();
    renderPanel();
    await screen.findByText('Toplam: %100');
    await setWeight(user, 'Proje (%)', '20');
    expect(screen.getByText('Toplam: %120')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Planı Kaydet' })).toBeDisabled();
    await setWeight(user, 'Vize (%)', '30');
    await setWeight(user, 'Final (%)', '50');
    expect(screen.getByRole('button', { name: 'Planı Kaydet' })).toBeEnabled();
  });

  it('K6_SaveRequiresReasonAndSendsSelectedRules', async () => {
    vi.mocked(courseApi.saveAssessmentPlan).mockResolvedValue(plan);
    const user = userEvent.setup();
    renderPanel();
    await screen.findByText('Toplam: %100');
    await user.selectOptions(screen.getByLabelText('Bütünleme kuralı'), 'OnlyIfHigher');
    await user.selectOptions(screen.getByLabelText('Aynı bileşendeki sınavlar'), 'Latest');
    await user.click(screen.getByRole('button', { name: 'Planı Kaydet' }));
    expect(screen.getByRole('alert')).toHaveTextContent('gerekçe girilmelidir');
    expect(courseApi.saveAssessmentPlan).not.toHaveBeenCalled();
    await user.type(screen.getByLabelText('Gerekçe'), 'Ders planı');
    await user.click(screen.getByRole('button', { name: 'Planı Kaydet' }));
    await waitFor(() => expect(courseApi.saveAssessmentPlan).toHaveBeenCalledWith('c1', {
      midtermWeight: 40,
      finalWeight: 60,
      projectWeight: 0,
      homeworkWeight: 0,
      practiceWeight: 0,
      quizWeight: 0,
      makeUpRule: 'OnlyIfHigher',
      combineRule: 'Latest',
      reason: 'Ders planı',
    }));
    expect(await screen.findByText('Değerlendirme planı kaydedildi.')).toBeInTheDocument();
  });

  it('Y3_25_ReadOnlyUserSeesPlanAndHistoryWithoutSave', async () => {
    vi.mocked(courseApi.getAssessmentPlan).mockResolvedValue({
      ...plan,
      canEdit: false,
      versions: [{ id: 'v1', versionNo: 1, midtermWeight: 40, finalWeight: 60, projectWeight: 0, homeworkWeight: 0, practiceWeight: 0, quizWeight: 0, makeUpRule: 'FacultyRule', combineRule: 'Average', reason: 'İlk plan', createdAt: '2026-10-01T00:00:00Z', createdByName: 'Deneme Sorumlu' }],
    });
    renderPanel();
    expect(await screen.findByLabelText('Vize (%)')).toBeDisabled();
    expect(screen.queryByRole('button', { name: 'Planı Kaydet' })).not.toBeInTheDocument();
    expect(screen.getByRole('cell', { name: 'İlk plan' })).toBeInTheDocument();
    expect(screen.getByText('Kayıtlı planda etkin kural: Bütünleme finalin yerine geçer.')).toBeInTheDocument();
  });

  it('KK7_Y6_12_LockedPlanExplainsFrozenResults', async () => {
    vi.mocked(courseApi.getAssessmentPlan).mockResolvedValue({ ...plan, canEdit: false, isLocked: true });
    renderPanel();
    expect(await screen.findByRole('status')).toHaveTextContent('plan değiştirilemez');
    expect(screen.queryByRole('button', { name: 'Planı Kaydet' })).not.toBeInTheDocument();
  });

  it('Y3_25_LoadErrorOffersRetry', async () => {
    vi.mocked(courseApi.getAssessmentPlan).mockRejectedValue(new Error('Sunucuya ulaşılamadı.'));
    renderPanel();
    expect(await screen.findByText('Sunucuya ulaşılamadı.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Tekrar Dene' })).toBeInTheDocument();
  });

  it('Y5_21_TermHintFollowsPlanComponents', () => {
    expect(termEvaluationHint(plan)).toBe('Vize ile final ya da bütünleme tamamlandığında açılır.');
    expect(termEvaluationHint({ ...plan, midtermWeight: 0, finalWeight: 80, quizWeight: 20 }))
      .toBe('Şu bileşenler tamamlandığında açılır: Final ya da Bütünleme, Kısa Sınav.');
  });
});

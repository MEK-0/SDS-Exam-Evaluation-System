/* Değerlendirme planı ekranında toplam denetimi, gerekçeli kayıt, salt okunur ve kilitli durumları sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as courseApi from '../../services/courseApi';
import type { AssessmentPlan } from '../../types/api';
import { AssessmentPlanPanel } from './AssessmentPlanPanel';
import { groupNoteOf, termEvaluationHint } from './assessmentPlan';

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

async function setValue(user: ReturnType<typeof userEvent.setup>, label: string, value: string) {
  const input = screen.getByLabelText(label);
  await user.clear(input);
  await user.type(input, value);
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(courseApi.getAssessmentPlan).mockResolvedValue(plan);
});

const groupedPlan: AssessmentPlan = {
  ...plan,
  isDefault: false,
  versionId: 'v1',
  versionNo: 1,
  groups: {
    midtermGroupWeight: 40,
    finalGroupWeight: 60,
    members: [
      { component: 'Midterm', group: 'Midterm', weight: 70, effectiveWeight: 28 },
      { component: 'Quiz', group: 'Midterm', weight: 30, effectiveWeight: 12 },
      { component: 'Final', group: 'Final', weight: 100, effectiveWeight: 60 },
    ],
  },
};

describe('AssessmentPlanPanel', () => {
  it('IP8_ShowsTwoGroupCardsWithDefaultGroupWeights', async () => {
    renderPanel();
    expect(await screen.findByRole('heading', { name: 'Vize (%40)' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Final (%60)' })).toBeInTheDocument();
    expect(screen.getByLabelText('Vize sınavı alt yüzdesi')).toHaveValue(100);
    expect(screen.getByLabelText('Final sınavı alt yüzdesi')).toHaveValue(100);
  });

  it('IP8_AddingComponentBreaksInnerTotalUntilFixedAndShowsEffectivePreview', async () => {
    const user = userEvent.setup();
    renderPanel();
    await screen.findByRole('heading', { name: 'Vize (%40)' });
    await user.selectOptions(screen.getByLabelText('Vize grubuna eklenecek bileşen'), 'Quiz');
    await user.click(within(screen.getByRole('region', { name: 'Vize grubu' })).getByRole('button', { name: '+ Bileşen ekle' }));
    await setValue(user, 'Kısa Sınav alt yüzdesi', '20');
    expect(screen.getByRole('button', { name: 'Planı Kaydet' })).toBeDisabled();
    expect(screen.getAllByText('Vize grubunun grup içi toplamı 100 olmalıdır.').length).toBeGreaterThan(0);
    await setValue(user, 'Vize sınavı alt yüzdesi', '80');
    expect(screen.getByRole('button', { name: 'Planı Kaydet' })).toBeEnabled();
    expect(screen.getByText("Kısa Sınav: dönem notunun %8'i")).toBeInTheDocument();
    expect(screen.getByText("Vize: dönem notunun %32'i")).toBeInTheDocument();
  });

  it('IP8_ComponentAlreadyInOneGroupCannotBeAddedToTheOther', async () => {
    const user = userEvent.setup();
    renderPanel();
    await screen.findByRole('heading', { name: 'Vize (%40)' });
    await user.selectOptions(screen.getByLabelText('Vize grubuna eklenecek bileşen'), 'Quiz');
    await user.click(within(screen.getByRole('region', { name: 'Vize grubu' })).getByRole('button', { name: '+ Bileşen ekle' }));
    const options = within(screen.getByLabelText('Final grubuna eklenecek bileşen')).getAllByRole('option').map(item => item.textContent);
    expect(options).not.toContain('Kısa Sınav');
    expect(options).toContain('Proje');
  });

  it('IP8_GroupWeightsMustTotalHundredAndZeroGroupSkipsInnerCheck', async () => {
    const user = userEvent.setup();
    renderPanel();
    await screen.findByRole('heading', { name: 'Vize (%40)' });
    await setValue(user, 'Vize grubu yüzdesi', '30');
    expect(screen.getByRole('button', { name: 'Planı Kaydet' })).toBeDisabled();
    expect(screen.getByText('Vize ve Final grup yüzdelerinin toplamı tam 100 olmalıdır.')).toBeInTheDocument();
    await setValue(user, 'Vize grubu yüzdesi', '0');
    await setValue(user, 'Final grubu yüzdesi', '100');
    await setValue(user, 'Vize sınavı alt yüzdesi', '55');
    expect(screen.getByRole('button', { name: 'Planı Kaydet' })).toBeEnabled();
  });

  it('IP8_SaveRequiresReasonAndSendsGroupsWithSelectedRules', async () => {
    vi.mocked(courseApi.saveAssessmentPlan).mockResolvedValue(groupedPlan);
    const user = userEvent.setup();
    renderPanel();
    await screen.findByRole('heading', { name: 'Vize (%40)' });
    await user.selectOptions(screen.getByLabelText('Bütünleme kuralı'), 'OnlyIfHigher');
    await user.selectOptions(screen.getByLabelText('Aynı bileşendeki sınavlar'), 'Latest');
    await user.click(screen.getByRole('button', { name: 'Planı Kaydet' }));
    expect(screen.getByRole('alert')).toHaveTextContent('gerekçe girilmelidir');
    expect(courseApi.saveAssessmentPlan).not.toHaveBeenCalled();
    await user.type(screen.getByLabelText('Gerekçe'), 'Ders planı');
    await user.click(screen.getByRole('button', { name: 'Planı Kaydet' }));
    await waitFor(() => expect(courseApi.saveAssessmentPlan).toHaveBeenCalledWith('c1', {
      groups: { midtermGroupWeight: 40, finalGroupWeight: 60, midtermExamWeight: 100, finalExamWeight: 100, components: [] },
      makeUpRule: 'OnlyIfHigher',
      combineRule: 'Latest',
      reason: 'Ders planı',
    }));
    expect(await screen.findByText('Değerlendirme planı kaydedildi.')).toBeInTheDocument();
  });

  it('IP8_LegacyPlanIsReadOnlyEskiPlanUntilSwitchedToGroups', async () => {
    const user = userEvent.setup();
    vi.mocked(courseApi.getAssessmentPlan).mockResolvedValue({ ...plan, isDefault: false, versionId: 'v0', versionNo: 1, isLegacy: true, groups: null });
    renderPanel();
    expect(await screen.findByText('Eski plan (grupsuz)')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Vize (%40)' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Planı Kaydet' })).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Gruplu plana geç' }));
    expect(screen.getByRole('heading', { name: 'Vize (%40)' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Planı Kaydet' })).toBeEnabled();
  });

  it('IP8_HistoryMarksLegacyVersionsAndShowsGroupVersions', async () => {
    vi.mocked(courseApi.getAssessmentPlan).mockResolvedValue({
      ...groupedPlan,
      versions: [
        { id: 'v2', versionNo: 2, midtermWeight: 28, finalWeight: 60, projectWeight: 0, homeworkWeight: 0, practiceWeight: 0, quizWeight: 12, makeUpRule: 'FacultyRule', combineRule: 'Average', reason: 'Yeni', createdAt: '2026-12-01T00:00:00Z', createdByName: 'A', groups: groupedPlan.groups },
        { id: 'v1', versionNo: 1, midtermWeight: 40, finalWeight: 60, projectWeight: 0, homeworkWeight: 0, practiceWeight: 0, quizWeight: 0, makeUpRule: 'FacultyRule', combineRule: 'Average', reason: 'Eski', createdAt: '2026-11-01T00:00:00Z', createdByName: 'A', groups: null },
      ],
    });
    renderPanel();
    expect(await screen.findByText(/Vize grubu %40 \(Vize 70, Kısa Sınav 30\)/)).toBeInTheDocument();
    expect(screen.getByText(/Vize %40 · Final %60 \(Eski plan\)/)).toBeInTheDocument();
  });

  it('Y3_25_ReadOnlyUserSeesGroupCardsAndHistoryWithoutSave', async () => {
    vi.mocked(courseApi.getAssessmentPlan).mockResolvedValue({ ...plan, canEdit: false });
    renderPanel();
    expect(await screen.findByLabelText('Vize grubu yüzdesi')).toBeDisabled();
    expect(screen.queryByRole('button', { name: 'Planı Kaydet' })).not.toBeInTheDocument();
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

  it('IP8_ComponentCardNoteShowsGroupAndSubWeight', () => {
    expect(groupNoteOf(groupedPlan.groups, 'Quiz')).toBe('Vize grubunda %30');
    expect(groupNoteOf(groupedPlan.groups, 'Project')).toBeNull();
    expect(groupNoteOf(null, 'Quiz')).toBeNull();
  });
});

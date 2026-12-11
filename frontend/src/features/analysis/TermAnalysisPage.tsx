/* Değerlendirme planındaki bileşenlere göre dönem raporunu gösterir. */
import { GitCompareArrows, Search } from 'lucide-react';
import { useMemo, useState } from 'react';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { useNavigate, useParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { LoadingState } from '../../components/ui/State';
import { useCourse } from '../../hooks/useCourses';
import { useTermAnalysis } from '../../hooks/useExams';
import { ReportSubmissionPanel } from '../reports/ReportSubmissionPanel';
import { formatWeight } from '../courses/assessmentPlan';
import { formatNumber, formatPercent } from './formatNumber';
import { FrozenTermNotice } from './FrozenTermNotice';
import { ReportDownloads } from './ReportDownloads';
import { TermCommentaryCard } from './TermCommentaryCard';
import { CourseReportLinks } from '../reports/CourseReportLinks';
import { buildGroupColumns, buildTermColumns, componentAverages, formatScore } from './termReportColumns';
import { EXAM_TYPE_LABELS } from '../exams/examTypes';
import { usePageTour } from '../tour/usePageTour';
import { PAGE_TOURS } from '../tour/tourSteps';

export function TermAnalysisPage() {
  usePageTour(PAGE_TOURS.termAnalysis);
  const { courseId = '' } = useParams();
  const navigate = useNavigate();
  const query = useTermAnalysis(courseId);
  const { data: course } = useCourse(courseId);
  const [search, setSearch] = useState('');
  const [letter, setLetter] = useState('Tümü');
  const rows = useMemo(
    () => (query.data?.students ?? []).filter(row =>
      `${row.studentNumber} ${row.studentName}`.toLocaleLowerCase('tr-TR').includes(search.toLocaleLowerCase('tr-TR'))
      && (letter === 'Tümü' || row.letterGrade === letter)),
    [query.data, search, letter],
  );

  if (query.isLoading) return <LoadingState label="Dönem raporu yükleniyor..." />;
  if (query.isError || !query.data) {
    return (
      <Card className="p-6">
        <p className="text-sm text-red-700">
          {query.error instanceof Error && query.error.message
            ? query.error.message
            : 'Dönem raporu alınamadı. Plandaki bileşenlerin sınavları tamamlandığında rapor açılır.'}
        </p>
        <div className="mt-4 flex flex-wrap gap-3">
          <Button onClick={() => query.refetch()}>Tekrar Dene</Button>
          <Button variant="secondary" onClick={() => navigate(`/course/${courseId}/term-comparison`)}>Dönemleri Karşılaştır</Button>
        </div>
        <div className="mt-4">
          <CourseReportLinks courseId={courseId} />
        </div>
      </Card>
    );
  }

  const { summary, students } = query.data;
  const components = query.data.components ?? [];
  const columns = [...buildTermColumns(components), ...buildGroupColumns(query.data.groups)];
  const weightText = components
    .map(item => `${item.component === 'Final' ? summary.effectiveExamLabel : EXAM_TYPE_LABELS[item.component]} ${formatWeight(item.weight)}`)
    .join(' · ');

  return (
    <div className="grid min-w-0 grid-cols-1 gap-6">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <h1 className="text-[28px] font-semibold text-ink">Dönem Analiz Raporu</h1>
          <p className="mt-1 text-sm text-slate-500">{weightText}</p>
        </div>
        <div className="flex flex-wrap items-start gap-2">
          <Button variant="secondary" onClick={() => navigate(`/course/${courseId}/term-comparison`)}>
            <GitCompareArrows size={16} /> Dönemleri Karşılaştır
          </Button>
          <ReportDownloads target="term" id={courseId} />
        </div>
      </div>
      {course ? <ReportSubmissionPanel course={course} /> : null}
      <CourseReportLinks courseId={courseId} />
      <FrozenTermNotice courseId={courseId} isFrozen={query.data.isFrozen} freezeNotice={query.data.freezeNotice} />
      {query.data.outcomeNotice && <p role="note" className="rounded-lg border border-amber-100 bg-amber-50 p-4 text-sm text-amber-800">{query.data.outcomeNotice.message}</p>}
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-5">
        <Metric label="Toplam öğrenci" value={formatNumber(summary.totalStudents)} />
        <Metric label="Değerlendirilen" value={formatNumber(summary.participatingStudents)} />
        <Metric label="Hiçbir sınava girmeyen" value={formatNumber(summary.neverAttendedStudents, '-')} />
        <Metric label="Ağırlıklı ortalama" value={formatScore(summary.weightedAverage)} />
        <Metric label="Geçme oranı" value={formatPercent(summary.successRate, '-')} />
        <Metric label="Geçen öğrenci" value={formatNumber(summary.passedCount, '-')} />
        <Metric label="Geçme sınırı (DC)" value={formatNumber(summary.passThreshold ?? null, '-')} />
        <Metric label="Medyan" value={formatNumber(summary.median, '-')} />
        <Metric label="Standart sapma" value={formatNumber(summary.standardDeviation, '-')} />
        <Metric label="En düşük" value={formatNumber(summary.minimum, '-')} />
        <Metric label="En yüksek" value={formatNumber(summary.maximum, '-')} />
      </div>
      <div className="grid gap-6 lg:grid-cols-2">
        <Card tourId="term-groups" className="p-6">
          <h2 className="text-lg font-semibold text-ink">Bileşen Ortalamaları</h2>
          <div className="mt-5 grid grid-cols-2 gap-3 sm:grid-cols-3">
            {componentAverages(components, summary).map(item => <Metric key={item.label} label={item.label} value={formatScore(item.value)} />)}
          </div>
        </Card>
        <Card tourId="term-letter-grades" className="p-6">
          <h2 className="text-lg font-semibold text-ink">Harf Notu Dağılımı</h2>
          <div className="mt-5 flex flex-wrap gap-3">
            {query.data.letterDistribution.map(item => (
              <div key={item.letter} className="rounded-lg bg-amber-50 px-4 py-3 text-center">
                <p className="font-semibold text-amber-800">{item.letter}</p>
                <p className="mt-1 text-sm text-slate-600">{item.count}</p>
              </div>
            ))}
            {query.data.letterDistribution.length === 0 && <p className="text-sm text-slate-500">Henüz harf notu yok.</p>}
          </div>
        </Card>
      </div>
      <Card className="p-6">
        <h2 className="text-lg font-semibold text-ink">Ağırlıklı Puan Dağılımı</h2>
        <div className="mt-5 h-64">
          <ResponsiveContainer width="100%" height="100%">
            <BarChart data={query.data.scoreDistribution}>
              <CartesianGrid strokeDasharray="3 3" vertical={false} />
              <XAxis dataKey="label" />
              <YAxis allowDecimals={false} />
              <Tooltip />
              <Bar dataKey="count" fill="#e5b52f" radius={[5, 5, 0, 0]} />
            </BarChart>
          </ResponsiveContainer>
        </div>
      </Card>
      <Card tourId="term-valid-exam" className="min-w-0 p-6">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <h2 className="text-lg font-semibold text-ink">Öğrenci Listesi</h2>
          <div className="flex flex-wrap gap-3">
            <div className="flex items-center gap-2 rounded-lg border border-slate-200 px-3">
              <Search size={16} className="text-slate-400" />
              <input value={search} onChange={event => setSearch(event.target.value)} placeholder="Öğrenci ara..." className="min-h-10 text-sm outline-none" />
            </div>
            <select aria-label="Harf notu filtresi" value={letter} onChange={event => setLetter(event.target.value)} className="min-h-10 rounded-lg border border-slate-200 px-3 text-sm">
              <option>Tümü</option>
              {['AA', 'BA', 'BB', 'CB', 'CC', 'DC', 'FF'].map(item => <option key={item}>{item}</option>)}
            </select>
          </div>
        </div>
        <div className="mt-5 overflow-x-auto">
          <table className="w-full min-w-[720px] text-left text-sm">
            <thead className="bg-amber-50 text-slate-700">
              <tr>
                {[
                  { header: 'Öğrenci No' },
                  { header: 'Ad Soyad' },
                  ...columns,
                  { header: 'Ağ. Ort.' },
                  { header: 'Harf' },
                ].map(item => (
                  <th key={item.header} title={'tooltip' in item ? item.tooltip : undefined} className="px-4 py-3">{item.header}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {rows.map(row => (
                <tr key={row.studentNumber} className="border-t border-slate-100">
                  <td className="px-4 py-3 text-slate-600">{row.studentNumber}</td>
                  <td className="px-4 py-3 font-medium text-ink">{row.studentName}</td>
                  {columns.map(column => <td key={column.header} className="px-4 py-3">{formatScore(column.value(row))}</td>)}
                  <td className="px-4 py-3 font-semibold">{formatScore(row.weightedScore)}</td>
                  <td className="px-4 py-3"><span className="rounded-full bg-amber-100 px-3 py-1 font-semibold text-amber-800">{row.letterGrade ?? '—'}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
          {rows.length === 0 && (
            <p className="py-8 text-center text-sm text-slate-500">
              {students.length === 0 ? 'Raporda öğrenci bulunmuyor.' : 'Filtreye uyan öğrenci bulunamadı.'}
            </p>
          )}
        </div>
      </Card>
      <TermCommentaryCard courseId={courseId} />
      <div className="flex justify-start"><Button variant="ghost" onClick={() => navigate(`/course/${courseId}`)}>Geri</Button></div>
    </div>
  );
}

function Metric({ label, value }: { label: string; value: string }) {
  return <div><p className="text-sm text-slate-500">{label}</p><p className="mt-2 text-xl font-semibold text-ink">{value}</p></div>;
}

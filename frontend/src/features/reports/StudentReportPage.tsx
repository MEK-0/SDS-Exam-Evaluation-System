// Seçilen öğrencinin sınav puanlarını, dönem sonucunu ve öğrenme çıktısı başarılarını gösterir.
import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Input } from '../../components/ui/Input';
import { Select } from '../../components/ui/Select';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useReportStudents, useStudentReport } from '../../hooks/useReports';
import type { StudentReport } from '../../types/api';
import { formatNumber, formatDate, formatPercent } from '../analysis/formatNumber';
import { FrozenTermNotice } from '../analysis/FrozenTermNotice';
import { ReportDownloads } from '../analysis/ReportDownloads';
import { formatWeight } from '../courses/assessmentPlan';
import { ReportErrorCard, ReportHeading, ReportTable } from './ReportParts';

export function StudentReportPage() {
  const { courseId = '' } = useParams();
  const navigate = useNavigate();
  const students = useReportStudents(courseId);
  const [search, setSearch] = useState('');
  const [studentNumber, setStudentNumber] = useState('');

  if (students.isLoading) return <LoadingState label="Öğrenci listesi yükleniyor..." />;
  if (students.isError || !students.data) {
    return <ReportErrorCard message={students.error?.message ?? 'Öğrenci listesi alınamadı.'} onRetry={() => students.refetch()} />;
  }

  const term = search.trim().toLocaleLowerCase('tr-TR');
  const options = students.data.filter(item =>
    item.studentNumber === studentNumber
    || `${item.studentNumber} ${item.studentName}`.toLocaleLowerCase('tr-TR').includes(term));

  return (
    <div className="grid min-w-0 grid-cols-1 gap-6">
      <ReportHeading title="Öğrenci Raporu" subtitle="Bir öğrencinin bu dersteki sınav, dönem ve öğrenme çıktısı sonuçları." />
      {students.data.length === 0 ? (
        <Card className="p-6">
          <EmptyState title="Öğrenci bulunmuyor" description="Bu derste henüz sınıf listesi yüklenmedi." />
        </Card>
      ) : (
        <>
          <Card className="grid gap-4 p-5 sm:grid-cols-2">
            <Input label="Öğrenci ara" value={search} onChange={event => setSearch(event.target.value)} placeholder="Numara ya da ad" />
            <Select label="Öğrenci" value={studentNumber} onChange={event => setStudentNumber(event.target.value)}>
              <option value="">Öğrenci seçin</option>
              {options.map(item => <option key={item.studentNumber} value={item.studentNumber}>{item.studentNumber} — {item.studentName}</option>)}
            </Select>
          </Card>
          {studentNumber ? (
            <StudentReportContent key={studentNumber} courseId={courseId} studentNumber={studentNumber} />
          ) : (
            <Card className="p-6">
              <EmptyState title="Öğrenci seçilmedi" description="Raporu görmek için listeden bir öğrenci seçin." />
            </Card>
          )}
        </>
      )}
      <div className="flex justify-start"><Button variant="ghost" onClick={() => navigate(`/course/${courseId}`)}>Geri</Button></div>
    </div>
  );
}

function StudentReportContent({ courseId, studentNumber }: { courseId: string; studentNumber: string }) {
  const report = useStudentReport(courseId, studentNumber);

  if (report.isLoading) return <LoadingState label="Öğrenci raporu yükleniyor..." />;
  if (report.isError || !report.data) {
    return <ReportErrorCard message={report.error?.message ?? 'Öğrenci raporu alınamadı.'} onRetry={() => report.refetch()} />;
  }
  const data = report.data;

  return (
    <>
      <Card className="flex flex-wrap items-start justify-between gap-4 p-5">
        <div>
          <h2 className="text-lg font-semibold text-ink">{data.studentName}</h2>
          <p className="mt-1 text-sm text-slate-500">{data.studentNumber} · {data.courseCode} — {data.courseName} · {data.termName}</p>
        </div>
        <ReportDownloads target="student" id={courseId} params={{ studentNumber }} anonymousDefault={false} />
      </Card>
      <FrozenTermNotice courseId={courseId} isFrozen={data.isFrozen} freezeNotice={data.freezeNotice} />
      <ExamSection report={data} />
      <TermSection report={data} />
      <OutcomeSection report={data} />
    </>
  );
}

function ExamSection({ report }: { report: StudentReport }) {
  return (
    <Card className="min-w-0 p-5">
      <h2 className="text-base font-bold text-ink">Sınav Puanları</h2>
      {report.exams.length === 0 ? (
        <p className="mt-3 text-sm text-slate-500">Öğrencinin tamamlanmış sınavı yok.</p>
      ) : (
        <ReportTable
          label="Sınav puanları"
          columns={['Sınav', 'Tarih', 'Durum', 'Puan']}
          rows={report.exams.map(exam => ({
            key: exam.examId,
            cells: [exam.examTypeName, formatDate(exam.examDate), exam.status, formatNumber(exam.score)],
          }))}
        />
      )}
    </Card>
  );
}

function TermSection({ report }: { report: StudentReport }) {
  const values = [
    ...report.components.map(item => ({ label: `${item.componentName} (${formatWeight(item.weight)})`, value: formatNumber(item.score) })),
    ...(report.term
      ? [
        { label: 'Dönem notu', value: formatNumber(report.term.weightedScore) },
        { label: 'Harf notu', value: report.term.letterGrade ?? '—' },
        { label: 'Durum', value: report.term.status },
      ]
      : []),
  ];
  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Dönem Sonucu</h2>
      {report.termMessage && <p role="note" className="mt-3 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">{report.termMessage}</p>}
      <dl className="mt-4 grid gap-4 sm:grid-cols-3 xl:grid-cols-6">
        {values.map(item => (
          <div key={item.label}>
            <dt className="text-sm text-slate-500">{item.label}</dt>
            <dd className="mt-1 text-lg font-semibold text-ink">{item.value}</dd>
          </div>
        ))}
      </dl>
    </Card>
  );
}

function OutcomeSection({ report }: { report: StudentReport }) {
  return (
    <Card className="min-w-0 p-5">
      <h2 className="text-base font-bold text-ink">Öğrenme Çıktısı Başarıları</h2>
      <p className="mt-1 text-sm text-slate-500">Başarı eşiği: {formatPercent(report.outcomeSuccessThreshold)}</p>
      {report.outcomes.length === 0 ? (
        <p className="mt-3 text-sm text-slate-500">Tanımlı öğrenme çıktısı yok.</p>
      ) : (
        <ReportTable
          label="Öğrencinin öğrenme çıktısı başarıları"
          columns={['Çıktı', 'Sürüm', 'Tanım', 'Başarı', 'Alınan', 'Dağıtılan', 'Durum']}
          rows={report.outcomes.map(item => ({
            key: item.outcomeId,
            cells: [
              item.code,
              formatNumber(item.versionNo),
              item.description,
              formatPercent(item.successRate),
              formatNumber(item.earnedPoints),
              formatNumber(item.distributedPoints),
              item.status,
            ],
          }))}
        />
      )}
    </Card>
  );
}

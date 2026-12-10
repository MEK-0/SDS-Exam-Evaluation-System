// Tamamlanmış sınavın en yüksek, ortanca ve en düşük notlu örnek kâğıtlarını gösterir.
import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Select } from '../../components/ui/Select';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useExam } from '../../hooks/useExams';
import { useSamplePapers } from '../../hooks/useReports';
import type { SamplePaper } from '../../types/api';
import { formatDate, formatNumber } from '../analysis/formatNumber';
import { ReportDownloads } from '../analysis/ReportDownloads';
import { ReportErrorCard, ReportHeading, ReportTable } from './ReportParts';

const DEFAULT_PER_GROUP = 3;
const PER_GROUP_OPTIONS = Array.from({ length: 10 }, (_, index) => index + 1);
const LEVEL_ORDER = ['En yüksek', 'Ortanca', 'En düşük'];

export function SamplePapersPage() {
  const { courseId = '', examId = '', examType = '' } = useParams();
  const navigate = useNavigate();
  const [perGroup, setPerGroup] = useState(DEFAULT_PER_GROUP);
  const samples = useSamplePapers(examId, perGroup);
  const exam = useExam(examId);
  const hasOpticalSection = exam.data !== undefined && exam.data.evaluationType !== 'OpenEnded';

  if (samples.isLoading) return <LoadingState label="Örnek kâğıtlar yükleniyor..." />;
  if (samples.isError || !samples.data) {
    return <ReportErrorCard message={samples.error?.message ?? 'Örnek kâğıtlar alınamadı.'} onRetry={() => samples.refetch()} />;
  }
  const data = samples.data;

  return (
    <div className="grid min-w-0 grid-cols-1 gap-6">
      <ReportHeading
        title="Örnek Kâğıtlar"
        subtitle={`${data.courseCode} — ${data.courseName} · ${data.examTypeName} · ${formatDate(data.examDate, 'Tarih girilmemiş')}`}
        actions={<ReportDownloads target="samplePapers" id={examId} params={{ perGroup }} anonymousDefault opticalTarget={hasOpticalSection ? 'samplePapersOptical' : undefined} />}
      />
      <Card className="max-w-sm p-4">
        <Select label="Her gruptan öğrenci sayısı" value={perGroup} onChange={event => setPerGroup(Number(event.target.value))}>
          {PER_GROUP_OPTIONS.map(count => <option key={count} value={count}>{count}</option>)}
        </Select>
      </Card>
      {data.warning && (
        <p role="alert" className="rounded-lg border border-amber-200 bg-amber-50 p-4 text-sm text-amber-800">{data.warning}</p>
      )}
      {data.message && data.papers.length > 0 && (
        <p role="note" className="rounded-lg border border-amber-200 bg-amber-50 p-4 text-sm text-amber-800">{data.message}</p>
      )}
      {data.papers.length === 0 ? (
        <Card className="p-6">
          <EmptyState title="Örnek kâğıt yok" description={data.message ?? 'Notlandırılmış öğrenci bulunmuyor.'} />
        </Card>
      ) : (
        LEVEL_ORDER.map(level => ({ level, papers: data.papers.filter(paper => paper.level === level) }))
          .filter(group => group.papers.length > 0)
          .map(group => (
            <section key={group.level} aria-label={`${group.level} (${group.papers.length})`} className="grid min-w-0 gap-4">
              <h2 className="text-lg font-bold text-ink">{group.level} ({group.papers.length})</h2>
              {group.papers.map(paper => <PaperCard key={paper.studentNumber} paper={paper} />)}
            </section>
          ))
      )}
      <div className="flex justify-start">
        <Button variant="ghost" onClick={() => navigate(`/course/${courseId}/exam/${examType}/analysis/${examId}`)}>Geri</Button>
      </div>
    </div>
  );
}

function PaperCard({ paper }: { paper: SamplePaper }) {
  return (
    <Card className="min-w-0 p-5">
      <h3 className="text-base font-bold text-ink">{paper.studentNumber} — {paper.studentName}</h3>
      <p className="mt-1 text-sm text-slate-600">
        Kitapçık {paper.bookletCode ?? '—'} · Nihai not <strong>{formatNumber(paper.score)}</strong>
      </p>
      {paper.answers.length > 0 && (
        <ReportTable
          label={`${paper.studentNumber} cevapları`}
          columns={['Soru', 'Öğrenci Cevabı', 'Doğru Cevap', 'Puan', 'Azami Puan', 'Açıklama']}
          rows={paper.answers.map(answer => ({
            key: String(answer.questionNumber),
            cells: [
              formatNumber(answer.questionNumber),
              answer.studentAnswer || '—',
              answer.correctAnswer || '—',
              formatNumber(answer.points),
              formatNumber(answer.maximumPoints),
              answer.note ?? '',
            ],
          }))}
        />
      )}
    </Card>
  );
}

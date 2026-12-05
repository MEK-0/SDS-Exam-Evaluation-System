// Seçilen öğrencinin cevaplarını, puanlarını ve öğrenme çıktısı başarısını gösterir.
import { useMemo, useState } from 'react';
import { Card } from '../../components/ui/Card';
import { LoadingState } from '../../components/ui/State';
import type { AnalysisStudent, AnalysisStudentDetail, StudentManualQuestion, StudentOutcome } from '../../types/api';
import { formatNumber, formatPercent } from './formatNumber';
import { ContributionDetails, OutcomeStatusBadge } from './OutcomeDetails';

interface Props {
  students: AnalysisStudent[];
  studentId: string;
  onSelect: (studentId: string) => void;
  selected: AnalysisStudentDetail | null;
  isFetching: boolean;
}

export function StudentPerformanceCard({ students, studentId, onSelect, selected, isFetching }: Props) {
  const [search, setSearch] = useState('');
  const filtered = useMemo(
    () => students.filter(item => `${item.studentNumber} ${item.studentName}`.toLocaleLowerCase('tr-TR').includes(search.toLocaleLowerCase('tr-TR'))),
    [students, search],
  );

  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Öğrenci Performans İncelemesi</h2>
      <div className="mt-4 grid gap-2 sm:grid-cols-2">
        <input value={search} onChange={event => setSearch(event.target.value)} placeholder="Öğrenci ara (numara veya isim)..." className="min-w-0 rounded-lg border border-slate-200 px-3 py-2 text-sm outline-none focus:border-brand-500" />
        <select aria-label="Öğrenci seçimi" value={studentId} onChange={event => onSelect(event.target.value)} className="min-w-0 rounded-lg border border-slate-200 px-3 py-2 text-sm">
          <option value="">Öğrenci seçiniz</option>
          {filtered.map(item => <option key={item.studentId} value={item.studentId}>{item.studentNumber} — {item.studentName}</option>)}
        </select>
      </div>
      {isFetching && <LoadingState label="Öğrenci verileri yükleniyor..." />}
      {!isFetching && selected && <StudentDetail selected={selected} />}
      {!isFetching && !selected && <p className="mt-8 text-center text-sm text-slate-400">Detaylı soru cevaplarını incelemek için yukarıdan bir öğrenci seçiniz.</p>}
    </Card>
  );
}

function StudentDetail({ selected }: { selected: AnalysisStudentDetail }) {
  return (
    <div className="mt-5">
      <div className="grid grid-cols-2 gap-3 text-sm sm:grid-cols-4">
        <div><p className="text-slate-500">Öğrenci</p><strong>{selected.studentName}</strong></div>
        <div><p className="text-slate-500">Kitapçık</p><strong>{selected.bookletCode ?? '—'}</strong></div>
        <div><p className="text-slate-500">Ham / Düzeltilmiş</p><strong>{formatNumber(selected.rawScore)} / {formatNumber(selected.adjustedScore)}</strong></div>
        <div><p className="text-slate-500">D / Y / B</p><strong>{selected.correctCount} / {selected.wrongCount} / {selected.blankCount}</strong></div>
      </div>
      {selected.manualScore !== undefined && selected.manualScore !== null && (
        <p className="mt-3 text-sm text-slate-600">Optik bölüm: <strong>{formatNumber(selected.opticalScore)}</strong> · Açık uçlu bölüm: <strong>{formatNumber(selected.manualScore)}</strong></p>
      )}
      {selected.questions.length > 0 && (
        <div className="mt-4 max-h-40 overflow-auto">
          <table className="w-full text-left text-xs">
            <thead><tr className="border-b text-slate-500"><th className="p-2">Soru</th><th className="p-2">Öğrenci cevabı</th><th className="p-2">Doğru cevap</th></tr></thead>
            <tbody>
              {selected.questions.map(item => (
                <tr className="border-b border-slate-100" key={item.questionNumber}>
                  <td className="p-2">S{item.questionNumber}</td>
                  <td className="p-2">{item.studentAnswer}</td>
                  <td className="p-2">{item.acceptedAnswer}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {selected.manualQuestions?.length ? <ManualQuestionTable questions={selected.manualQuestions} /> : null}
      {selected.learningOutcomes && <StudentOutcomes outcomes={selected.learningOutcomes} />}
    </div>
  );
}

function ManualQuestionTable({ questions }: { questions: StudentManualQuestion[] }) {
  return (
    <div className="mt-4 max-h-40 overflow-auto">
      <h3 className="text-sm font-semibold text-ink">Açık Uçlu Sorular</h3>
      <table className="w-full text-left text-xs">
        <thead>
          <tr className="border-b text-slate-500">
            <th className="p-2">Soru</th>
            <th className="p-2">Alınan puan</th>
            <th className="p-2">Azami puan</th>
          </tr>
        </thead>
        <tbody>
          {questions.map(item => (
            <tr className="border-b border-slate-100" key={item.questionNumber}>
              <td className="p-2">S{item.questionNumber}</td>
              <td className="p-2">{formatNumber(item.points)}</td>
              <td className="p-2">{formatNumber(item.maximumPoints)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function StudentOutcomes({ outcomes }: { outcomes: StudentOutcome[] }) {
  return (
    <div className="mt-4">
      <h3 className="text-sm font-semibold text-ink">Öğrenme Çıktısı Başarısı</h3>
      {outcomes.length === 0 && <p className="mt-2 text-sm text-slate-500">Bu öğrenci için öğrenme çıktısı başarısı hesaplanmadı.</p>}
      <ul className="mt-2 grid max-h-72 gap-2 overflow-auto">
        {outcomes.map(item => (
          <li key={item.id} className="rounded-lg border border-slate-100 p-3 text-sm">
            <div className="flex flex-wrap items-start justify-between gap-2">
              <span className="min-w-0 flex-1"><strong className="mr-2">{item.code}</strong>{item.description}</span>
              <span className="flex items-center gap-2">{formatPercent(item.successRate)}<OutcomeStatusBadge status={item.status} /></span>
            </div>
            <ContributionDetails contributions={item.contributions} />
          </li>
        ))}
      </ul>
    </div>
  );
}

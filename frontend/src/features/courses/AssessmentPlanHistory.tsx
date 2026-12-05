// Ders değerlendirme planının sürüm geçmişini tablo olarak gösterir.
import type { AssessmentPlanVersion } from '../../types/api';
import { EXAM_TYPE_LABELS } from '../exams/examTypes';
import { COMBINE_RULE_LABELS, PLAN_COMPONENTS, PLAN_MAKE_UP_RULE_LABELS, formatWeight } from './assessmentPlan';

const COLUMNS = ['Sürüm', 'Ağırlıklar', 'Bütünleme', 'Birleştirme', 'Tarih', 'Kaydeden', 'Gerekçe'];

function describeWeights(version: AssessmentPlanVersion): string {
  return PLAN_COMPONENTS
    .filter(item => version[item.key] > 0)
    .map(item => `${EXAM_TYPE_LABELS[item.type]} ${formatWeight(version[item.key])}`)
    .join(' · ');
}

export function AssessmentPlanHistory({ versions }: { versions: AssessmentPlanVersion[] }) {
  return (
    <div className="mt-6">
      <h3 className="text-sm font-semibold text-ink">Sürüm geçmişi</h3>
      {versions.length === 0 ? (
        <p className="mt-2 text-sm text-slate-500">Henüz kaydedilmiş plan sürümü yok.</p>
      ) : (
        <div className="mt-3 overflow-x-auto rounded-xl border border-slate-200">
          <table className="w-full min-w-[760px] text-left text-sm">
            <thead className="bg-amber-50 text-xs text-slate-700">
              <tr>{COLUMNS.map(column => <th key={column} className="px-4 py-3">{column}</th>)}</tr>
            </thead>
            <tbody>
              {versions.map(version => (
                <tr key={version.id} className="border-t border-slate-100 align-top">
                  <td className="px-4 py-3 font-semibold text-ink">{version.versionNo}</td>
                  <td className="px-4 py-3">{describeWeights(version)}</td>
                  <td className="px-4 py-3">{PLAN_MAKE_UP_RULE_LABELS[version.makeUpRule]}</td>
                  <td className="px-4 py-3">{COMBINE_RULE_LABELS[version.combineRule]}</td>
                  <td className="px-4 py-3">{new Date(version.createdAt).toLocaleDateString('tr-TR')}</td>
                  <td className="px-4 py-3">{version.createdByName || '—'}</td>
                  <td className="px-4 py-3 text-slate-600">{version.reason || '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}

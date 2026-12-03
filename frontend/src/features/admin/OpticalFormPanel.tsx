// Optik Form Ayarları sekmesi: kayıtlı formlar, yeni form düzeni, alan kartları, canlı önizleme, kopyalama ve sürüm geçmişi.
import { useState } from 'react';
import { Copy, Plus } from 'lucide-react';
import { Card } from '../../components/ui/Card';
import { Button } from '../../components/ui/Button';
import { Input } from '../../components/ui/Input';
import { Select } from '../../components/ui/Select';
import { Badge } from '../../components/ui/Badge';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useClearDefaultOpticalTemplate, useCreateOpticalTemplate, useOpticalTemplates, useSetDefaultOpticalTemplate, useUpdateOpticalTemplate } from '../../hooks/useOpticalTemplates';
import type { OpticalEncodingMode, OpticalTemplate } from '../../types/api';
import { CopyTemplateDialog } from './CopyTemplateDialog';
import { ErrorText } from './ErrorText';
import { OpticalTemplateHistory } from './OpticalTemplateHistory';
import { useManagedFaculties } from './useManagedFaculties';
import { buildPreview, draftFromTemplate, emptyDraft, ENCODING_OPTIONS, FIELD_DEFINITIONS, requestFromDraft, SAMPLE_LINE, validateLayout } from './opticalLayout';
import type { FieldKey, LayoutDraft } from './opticalLayout';

export function OpticalFormPanel() {
  const templates = useOpticalTemplates();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);

  if (templates.isLoading) return <LoadingState label="Optik formlar yükleniyor..." />;
  if (templates.isError || !templates.data) {
    return (
      <Card>
        <ErrorText error={templates.error ?? new Error('Optik formlar alınamadı.')} />
        <div className="px-5 pb-5"><Button variant="secondary" onClick={() => templates.refetch()}>Tekrar Dene</Button></div>
      </Card>
    );
  }

  const list = templates.data;
  const selected = list.find(item => item.id === selectedId) ?? list.find(item => item.isDefault) ?? list[0] ?? null;
  const baseTemplate = list.find(item => item.isDefault) ?? list[0] ?? null;
  const editorKey = creating || !selected ? 'new' : `${selected.id}-${selected.currentVersion.versionNo}-${selected.isDefault}`;

  return (
    <div className="grid gap-5">
      <Card className="p-5">
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-sm text-slate-500">Kayıtlı formlar:</span>
          {list.map(item => {
            const active = !creating && selected?.id === item.id;
            return (
              <button
                key={item.id}
                onClick={() => { setCreating(false); setSelectedId(item.id); }}
                aria-pressed={active}
                className={`inline-flex items-center gap-2 rounded-full border px-4 py-1.5 text-sm font-semibold ${active ? 'border-brand-500 bg-brand-50 text-ink' : 'border-slate-200 bg-white text-slate-600 hover:border-brand-500'}`}
              >
                {item.name}
                {item.isDefault ? <Badge tone="success">aktif</Badge> : null}
                {item.isSystem ? <Badge>sistem</Badge> : null}
              </button>
            );
          })}
          <button
            onClick={() => setCreating(true)}
            aria-pressed={creating}
            className={`inline-flex items-center gap-1 rounded-full border border-dashed px-4 py-1.5 text-sm font-semibold ${creating ? 'border-brand-500 bg-brand-50 text-ink' : 'border-slate-300 text-slate-600 hover:border-brand-500'}`}
          >
            <Plus size={14} />Yeni form düzeni
          </button>
        </div>
      </Card>
      {list.length === 0 && !creating ? <EmptyState title="Kayıtlı optik form yok." description="Başlamak için Yeni form düzeni ekleyin." /> : null}
      {(creating || selected) ? (
        <OpticalFormEditor
          key={editorKey}
          template={creating ? null : selected}
          baseTemplate={baseTemplate}
          onSaved={id => { setCreating(false); setSelectedId(id); }}
        />
      ) : null}
      {!creating && selected ? <OpticalTemplateHistory templateId={selected.id} currentVersionNo={selected.currentVersion.versionNo} /> : null}
    </div>
  );
}

interface EditorProps { template: OpticalTemplate | null; baseTemplate: OpticalTemplate | null; onSaved: (id: string) => void; }

function OpticalFormEditor({ template, baseTemplate, onSaved }: EditorProps) {
  const source = template ?? baseTemplate;
  const [name, setName] = useState(template?.name ?? '');
  const [draft, setDraft] = useState<LayoutDraft>(source ? draftFromTemplate(source) : emptyDraft());
  const [blankMarkChar, setBlankMarkChar] = useState(source?.currentVersion.blankMarkChar ?? ' ');
  const [doubleMarkChar, setDoubleMarkChar] = useState(source?.currentVersion.doubleMarkChar ?? '*');
  const [encodingMode, setEncodingMode] = useState<OpticalEncodingMode>(source?.currentVersion.encodingMode ?? 'Auto');
  const [makeDefault, setMakeDefault] = useState(false);
  const [line, setLine] = useState(SAMPLE_LINE);
  const [copying, setCopying] = useState(false);
  const [pickedFacultyId, setPickedFacultyId] = useState('');
  const { managedIds, faculties } = useManagedFaculties();
  const newFacultyId = faculties.length > 1 ? pickedFacultyId || faculties[0].id : undefined;
  const outsideScope = Boolean(template?.facultyId && managedIds && !managedIds.includes(template.facultyId));
  const readOnly = Boolean(template?.isSystem) || outsideScope;
  const create = useCreateOpticalTemplate();
  const update = useUpdateOpticalTemplate(template?.id ?? '');
  const setDefault = useSetDefaultOpticalTemplate();
  const clearDefault = useClearDefaultOpticalTemplate();

  const errors = validateLayout(draft);
  if (name.trim() === '') errors.push('Form adı zorunludur.');
  if (blankMarkChar.length !== 1) errors.push('Boş işaret karakteri tek karakter olmalıdır.');
  if (doubleMarkChar.length !== 1) errors.push('Çift işaret karakteri tek karakter olmalıdır.');
  if (blankMarkChar.length === 1 && blankMarkChar === doubleMarkChar) errors.push('Boş ve çift işaret karakterleri farklı olmalıdır.');
  const preview = buildPreview(draft, line);
  const saving = create.isPending || update.isPending;
  const mutationError = create.error ?? update.error ?? setDefault.error ?? clearDefault.error;

  function changeField(key: FieldKey, part: 'start' | 'end', value: string) {
    setDraft({ ...draft, [key]: { ...draft[key], [part]: value } });
  }

  function save() {
    const settings = { name, blankMarkChar, doubleMarkChar, encodingMode, isDefault: template ? template.isDefault : makeDefault };
    const request = requestFromDraft(draft, settings);
    if (template) update.mutate(request, { onSuccess: saved => onSaved(saved.id) });
    else create.mutate({ ...request, facultyId: newFacultyId }, { onSuccess: saved => onSaved(saved.id) });
  }

  return (
    <div className="grid gap-5">
      <Card className="p-5">
        <div className="grid gap-4 sm:grid-cols-[1fr_auto] sm:items-end">
          <Input label="Form adı" value={name} disabled={readOnly} onChange={event => setName(event.target.value)} placeholder="Örn. Selçuk Standart Optik Form" required />
          <div className="flex flex-wrap items-center gap-3">
            {template?.isDefault ? <Badge tone="success">Aktif form</Badge> : null}
            {template && !template.isDefault && !readOnly ? (
              <Button variant="secondary" onClick={() => setDefault.mutate(template.id)} disabled={setDefault.isPending}>Varsayılan yap</Button>
            ) : null}
            {template?.isDefault && !readOnly ? (
              <Button variant="secondary" onClick={() => clearDefault.mutate(template.id)} disabled={clearDefault.isPending}>Sistem varsayılanına dön</Button>
            ) : null}
            {!template ? (
              <label className="flex items-center gap-2 text-sm text-slate-700">
                <input type="checkbox" checked={makeDefault} onChange={event => setMakeDefault(event.target.checked)} />
                Kaydedince aktif yap
              </label>
            ) : null}
            {template ? <Button variant="secondary" onClick={() => setCopying(true)}><Copy size={16} />Kopyala</Button> : null}
            {!readOnly ? <Button onClick={save} disabled={errors.length > 0 || saving}>{saving ? 'Kaydediliyor...' : 'Kaydet'}</Button> : null}
          </div>
        </div>
        {!template && faculties.length > 1 ? (
          <div className="mt-4">
            <Select label="Fakülte" value={newFacultyId} onChange={event => setPickedFacultyId(event.target.value)}>
              {faculties.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
            </Select>
          </div>
        ) : null}
        {template && !template.isSystem && template.facultyName ? <p className="mt-3 text-sm text-slate-500">Fakülte: {template.facultyName}</p> : null}
        {template?.isSystem ? <p className="mt-3 rounded-lg border border-amber-100 bg-amber-50 p-3 text-sm text-amber-800">Sistem varsayılanı şablonlar değiştirilemez. Değiştirmek için şablonu fakültenize kopyalayın.</p> : null}
        {outsideScope ? <p className="mt-3 rounded-lg border border-amber-100 bg-amber-50 p-3 text-sm text-amber-800">Bu şablon başka bir fakülteye ait; yalnız okunabilir.</p> : null}
        {template && !readOnly ? <p className="mt-3 text-sm text-slate-500">Bu değişiklik yeni sürüm olarak kaydedilir; mevcut sınavlar eski sürümle kalır.</p> : null}
        {!readOnly && errors.length > 0 ? (
          <ul className="mt-3 grid gap-1 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700" role="alert">
            {errors.map(message => <li key={message}>{message}</li>)}
          </ul>
        ) : null}
        {mutationError ? <ErrorText error={mutationError} /> : null}
      </Card>

      <Card className="p-5">
        <h3 className="text-center text-lg font-semibold text-ink">Canlı önizleme</h3>
        <p className="mt-1 text-center text-sm text-slate-500">
          Ayarları değiştirdikçe satırın hangi kısmının hangi alana düştüğü anında görünür · {preview.totalLength} karakter, {preview.answerCount} cevap
        </p>
        <LayoutRuler preview={preview} />
        <div className="mx-auto mt-4 max-w-2xl">
          <Input label="Optik okuyucudan bir satır yapıştır" value={line} onChange={event => setLine(event.target.value)} spellCheck={false} />
          <p className="mt-1 text-xs text-slate-500">Satır kısaysa eksik kısım boş gösterilir.</p>
        </div>
      </Card>

      <Card className="p-5">
        <fieldset disabled={readOnly} className="min-w-0">
        <h3 className="text-lg font-semibold text-ink">Alanlar</h3>
        <p className="mt-1 text-sm text-slate-500">Sütun numaraları 1&apos;den başlar; başlangıç ve bitiş dahildir. Tek sütunlu alanlarda bitişi boş bırakın.</p>
        <div className="mt-4 grid gap-4 md:grid-cols-2">
          {FIELD_DEFINITIONS.map((definition, index) => (
            <div key={definition.key} className="rounded-xl border border-slate-200 bg-slate-50 p-4">
              <div className="flex items-center gap-3">
                <span className={`grid h-8 w-8 place-items-center rounded-lg text-sm font-bold ${definition.band}`}>{index + 1}</span>
                <div>
                  <p className="font-semibold text-ink">{definition.label}</p>
                  <p className="text-xs text-slate-500">{definition.hint}{definition.required ? '' : ' (isteğe bağlı)'}</p>
                </div>
              </div>
              <div className="mt-3 grid grid-cols-2 gap-3">
                <Input label="Başlangıç" type="number" min={1} inputMode="numeric" value={draft[definition.key].start} onChange={event => changeField(definition.key, 'start', event.target.value)} />
                <Input label="Bitiş" type="number" min={1} inputMode="numeric" placeholder="tek sütun" value={draft[definition.key].end} onChange={event => changeField(definition.key, 'end', event.target.value)} />
              </div>
              <p className="mt-3 rounded-md bg-white px-3 py-2 font-mono text-sm text-slate-700" aria-label={`${definition.label} okunan değer`}>{preview.values[definition.key] || ' '}</p>
            </div>
          ))}
        </div>
        <div className="mt-5 grid gap-4 sm:grid-cols-3">
          <Input label="Boş işaret karakteri" value={blankMarkChar} maxLength={1} onChange={event => setBlankMarkChar(event.target.value)} />
          <Input label="Çift işaret karakteri" value={doubleMarkChar} maxLength={1} onChange={event => setDoubleMarkChar(event.target.value)} />
          <Select label="Dosya kodlaması" value={encodingMode} onChange={event => setEncodingMode(event.target.value as OpticalEncodingMode)}>
            {ENCODING_OPTIONS.map(option => <option key={option.value} value={option.value}>{option.label}</option>)}
          </Select>
        </div>
        <p className="mt-2 text-xs text-slate-500">Boş işaret varsayılanı boşluk, çift işaret varsayılanı * karakteridir. Otomatik kodlama önce UTF-8, olmazsa Windows-1254 dener.</p>
        </fieldset>
      </Card>
      {copying && template ? (
        <CopyTemplateDialog
          template={template}
          faculties={faculties}
          onCopied={id => { setCopying(false); onSaved(id); }}
          onClose={() => setCopying(false)}
        />
      ) : null}
    </div>
  );
}

function LayoutRuler({ preview }: { preview: ReturnType<typeof buildPreview> }) {
  if (preview.totalLength === 0) return <p className="mt-4 text-center text-sm text-slate-500">Önizleme için alan aralıklarını girin.</p>;
  return (
    <div className="mt-4 overflow-x-auto pb-2">
      <div className="mx-auto flex w-max" data-testid="layout-preview">
        {preview.cells.map(cell => {
          const definition = FIELD_DEFINITIONS.find(item => item.key === cell.field);
          const tick = cell.position === 1 || cell.position % 10 === 0;
          return (
            <div key={cell.position} className="flex w-5 flex-col items-center" title={definition ? `${definition.label} · sütun ${cell.position}` : `Sütun ${cell.position}`}>
              <span className="h-4 text-[9px] leading-4 text-slate-400">{tick ? cell.position : ''}</span>
              <span className={`grid h-7 w-5 place-items-center font-mono text-sm ${definition ? definition.color : 'bg-slate-50'}`}>{cell.char === '' ? ' ' : cell.char === ' ' ? ' ' : cell.char}</span>
            </div>
          );
        })}
      </div>
      <div className="mt-3 flex flex-wrap justify-center gap-2 text-xs text-slate-600">
        {FIELD_DEFINITIONS.map(definition => (
          <span key={definition.key} className="inline-flex items-center gap-1.5"><span className={`h-3 w-3 rounded-sm ${definition.band.split(' ')[0]}`} />{definition.label}</span>
        ))}
      </div>
    </div>
  );
}

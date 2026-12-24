import { type DragEvent, type FormEvent, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { FileUp, Image as ImageIcon, ShieldAlert, Trash2, UploadCloud } from 'lucide-react';
import {
  CASE_CATEGORIES,
  CASE_STAGES,
  type CaseCategory,
  type CaseStage,
  createCase,
  formatFileSize,
  uploadEvidence,
} from '../api/cases';
import { useAuth } from '../auth/AuthContext';
import { useI18n } from '../i18n/I18nContext';

export function NewCasePage() {
  const { isEditor } = useAuth();
  const { t } = useI18n();
  const navigate = useNavigate();

  const [employeeName, setEmployeeName] = useState('');
  const [employeeCode, setEmployeeCode] = useState('');
  const [tenureYears, setTenureYears] = useState('1');
  const [department, setDepartment] = useState('');
  const [category, setCategory] = useState<CaseCategory>('MutualSeparation');
  const [stage, setStage] = useState<CaseStage>('Intake');
  const [keyDeadline, setKeyDeadline] = useState('');
  const [summary, setSummary] = useState('');

  const [generalFiles, setGeneralFiles] = useState<File[]>([]);
  const [chatFiles, setChatFiles] = useState<File[]>([]);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const generalInputRef = useRef<HTMLInputElement>(null);
  const chatInputRef = useRef<HTMLInputElement>(null);

  if (!isEditor) {
    return (
      <div className="max-w-3xl">
        <div className="rounded-2xl border border-amber-200 bg-amber-50 p-6 flex items-start gap-3">
          <ShieldAlert className="h-5 w-5 text-amber-600 shrink-0 mt-0.5" />
          <div>
            <h1 className="text-base font-semibold text-amber-900">{t.intake.title}</h1>
            <p className="mt-1 text-sm text-amber-800">{t.placeholders.viewerRestricted}</p>
          </div>
        </div>
      </div>
    );
  }

  function handleDrop(e: DragEvent<HTMLDivElement>, target: 'general' | 'chat') {
    e.preventDefault();
    const dropped = Array.from(e.dataTransfer.files);
    if (dropped.length === 0) return;
    if (target === 'general') {
      setGeneralFiles((prev) => [...prev, ...dropped]);
    } else {
      setChatFiles((prev) => [...prev, ...dropped]);
    }
  }

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    setError(null);

    if (!employeeName.trim()) {
      setError(t.intake.validationNameRequired);
      return;
    }

    const parsedTenure = Number(tenureYears);
    if (Number.isNaN(parsedTenure) || parsedTenure < 0) {
      setError(t.intake.validationTenureInvalid);
      return;
    }

    setSubmitting(true);
    try {
      const created = await createCase({
        employeeName: employeeName.trim(),
        employeeCode: employeeCode.trim(),
        tenureYears: parsedTenure,
        department: department.trim(),
        category,
        stage,
        keyDeadline: keyDeadline.trim() ? keyDeadline.trim() : null,
        summary: summary.trim(),
      });

      if (generalFiles.length > 0) {
        await uploadEvidence(created.id, generalFiles, false);
      }

      if (chatFiles.length > 0) {
        await uploadEvidence(created.id, chatFiles, true);
      }

      navigate(`/cases/${created.id}`);
    } catch (err) {
      setError(err instanceof Error ? err.message : t.intake.submitFailed);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <div className="max-w-4xl space-y-6">
      <div>
        <h1 className="text-2xl font-semibold text-slate-900">{t.intake.title}</h1>
        <p className="mt-1 text-sm text-slate-500">{t.intake.subtitle}</p>
      </div>

      {error && (
        <div
          role="alert"
          className="rounded-xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700"
        >
          {error}
        </div>
      )}

      <form onSubmit={handleSubmit} className="space-y-6">
        <section className="rounded-2xl border border-slate-200 bg-white p-6 shadow-xs space-y-5">
          <h2 className="text-base font-semibold text-slate-900">{t.intake.sectionBasic}</h2>

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <div>
              <label
                htmlFor="intake-employee-name"
                className="block text-sm font-medium text-slate-700"
              >
                {t.intake.employeeName} <span className="text-red-500">*</span>
              </label>
              <input
                id="intake-employee-name"
                type="text"
                required
                value={employeeName}
                onChange={(e) => setEmployeeName(e.target.value)}
                placeholder={t.intake.employeeNamePlaceholder}
                className="mt-1.5 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-slate-900 focus:outline-none"
              />
            </div>

            <div>
              <label
                htmlFor="intake-employee-code"
                className="block text-sm font-medium text-slate-700"
              >
                {t.intake.employeeCode}
              </label>
              <input
                id="intake-employee-code"
                type="text"
                value={employeeCode}
                onChange={(e) => setEmployeeCode(e.target.value)}
                placeholder={t.intake.employeeCodePlaceholder}
                className="mt-1.5 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-slate-900 focus:outline-none"
              />
            </div>

            <div>
              <label
                htmlFor="intake-department"
                className="block text-sm font-medium text-slate-700"
              >
                {t.intake.department}
              </label>
              <input
                id="intake-department"
                type="text"
                value={department}
                onChange={(e) => setDepartment(e.target.value)}
                placeholder={t.intake.departmentPlaceholder}
                className="mt-1.5 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-slate-900 focus:outline-none"
              />
            </div>

            <div>
              <label htmlFor="intake-tenure" className="block text-sm font-medium text-slate-700">
                {t.intake.tenureYears}
              </label>
              <input
                id="intake-tenure"
                type="number"
                step="0.1"
                min="0"
                value={tenureYears}
                onChange={(e) => setTenureYears(e.target.value)}
                className="mt-1.5 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-slate-900 focus:outline-none"
              />
            </div>

            <div>
              <label htmlFor="intake-category" className="block text-sm font-medium text-slate-700">
                {t.intake.category}
              </label>
              <select
                id="intake-category"
                value={category}
                onChange={(e) => setCategory(e.target.value as CaseCategory)}
                className="mt-1.5 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-slate-900 focus:outline-none"
              >
                {CASE_CATEGORIES.map((cat) => (
                  <option key={cat} value={cat}>
                    {t.categories[cat]}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="intake-stage" className="block text-sm font-medium text-slate-700">
                {t.intake.initialStage}
              </label>
              <select
                id="intake-stage"
                value={stage}
                onChange={(e) => setStage(e.target.value as CaseStage)}
                className="mt-1.5 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-slate-900 focus:outline-none"
              >
                {CASE_STAGES.map((st) => (
                  <option key={st} value={st}>
                    {t.stages[st]}
                  </option>
                ))}
              </select>
            </div>

            <div className="sm:col-span-2">
              <label htmlFor="intake-deadline" className="block text-sm font-medium text-slate-700">
                {t.intake.keyDeadline}
              </label>
              <input
                id="intake-deadline"
                type="date"
                value={keyDeadline}
                onChange={(e) => setKeyDeadline(e.target.value)}
                className="mt-1.5 block w-full sm:w-64 rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-slate-900 focus:outline-none"
              />
            </div>

            <div className="sm:col-span-2">
              <label htmlFor="intake-summary" className="block text-sm font-medium text-slate-700">
                {t.intake.summary}
              </label>
              <textarea
                id="intake-summary"
                rows={4}
                value={summary}
                onChange={(e) => setSummary(e.target.value)}
                placeholder={t.intake.summaryPlaceholder}
                className="mt-1.5 block w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900 focus:border-slate-900 focus:outline-none"
              />
            </div>
          </div>
        </section>

        <section className="rounded-2xl border border-slate-200 bg-white p-6 shadow-xs space-y-5">
          <h2 className="text-base font-semibold text-slate-900">{t.intake.sectionEvidence}</h2>

          <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
            {/* General Evidence Dropzone */}
            <div className="space-y-3">
              <div
                onDragOver={(e) => e.preventDefault()}
                onDrop={(e) => handleDrop(e, 'general')}
                onClick={() => generalInputRef.current?.click()}
                className="flex flex-col items-center justify-center rounded-xl border-2 border-dashed border-slate-300 bg-slate-50/70 p-6 text-center hover:border-slate-400 hover:bg-slate-50 cursor-pointer transition-colors"
              >
                <FileUp className="h-7 w-7 text-slate-400" />
                <p className="mt-2 text-sm font-medium text-slate-800">{t.intake.generalDropTitle}</p>
                <p className="mt-1 text-xs text-slate-500">{t.intake.generalDropHint}</p>
                <input
                  ref={generalInputRef}
                  data-testid="intake-general-files"
                  type="file"
                  multiple
                  accept=".pdf,.docx,.png,.jpg,.jpeg"
                  className="hidden"
                  onChange={(e) => {
                    const selected = Array.from(e.target.files ?? []);
                    if (selected.length > 0) setGeneralFiles((prev) => [...prev, ...selected]);
                    e.target.value = '';
                  }}
                />
              </div>

              {generalFiles.length > 0 && (
                <ul className="space-y-1.5">
                  {generalFiles.map((file, idx) => (
                    <li
                      key={`${file.name}-${idx}`}
                      className="flex items-center justify-between gap-2 rounded-lg border border-slate-200 bg-white px-3 py-2 text-xs"
                    >
                      <span className="truncate font-medium text-slate-700">
                        {file.name} ({formatFileSize(file.size)})
                      </span>
                      <button
                        type="button"
                        onClick={() => setGeneralFiles((prev) => prev.filter((_, i) => i !== idx))}
                        className="text-slate-400 hover:text-red-600 cursor-pointer"
                        aria-label={t.intake.removeQueued}
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </div>

            {/* Chat Screenshots Dropzone */}
            <div className="space-y-3">
              <div
                onDragOver={(e) => e.preventDefault()}
                onDrop={(e) => handleDrop(e, 'chat')}
                onClick={() => chatInputRef.current?.click()}
                className="flex flex-col items-center justify-center rounded-xl border-2 border-dashed border-emerald-300 bg-emerald-50/40 p-6 text-center hover:border-emerald-400 hover:bg-emerald-50/70 cursor-pointer transition-colors"
              >
                <ImageIcon className="h-7 w-7 text-emerald-600" />
                <p className="mt-2 text-sm font-medium text-slate-800">{t.intake.chatDropTitle}</p>
                <p className="mt-1 text-xs text-slate-500">{t.intake.chatDropHint}</p>
                <input
                  ref={chatInputRef}
                  data-testid="intake-chat-files"
                  type="file"
                  multiple
                  accept=".png,.jpg,.jpeg"
                  className="hidden"
                  onChange={(e) => {
                    const selected = Array.from(e.target.files ?? []);
                    if (selected.length > 0) setChatFiles((prev) => [...prev, ...selected]);
                    e.target.value = '';
                  }}
                />
              </div>

              {chatFiles.length > 0 && (
                <ul className="space-y-1.5">
                  {chatFiles.map((file, idx) => (
                    <li
                      key={`${file.name}-${idx}`}
                      className="flex items-center justify-between gap-2 rounded-lg border border-emerald-200 bg-emerald-50/30 px-3 py-2 text-xs"
                    >
                      <span className="truncate font-medium text-slate-700">
                        {file.name} ({formatFileSize(file.size)})
                      </span>
                      <button
                        type="button"
                        onClick={() => setChatFiles((prev) => prev.filter((_, i) => i !== idx))}
                        className="text-slate-400 hover:text-red-600 cursor-pointer"
                        aria-label={t.intake.removeQueued}
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          </div>
        </section>

        <div className="flex items-center justify-end">
          <button
            type="submit"
            disabled={submitting}
            className="inline-flex items-center gap-2 rounded-xl bg-slate-900 px-5 py-2.5 text-sm font-medium text-white shadow-xs hover:bg-slate-800 disabled:opacity-60 cursor-pointer"
          >
            <UploadCloud className="h-4 w-4" />
            <span>{submitting ? t.intake.submitting : t.intake.submit}</span>
          </button>
        </div>
      </form>
    </div>
  );
}

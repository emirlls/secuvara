import { useState } from 'react';
import { type IncidentList, type Severity, useApi } from '../api';
import { Load } from '../components/Feedback';
import { Field, Select } from '../components/Form';
import { IncidentTable } from '../components/IncidentTable';
import { useTexts } from '../i18n';

export function IncidentsPage() {
  const { t, language } = useTexts();
  // Other pages link to the incidents of one source, whatever became of them.
  const [linkedSource] = useState(() => new URLSearchParams(window.location.search).get('source') ?? '');
  const [open, setOpen] = useState(linkedSource === '');
  const [minimumSeverity, setMinimumSeverity] = useState<Severity>('low');
  const [typedSource, setTypedSource] = useState(linkedSource);
  const [source, setSource] = useState(linkedSource);
  const [page, setPage] = useState(1);
  const query = new URLSearchParams({ language, open: `${open}`, minimumSeverity, source, page: `${page}` });
  const incidents = useApi<IncidentList>(`/incidents?${query}`, 30);

  return (
    <>
      <h1>{t('incidents.title')}</h1>
      <form
        className="filters"
        onSubmit={(event) => {
          event.preventDefault();
          setSource(typedSource);
          setPage(1);
        }}
      >
        <label className="check">
          <input
            type="checkbox"
            checked={open}
            onChange={(event) => {
              setOpen(event.target.checked);
              setPage(1);
            }}
          />
          {t('incidents.openOnly')}
        </label>
        <Select
          label={t('incidents.minimumSeverity')}
          value={minimumSeverity}
          onChange={(event) => {
            setMinimumSeverity(event.target.value as Severity);
            setPage(1);
          }}
        >
          {(['low', 'medium', 'high', 'critical'] as const).map((severity) => (
            <option key={severity} value={severity}>
              {t(`severity.${severity}`)}
            </option>
          ))}
        </Select>
        <Field
          label={t('incidents.source')}
          type="search"
          value={typedSource}
          onChange={(event) => setTypedSource(event.target.value)}
        />
        <button type="submit">{t('incidents.apply')}</button>
      </form>
      <Load from={incidents}>
        {({ incidents: rows, total, pageSize }) => {
          const pages = Math.max(1, Math.ceil(total / pageSize));

          return rows.length === 0 && page === 1 ? (
            <p>{t('incidents.empty')}</p>
          ) : (
            <>
              <section>
                <IncidentTable incidents={rows} />
              </section>
              {(pages > 1 || page > 1) && (
                <div className="pages">
                  <button type="button" disabled={page <= 1} onClick={() => setPage(page - 1)}>
                    {t('incidents.previous')}
                  </button>
                  <span>{t('incidents.page', { page, pages })}</span>
                  <button type="button" disabled={page >= pages} onClick={() => setPage(page + 1)}>
                    {t('incidents.next')}
                  </button>
                </div>
              )}
            </>
          );
        }}
      </Load>
    </>
  );
}

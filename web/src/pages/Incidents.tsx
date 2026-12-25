import { useState } from 'react';
import { type IncidentList, type Severity, useApi } from '../api';
import { Load } from '../components/Feedback';
import { Field } from '../components/Form';
import { IncidentTable } from '../components/IncidentTable';
import { SeverityFilter } from '../components/SeverityFilter';
import { useTexts } from '../i18n';
import { useSession } from '../session';

const linked = (name: string) => new URLSearchParams(window.location.search).get(name) ?? '';

export function IncidentsPage() {
  const { t, language } = useTexts();
  const { can } = useSession();
  // Other pages link to the incidents of one source or technique, whatever became of them.
  const [linkedSource] = useState(() => linked('source'));
  const [linkedTechnique] = useState(() => linked('technique'));
  const [technique, setTechnique] = useState(linkedTechnique);
  const [open, setOpen] = useState(linkedSource === '' && linkedTechnique === '');
  const [mine, setMine] = useState(false);
  const [minimumSeverity, setMinimumSeverity] = useState<Severity>('low');
  const [typedSource, setTypedSource] = useState(linkedSource);
  const [source, setSource] = useState(linkedSource);
  const [page, setPage] = useState(1);
  const query = new URLSearchParams({ language, open: `${open}`, mine: `${mine}`, minimumSeverity, source, technique, page: `${page}` });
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
        {can('handleIncidents') && (
          <label className="check">
            <input
              type="checkbox"
              checked={mine}
              onChange={(event) => {
                setMine(event.target.checked);
                setPage(1);
              }}
            />
            {t('incidents.mineOnly')}
          </label>
        )}
        {linkedTechnique !== '' && (
          <label className="check">
            <input
              type="checkbox"
              checked={technique !== ''}
              onChange={(event) => {
                setTechnique(event.target.checked ? linkedTechnique : '');
                setPage(1);
              }}
            />
            {t('incidents.techniqueOnly', { technique: linkedTechnique })}
          </label>
        )}
        <SeverityFilter
          value={minimumSeverity}
          onChange={(chosen) => {
            setMinimumSeverity(chosen);
            setPage(1);
          }}
        />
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

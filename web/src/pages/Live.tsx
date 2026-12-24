import { useState } from 'react';
import { type RecentAlert, type Severity as Level, useApi } from '../api';
import { ErrorText, Load } from '../components/Feedback';
import { Field } from '../components/Form';
import { Severity } from '../components/Severity';
import { SeverityFilter } from '../components/SeverityFilter';
import { useTexts } from '../i18n';
import { Link } from '../router';

const refreshSeconds = 5;

/** The server returns no more than this. */
const limit = 100;

/** Returns the alerts that are not among the others. */
export function without(alerts: RecentAlert[], others: RecentAlert[]): RecentAlert[] {
  const known = new Set(others.map((alert) => alert.id));
  return alerts.filter((alert) => !known.has(alert.id));
}

/** Says that there may be more than the server returned. */
export function countOf(alerts: RecentAlert[]): string {
  return alerts.length < limit ? `${alerts.length}` : `${limit}+`;
}

export function LivePage() {
  const { t, language } = useTexts();
  const [minimumSeverity, setMinimumSeverity] = useState<Level>('low');
  const [typed, setTyped] = useState('');
  const [search, setSearch] = useState('');
  const query = new URLSearchParams({ minimumSeverity, search });
  const alerts = useApi<RecentAlert[]>(`/alerts?${query}&language=${language}`, refreshSeconds);

  return (
    <>
      <h1>{t('live.title')}</h1>
      <p>{t('live.intro', { seconds: refreshSeconds, limit })}</p>
      <form
        className="filters"
        onSubmit={(event) => {
          event.preventDefault();
          setSearch(typed);
        }}
      >
        <SeverityFilter value={minimumSeverity} onChange={setMinimumSeverity} />
        <Field label={t('live.search')} type="search" value={typed} onChange={(event) => setTyped(event.target.value)} />
        <button type="submit">{t('incidents.apply')}</button>
      </form>
      {/* Another filter starts again, because what is new depends on what was shown before. */}
      <Stream key={`${query}`} latest={alerts.data} error={alerts.error && <ErrorText error={alerts.error} />}>
        <Load from={alerts}>{() => null}</Load>
      </Stream>
    </>
  );
}

interface StreamProps {
  /** Undefined until something was loaded, and while the server does not answer. */
  latest?: RecentAlert[];
  error: React.ReactNode;
  /** Shown as long as there is nothing else. */
  children: React.ReactNode;
}

function Stream({ latest, error, children }: StreamProps) {
  const { t } = useTexts();
  const [first, setFirst] = useState(latest);
  const [last, setLast] = useState(latest);
  const [paused, setPaused] = useState<RecentAlert[]>();

  if (latest && latest !== last) {
    setLast(latest);
    setFirst(first ?? latest);
  }

  if (!first || !last) {
    return children;
  }

  const shown = paused ?? last;
  const fresh = without(shown, first);

  return (
    <>
      <div className="live">
        <button type="button" onClick={() => setPaused(paused ? undefined : last)}>
          {paused ? t('live.continue') : t('live.pause')}
        </button>
        <span role="status">
          {paused
            ? t('live.waiting', { count: countOf(without(last, paused)) })
            : fresh.length > 0 && t('live.new', { count: countOf(fresh) })}
        </span>
      </div>
      {error}
      {shown.length === 0 ? <p>{t('live.empty')}</p> : <AlertTable alerts={shown} fresh={new Set(fresh.map((alert) => alert.id))} />}
    </>
  );
}

function AlertTable({ alerts, fresh }: { alerts: RecentAlert[]; fresh: Set<string> }) {
  const { t, formatTime } = useTexts();

  return (
    <section>
      <table className="stacking">
        <thead>
          <tr>
            <th>{t('incidents.severity')}</th>
            <th>{t('live.finding')}</th>
            <th>{t('incident.source')}</th>
            <th>{t('incident.host')}</th>
            <th>{t('incidents.lastSeen')}</th>
          </tr>
        </thead>
        <tbody>
          {alerts.map((alert) => (
            <tr key={alert.id} className={fresh.has(alert.id) ? 'fresh' : undefined}>
              <td>
                <Severity level={alert.severity} />
              </td>
              <td>
                <Link href={`/incidents/${alert.incidentId}`}>{alert.title}</Link>
                {fresh.has(alert.id) && <span className="badge">{t('live.badge')}</span>}
                {alert.pentest !== null && (
                  <div className="muted">
                    {t('incident.pentest')}: {alert.pentest}
                  </div>
                )}
              </td>
              <td className="value source">{alert.sourceIp}</td>
              <td className="value">{alert.host}</td>
              <td>
                <time dateTime={alert.lastEventAt}>{formatTime(alert.lastEventAt)}</time>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}

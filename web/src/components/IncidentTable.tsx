import type { IncidentRow } from '../api';
import { useTexts } from '../i18n';
import { Link } from '../router';
import { Severity } from './Severity';

export function IncidentTable({ incidents }: { incidents: IncidentRow[] }) {
  const { t, formatTime } = useTexts();

  return (
    <table className="stacking">
      <thead>
        <tr>
          <th>{t('incidents.severity')}</th>
          <th>{t('incidents.incident')}</th>
          <th>{t('incident.source')}</th>
          <th>{t('incidents.status')}</th>
          <th>{t('incidents.lastSeen')}</th>
        </tr>
      </thead>
      <tbody>
        {incidents.map((incident) => (
          <tr key={incident.id}>
            <td>
              <Severity level={incident.severity} />
            </td>
            <td>
              <Link href={`/incidents/${incident.id}`}>{incident.title}</Link>
              {incident.pentest !== null && <div className="muted">{t('incident.pentest')}: {incident.pentest}</div>}
            </td>
            <td className="value source">{incident.sourceIp ?? incident.host}</td>
            <td>
              {t(`status.${incident.status}`)}
              {incident.assignee !== null && <div className="muted value">{incident.assignee}</div>}
            </td>
            <td>
              <time dateTime={incident.lastSeenAt}>{formatTime(incident.lastSeenAt)}</time>
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

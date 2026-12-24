import { type Coverage, type Overview, useApi } from '../api';
import { Load } from '../components/Feedback';
import { HourChart } from '../components/HourChart';
import { IncidentTable } from '../components/IncidentTable';
import { Severity } from '../components/Severity';
import { useTexts } from '../i18n';
import { Link } from '../router';
import { useSession } from '../session';

export function OverviewPage() {
  const { t, language } = useTexts();
  const { user } = useSession();
  const overview = useApi<Overview>(`/overview?language=${language}`, 30);

  return (
    <Load from={overview}>
      {({ open, failedLogins, latest, coverage, delayedMails }) => {
        const count = open.reduce((sum, group) => sum + group.count, 0);

        return (
          <>
            <header className="verdict">
              <h1>
                {t(count === 0 ? 'overview.none' : count === 1 ? 'overview.one' : 'overview.many', { count })}
              </h1>
              {count > 0 && (
                <ul className="verdict-counts">
                  {open
                    .filter((group) => group.count > 0)
                    .map((group) => (
                      <li key={group.severity}>
                        <Severity level={group.severity} /> {group.count}
                      </li>
                    ))}
                </ul>
              )}
              {canSeeEverything(coverage) ? (
                <p>{t('overview.watching')}</p>
              ) : (
                <p className="warning">
                  {t('overview.blind')} <Link href="/coverage">{t('overview.blindLink')}</Link>
                </p>
              )}
              {delayedMails > 0 && (
                <p className="warning">
                  {t('overview.mailDelayed', { count: delayedMails })}{' '}
                  {user.permissions.includes('manageSettings') && <Link href="/mail">{t('overview.mailLink')}</Link>}
                </p>
              )}
            </header>
            {latest.length > 0 && (
              <section>
                <h2>{t('overview.latest')}</h2>
                <IncidentTable incidents={latest} />
                <p>
                  <Link href="/incidents">{t('overview.all')}</Link>
                </p>
              </section>
            )}
            <section>
              <h2>{t('overview.failedLogins')}</h2>
              <HourChart hours={failedLogins} />
            </section>
          </>
        );
      }}
    </Load>
  );
}

function canSeeEverything({ machines }: Coverage) {
  return machines.every(
    ({ sensor, sources }) =>
      sensor === 'connected' && sources.length > 0 && sources.every((source) => source.state === 'working'),
  );
}

import { type Coverage, type Overview, useApi } from '../api';
import { ColumnChart } from '../components/ColumnChart';
import { Load } from '../components/Feedback';
import { IncidentTable } from '../components/IncidentTable';
import { Perimeter } from '../components/Perimeter';
import { Severity } from '../components/Severity';
import { Tile, Tiles } from '../components/Tiles';
import { canSeeEverything, expectedSources, isWatched } from '../coverage';
import { useTexts } from '../i18n';
import { Link } from '../router';
import { useSession } from '../session';

const maxMachines = 5;

export function OverviewPage() {
  const { language } = useTexts();
  const overview = useApi<Overview>(`/overview?language=${language}`, 30);

  return <Load from={overview}>{(data) => <Content overview={data} />}</Load>;
}

function Content({ overview }: { overview: Overview }) {
  const { t, formatHour } = useTexts();
  const { failedLogins, started, stages, latest, coverage } = overview;
  const total = failedLogins.reduce((sum, hour) => sum + hour.count, 0);
  const sources = coverage.machines.flatMap(expectedSources);
  const connected = coverage.machines.filter((machine) => machine.sensor === 'connected').length;
  const working = sources.filter((source) => source.state === 'working').length;
  const hasLost = connected < coverage.machines.length;

  return (
    <>
      <div className="lead">
        <Verdict overview={overview} />
        <Machines coverage={coverage} />
      </div>
      <Tiles>
        <Tile name={t('overview.started')} value={started} note={t('overview.lastDay')} />
        <Tile name={t('overview.count')} value={total} note={t('overview.lastDay')} />
        <Tile name={t('overview.connected')} value={`${connected} / ${coverage.machines.length}`} isAlarming={hasLost} />
        <Tile
          name={t('overview.sources')}
          value={sources.length === 0 ? '–' : `${working} / ${sources.length}`}
          note={hasLost ? t('overview.sourcesUnknown') : undefined}
          isAlarming={working < sources.length}
        />
      </Tiles>
      {latest.length > 0 && (
        <section>
          <h2>{t('overview.latest')}</h2>
          <IncidentTable incidents={latest} />
          <p>
            <Link href="/incidents">{t('overview.all')}</Link>
          </p>
        </section>
      )}
      <div className="columns">
        <section>
          <h2>{t('overview.perimeter')}</h2>
          <Perimeter stages={stages} />
        </section>
        <section>
          <h2>{t('overview.failedLogins')}</h2>
          {total === 0 ? (
            <p>{t('overview.failedLoginsNone')}</p>
          ) : (
            <ColumnChart
              unit={t('overview.hour')}
              series={[{ name: t('overview.count'), tone: 'outside' }]}
              columns={failedLogins.map(({ hour, count }) => ({ name: formatHour(hour), values: [count] }))}
              labelEvery={6}
            />
          )}
        </section>
      </div>
    </>
  );
}

/** The answer to "do I have to do something?". */
function Verdict({ overview: { open, coverage, delayedMails, failingWebhooks, failingThreatLists, newVersion } }: { overview: Overview }) {
  const { t } = useTexts();
  const { can } = useSession();
  const count = open.reduce((sum, group) => sum + group.count, 0);

  return (
    <header className="verdict">
      <h1>{t(count === 0 ? 'overview.none' : count === 1 ? 'overview.one' : 'overview.many', { count })}</h1>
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
          {can('manageSettings') && <Link href="/mail">{t('overview.mailLink')}</Link>}
        </p>
      )}
      {failingWebhooks > 0 && (
        <p className="warning">
          {t('overview.webhooksFailing', { count: failingWebhooks })}{' '}
          {can('manageSettings') && <Link href="/webhooks">{t('overview.mailLink')}</Link>}
        </p>
      )}
      {failingThreatLists > 0 && (
        <p className="warning">
          {t('overview.threatListsFailing', { count: failingThreatLists })}{' '}
          {can('manageSettings') && <Link href="/threat-lists">{t('overview.mailLink')}</Link>}
        </p>
      )}
      {newVersion && (
        <p>
          {t('overview.newVersion', { version: newVersion.version })}{' '}
          <a href={newVersion.page} target="_blank" rel="noreferrer">
            {t('overview.newVersionLink')}
          </a>
        </p>
      )}
    </header>
  );
}

function Machines({ coverage }: { coverage: Coverage }) {
  const { t } = useTexts();

  // Those with a problem come first, because the list is short.
  const machines = coverage.machines.toSorted((a, b) => Number(isWatched(a)) - Number(isWatched(b)));
  const hidden = machines.length - maxMachines;

  return (
    <section className="machines">
      <h2>{t('overview.machines')}</h2>
      <ul className="rows">
        {machines.slice(0, maxMachines).map((machine) => (
          <li key={machine.id}>
            <span className="value">{machine.name}</span>
            <span className={isWatched(machine) ? 'state good' : 'state warning'}>
              {t(
                machine.sensor !== 'connected'
                  ? 'machine.notConnected'
                  : isWatched(machine)
                    ? 'machine.watched'
                    : 'machine.partly',
              )}
            </span>
          </li>
        ))}
      </ul>
      {hidden > 0 && <p className="muted">{t('overview.moreMachines', { count: hidden })}</p>}
    </section>
  );
}

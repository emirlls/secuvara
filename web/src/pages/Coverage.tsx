import { type Coverage, type SelfTest, useApi } from '../api';
import { Load } from '../components/Feedback';
import { useTexts } from '../i18n';

// A machine without a web server has nothing to read for it, which is fine.
function stateClass(state: Coverage['sources'][number]['state']) {
  return state === 'working' ? 'good' : state === 'notConfigured' ? 'muted' : 'warning';
}

export function CoveragePage() {
  const { t, formatTime } = useTexts();
  const coverage = useApi<Coverage>('/coverage', 15);

  return (
    <>
      <h1>{t('coverage.title')}</h1>
      <p>{t('coverage.intro')}</p>
      <Load from={coverage}>
        {({ sensor, version, lastSeenAt, sources }) => (
          <>
            <section>
              <h2>{t('coverage.sensor')}</h2>
              <p className={sensor === 'connected' ? 'good' : 'warning'}>{t(`sensor.${sensor}`)}</p>
              {version && <p className="muted">{t('coverage.version', { version })}</p>}
              {lastSeenAt && <p className="muted">{t('coverage.lastSeen', { time: formatTime(lastSeenAt) })}</p>}
            </section>
            <section>
              <h2>{t('coverage.sources')}</h2>
              {sources.length === 0 ? (
                <p>{t('coverage.noSources')}</p>
              ) : (
                <ul className="rows">
                  {sources.map((source) => (
                    <li key={source.name}>
                      <span className="value">{source.name}</span>
                      <span className={stateClass(source.state)}>
                        {t(`source.${source.state}`)}
                      </span>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </>
        )}
      </Load>
      <SelfTestSection />
    </>
  );
}

const outcomeClass = { waiting: 'muted', noticed: 'good', missed: 'warning', nothingToTest: 'muted', failed: 'warning' };

function SelfTestSection() {
  const { t, formatTime } = useTexts();
  const selfTest = useApi<SelfTest>('/self-test', 15);

  return (
    <section>
      <h2>{t('selfTest.title')}</h2>
      <p>{t('selfTest.intro')}</p>
      <pre className="command">secuvara selftest</pre>
      <Load from={selfTest}>
        {({ test }) =>
          test === null ? (
            <p>{t('selfTest.never')}</p>
          ) : (
            <>
              <p className="muted">
                {t('selfTest.last', { time: formatTime(test.startedAt), name: test.startedBy })}
              </p>
              <ul className="rows">
                {test.checks.map((check) => (
                  <li key={check.kind}>
                    <span>{t(`selfTest.${check.kind}`)}</span>
                    <span className={outcomeClass[check.outcome]}>
                      {t(`selfTest.${check.outcome}`)}
                      {check.source && ` (${[check.source, ...check.ruleIds].join(', ')})`}
                    </span>
                  </li>
                ))}
              </ul>
            </>
          )
        }
      </Load>
    </section>
  );
}

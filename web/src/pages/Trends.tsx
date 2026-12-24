import { useState } from 'react';
import { type Trends, useApi } from '../api';
import { BarList } from '../components/BarList';
import { ColumnChart } from '../components/ColumnChart';
import { Load } from '../components/Feedback';
import { Perimeter } from '../components/Perimeter';
import { Tile, Tiles } from '../components/Tiles';
import { useTexts } from '../i18n';
import { Link } from '../router';

const periods = [7, 30, 90];
const maxLabels = 7;

export function TrendsPage() {
  const { t, language } = useTexts();
  const [days, setDays] = useState(30);
  const { timeZone } = Intl.DateTimeFormat().resolvedOptions();
  const trends = useApi<Trends>(`/trends?${new URLSearchParams({ days: `${days}`, timeZone, language })}`, 60);

  return (
    <>
      <header className="page-head">
        <div>
          <h1>{t('trends.title')}</h1>
          <p>{t('trends.intro')}</p>
        </div>
        <div className="switch" role="group" aria-label={t('trends.period')}>
          {periods.map((count) => (
            <button key={count} type="button" aria-pressed={count === days} onClick={() => setDays(count)}>
              {t('trends.days', { count })}
            </button>
          ))}
        </div>
      </header>
      <Load from={trends}>{(data) => <Content trends={data} />}</Load>
    </>
  );
}

function Content({ trends }: { trends: Trends }) {
  const { t, formatDay } = useTexts();
  const { days, incidents, previousIncidents, inside, falseAlarms, authorizedTests, sourceCount, stages } = trends;

  return (
    <>
      <Tiles>
        <Tile
          name={t('trends.incidents')}
          value={incidents}
          note={previousIncidents === null ? undefined : t('trends.previous', { count: previousIncidents })}
        />
        <Tile name={t('trends.inside')} value={inside} isAlarming={inside > 0} />
        <Tile name={t('trends.sources')} value={sourceCount} />
        <Tile
          name={t('trends.falseAlarms')}
          value={falseAlarms}
          note={authorizedTests > 0 ? t('trends.tests', { count: authorizedTests }) : undefined}
        />
      </Tiles>
      {incidents === 0 ? (
        <section>
          <p>{t('trends.none')}</p>
        </section>
      ) : (
        <>
          <section>
            <h2>{t('trends.byDay')}</h2>
            <ColumnChart
              unit={t('trends.day')}
              series={[
                { name: t('trends.seriesOutside'), tone: 'outside' },
                { name: t('trends.seriesInside'), tone: 'inside' },
              ]}
              columns={days.map((day) => ({ name: formatDay(day.date), values: [day.outside, day.inside] }))}
              labelEvery={Math.ceil(days.length / maxLabels)}
            />
          </section>
          <div className="columns">
            <section>
              <h2>{t('perimeter.title')}</h2>
              <Perimeter stages={stages} />
            </section>
            <section>
              <h2>{t('trends.rules')}</h2>
              <BarList items={trends.rules} />
            </section>
            {trends.sources.length > 0 && (
              <section>
                <h2>{t('trends.topSources')}</h2>
                <BarList
                  items={trends.sources}
                  render={(name) => <Link href={`/incidents?${new URLSearchParams({ source: name })}`}>{name}</Link>}
                />
              </section>
            )}
            <section>
              <h2>{t('trends.topHosts')}</h2>
              <BarList items={trends.hosts} />
            </section>
          </div>
        </>
      )}
    </>
  );
}

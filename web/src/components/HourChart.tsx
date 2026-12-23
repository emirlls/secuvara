import { useState } from 'react';
import { useTexts } from '../i18n';

interface HourChartProps {
  hours: { hour: string; count: number }[];
}

export function HourChart({ hours }: HourChartProps) {
  const { t, formatHour } = useTexts();
  const [active, setActive] = useState<number>();
  const total = hours.reduce((sum, hour) => sum + hour.count, 0);
  const peak = Math.max(...hours.map((hour) => hour.count));
  const shown = active === undefined ? undefined : hours[active];

  if (total === 0) {
    return <p>{t('overview.failedLoginsNone')}</p>;
  }

  return (
    <>
      <p>
        {shown
          ? `${formatHour(shown.hour)}: ${shown.count}`
          : t('overview.failedLoginsTotal', { count: total, peak })}
      </p>
      <div className="chart" aria-hidden="true" onPointerLeave={() => setActive(undefined)}>
        {hours.map((hour, index) => (
          <div key={hour.hour} className="chart-slot" onPointerEnter={() => setActive(index)}>
            <div className="chart-bar" style={{ height: `${(hour.count / peak) * 100}%` }} />
            {index % 6 === 0 && <span className="chart-label">{formatHour(hour.hour)}</span>}
          </div>
        ))}
      </div>
      <details>
        <summary>{t('overview.asTable')}</summary>
        <table className="narrow">
          <thead>
            <tr>
              <th>{t('overview.hour')}</th>
              <th>{t('overview.count')}</th>
            </tr>
          </thead>
          <tbody>
            {hours.map((hour) => (
              <tr key={hour.hour}>
                <td>{formatHour(hour.hour)}</td>
                <td>{hour.count}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </details>
    </>
  );
}

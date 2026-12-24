import { useTexts } from '../i18n';
import { axisOf, roundUp } from './scale';

export interface Series {
  name: string;
  tone: 'outside' | 'inside';
}

export interface Column {
  name: string;
  /** One number for each series. */
  values: number[];
}

interface ColumnChartProps {
  /** What the columns are, such as "Day". */
  unit: string;
  series: Series[];
  columns: Column[];
  /** Writes the name below every so many columns. */
  labelEvery: number;
}

/** Numbers over time. Screen readers get the table instead of the picture. */
export function ColumnChart({ unit, series, columns, labelEvery }: ColumnChartProps) {
  const { t } = useTexts();
  const top = roundUp(Math.max(...columns.map((column) => column.values.reduce((sum, value) => sum + value, 0))));

  return (
    <div className="chart">
      {series.length > 1 && (
        <ul className="legend">
          {series.map(({ name, tone }) => (
            <li key={name}>
              <span className={`swatch tone-${tone}`} /> {name}
            </li>
          ))}
        </ul>
      )}
      <div className="plot" aria-hidden="true">
        <div className="plot-axis">
          {axisOf(top).map((value) => (
            <span key={value} style={{ bottom: `${(value / top) * 100}%` }}>
              {value}
            </span>
          ))}
        </div>
        <div className="plot-area">
          {axisOf(top).map((value) => (
            <div key={value} className="plot-line" style={{ bottom: `${(value / top) * 100}%` }} />
          ))}
          {columns.map((column, index) => (
            <div key={index} className="plot-slot">
              <div className="plot-column">
                {column.values.map(
                  (value, i) =>
                    value > 0 && (
                      <div key={i} className={`plot-bar tone-${series[i]?.tone}`} style={{ height: `${(value / top) * 100}%` }} />
                    ),
                )}
              </div>
              {index % labelEvery === 0 && <span className="plot-label">{column.name}</span>}
              <div className={index < columns.length / 2 ? 'plot-tip' : 'plot-tip before'}>
                <strong>{column.name}</strong>
                {series.map(({ name, tone }, i) => (
                  <span key={name}>
                    <span className={`swatch tone-${tone}`} /> {name}: {column.values[i]}
                  </span>
                ))}
              </div>
            </div>
          ))}
        </div>
      </div>
      <details>
        <summary>{t('chart.asTable')}</summary>
        <table className="narrow">
          <thead>
            <tr>
              <th>{unit}</th>
              {series.map(({ name }) => (
                <th key={name}>{name}</th>
              ))}
            </tr>
          </thead>
          <tbody>
            {columns.map((column, index) => (
              <tr key={index}>
                <td>{column.name}</td>
                {column.values.map((value, i) => (
                  <td key={i}>{value}</td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </details>
    </div>
  );
}

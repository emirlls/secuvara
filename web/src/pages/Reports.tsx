import { useState } from 'react';
import { type DetailLevel, type ReportBlock, type ReportDocument, useApi } from '../api';
import { Load } from '../components/Feedback';
import { LanguageOptions, Select } from '../components/Form';
import { useTexts } from '../i18n';
import { useSession } from '../session';

const periods = [1, 7, 30, 90, 365];

export function ReportsPage() {
  const texts = useTexts();
  const { t } = texts;
  const { user } = useSession();
  const [days, setDays] = useState(7);
  const [language, setLanguage] = useState<string>(texts.language);
  const [detail, setDetail] = useState<DetailLevel>('technical');
  const query = `days=${days}&language=${language}&detail=${detail}`;
  const report = useApi<ReportDocument>(`/reports/preview?${query}`);

  return (
    <>
      <h1>{t('reports.title')}</h1>
      <p>{t('reports.intro')}</p>
      <div className="filters">
        <Select label={t('reports.period')} value={days} onChange={(event) => setDays(Number(event.target.value))}>
          {periods.map((count) => (
            <option key={count} value={count}>
              {count === 1 ? t('reports.day') : t('reports.days', { count })}
            </option>
          ))}
        </Select>
        <Select label={t('reports.language')} value={language} onChange={(event) => setLanguage(event.target.value)}>
          <LanguageOptions />
        </Select>
        <Select
          label={t('reports.detail')}
          value={detail}
          onChange={(event) => setDetail(event.target.value as DetailLevel)}
        >
          {(['technical', 'summary'] as const).map((level) => (
            <option key={level} value={level}>
              {t(`detail.${level}`)}
            </option>
          ))}
        </Select>
      </div>
      {user.permissions.includes('exportReports') && (
        <p className="pages">
          <a href={`/api/reports/file?${query}&format=html`} download>
            {t('reports.html')}
          </a>
          <a href={`/api/reports/file?${query}&format=csv`} download>
            {t('reports.csv')}
          </a>
        </p>
      )}
      <section>
        <h2>{t('reports.preview')}</h2>
        <Load from={report}>{(document) => <Report document={document} />}</Load>
      </section>
    </>
  );
}

export function Report({ document }: { document: ReportDocument }) {
  return (
    <article className="report" lang={document.language}>
      <h3>{document.title}</h3>
      {document.blocks.map((block, i) => (
        <Block key={i} block={block} />
      ))}
    </article>
  );
}

function Block({ block }: { block: ReportBlock }) {
  switch (block.type) {
    case 'heading':
      return <h4>{block.text}</h4>;
    case 'paragraph':
      return <p className={block.isWarning ? 'warning' : undefined}>{block.text}</p>;
    case 'bullets':
      return (
        <ul>
          {block.items.map((item) => (
            <li key={item}>{item}</li>
          ))}
        </ul>
      );
    case 'table':
      return (
        <table className="stacking">
          {block.headers.length > 0 && (
            <thead>
              <tr>
                {block.headers.map((header) => (
                  <th key={header}>{header}</th>
                ))}
              </tr>
            </thead>
          )}
          <tbody>
            {block.rows.map((row, i) => (
              <tr key={i}>
                {row.map((cell, column) => (
                  <td key={column} className="value" data-label={block.headers[column]}>
                    {cell}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      );
    case 'link':
      return (
        <p>
          <a href={block.address}>{block.text}</a>
        </p>
      );
  }
}

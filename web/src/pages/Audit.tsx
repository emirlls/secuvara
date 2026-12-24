import { useState } from 'react';
import { type AuditEntry, send, useApi } from '../api';
import { ErrorText, Load } from '../components/Feedback';
import { useAction } from '../components/Form';
import { isTextKey, useTexts } from '../i18n';

export function AuditPage() {
  const { t, formatTime } = useTexts();
  const newest = useApi<AuditEntry[]>('/audit');
  const [older, setOlder] = useState<AuditEntry[]>([]);
  const [isComplete, setComplete] = useState(false);
  const action = useAction();

  return (
    <>
      <h1>{t('audit.title')}</h1>
      <p>{t('audit.intro')}</p>
      <Load from={newest}>
        {(first) => {
          const entries = [...first, ...older];

          return (
            <>
              <section>
                <table className="stacking">
                  <thead>
                    <tr>
                      <th>{t('audit.time')}</th>
                      <th>{t('audit.actor')}</th>
                      <th>{t('audit.action')}</th>
                      <th>{t('audit.target')}</th>
                      <th>{t('audit.change')}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {entries.map((entry) => {
                      const key = `action.${entry.action}`;

                      return (
                        <tr key={entry.id}>
                          <td>{formatTime(entry.atUtc)}</td>
                          <td className="value">{entry.actor}</td>
                          <td>{isTextKey(key) ? t(key) : entry.action}</td>
                          <td className="value">{entry.target}</td>
                          <td>
                            {entry.before !== null && entry.after !== null
                              ? t('audit.fromTo', { before: entry.before, after: entry.after })
                              : entry.after}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </section>
              {action.error && <ErrorText error={action.error} />}
              {!isComplete && entries.length > 0 && (
                <button
                  type="button"
                  disabled={action.isBusy}
                  onClick={() =>
                    void action.run(async () => {
                      const next = await send<AuditEntry[]>('GET', `/audit?before=${entries.at(-1)?.id}`);
                      setOlder([...older, ...next]);
                      setComplete(next.length === 0);
                    })
                  }
                >
                  {t('audit.older')}
                </button>
              )}
            </>
          );
        }}
      </Load>
    </>
  );
}

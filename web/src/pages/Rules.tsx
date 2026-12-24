import { useState } from 'react';
import { type Rule, send, type Threshold, useApi } from '../api';
import { ErrorText, Load } from '../components/Feedback';
import { Field, Form, useAction } from '../components/Form';
import { Severity } from '../components/Severity';
import { useTexts } from '../i18n';
import { useSession } from '../session';
import { Exceptions } from './Exceptions';

export function RulesPage() {
  const { t, language } = useTexts();
  const { can } = useSession();
  const rules = useApi<Rule[]>(`/rules?language=${language}`);
  const action = useAction();

  return (
    <>
      <h1>{t('rules.title')}</h1>
      <p>{t('rules.intro')}</p>
      {action.error && <ErrorText error={action.error} />}
      <Load from={rules}>
        {(all) => (
          <>
            {can('manageExceptions') && <Exceptions rules={all} onChanged={rules.reload} />}
            <ul className="rows">
              {all.map((rule) => (
                <li key={rule.id}>
                  <div>
                    <h2>{rule.title}</h2>
                    <p>{rule.description}</p>
                    <p className="muted">{[rule.id, ...rule.mitreTechniques].join(', ')}</p>
                    {rule.exceptions > 0 && <p>{t('rules.exceptions', { count: rule.exceptions })}</p>}
                    {rule.threshold && rule.originalThreshold && (
                      <RuleThreshold
                        id={rule.id}
                        threshold={rule.threshold}
                        original={rule.originalThreshold}
                        onSaved={rules.reload}
                      />
                    )}
                  </div>
                  <Severity level={rule.severity} />
                  <label className="check">
                    <input
                      type="checkbox"
                      aria-label={t('rules.toggle', { id: rule.id })}
                      checked={rule.isEnabled}
                      disabled={!can('manageSettings') || action.isBusy}
                      onChange={() =>
                        void action.run(async () => {
                          await send('PUT', `/rules/${rule.id}`, { isEnabled: !rule.isEnabled });
                          await rules.reload();
                        })
                      }
                    />
                    {t(rule.isEnabled ? 'app.on' : 'app.off')}
                  </label>
                </li>
              ))}
            </ul>
          </>
        )}
      </Load>
    </>
  );
}

interface RuleThresholdProps {
  id: string;
  threshold: Threshold;
  original: Threshold;
  onSaved: () => Promise<void>;
}

function RuleThreshold({ id, threshold, original, onSaved }: RuleThresholdProps) {
  const { t } = useTexts();
  const { can } = useSession();
  const action = useAction();
  const [count, setCount] = useState(`${threshold.count}`);
  const [minutes, setMinutes] = useState(`${threshold.minutes}`);
  const isChanged = threshold.count !== original.count || threshold.minutes !== original.minutes;

  return (
    <>
      <p>
        {t('rules.threshold', { ...threshold })}
        {isChanged && ` ${t('rules.originalThreshold', { ...original })}`}
      </p>
      {can('manageSettings') && (
        <details>
          <summary aria-label={`${t('rules.changeThreshold')}: ${id}`}>{t('rules.changeThreshold')}</summary>
          <Form
            action={action}
            submit={t('app.save')}
            done={t('app.saved')}
            onSubmit={() =>
              void action.run(async () => {
                await send('PUT', `/rules/${id}/threshold`, { count: Number(count), minutes: Number(minutes) });
                await onSaved();
              })
            }
          >
            <Field
              label={t('rules.count')}
              hint={t('rules.countHint')}
              type="number"
              min={2}
              max={200}
              required
              value={count}
              onChange={(event) => setCount(event.target.value)}
            />
            <Field
              label={t('rules.minutes')}
              hint={t('rules.minutesHint')}
              type="number"
              min={1}
              max={60}
              required
              value={minutes}
              onChange={(event) => setMinutes(event.target.value)}
            />
          </Form>
          {isChanged && (
            <button
              type="button"
              disabled={action.isBusy}
              onClick={() =>
                void action.run(async () => {
                  await send('DELETE', `/rules/${id}/threshold`);
                  setCount(`${original.count}`);
                  setMinutes(`${original.minutes}`);
                  await onSaved();
                })
              }
            >
              {t('rules.resetThreshold')}
            </button>
          )}
        </details>
      )}
    </>
  );
}

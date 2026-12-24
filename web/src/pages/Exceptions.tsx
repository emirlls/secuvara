import { useState } from 'react';
import { type Rule, type RuleException, send, useApi } from '../api';
import { ErrorText, Load } from '../components/Feedback';
import { Field, Form, Select, TextArea, useAction } from '../components/Form';
import { fromLocalInput, toLocalInput } from '../components/time';
import { useTexts } from '../i18n';

const defaultDays = 90;

interface ExceptionsProps {
  rules: Rule[];
  onChanged: () => Promise<void>;
}

/** What the rules leave out, and a form that a finding can fill in beforehand. */
export function Exceptions({ rules, onChanged }: ExceptionsProps) {
  const { t, formatTime } = useTexts();
  const exceptions = useApi<RuleException[]>('/rules/exceptions');
  const action = useAction();
  const [linked] = useState(() => new URLSearchParams(window.location.search));

  async function reload() {
    await Promise.all([exceptions.reload(), onChanged()]);
  }

  return (
    <section>
      <h2>{t('exceptions.title')}</h2>
      <p>{t('exceptions.intro')}</p>
      {action.error && <ErrorText error={action.error} />}
      <Load from={exceptions}>
        {(list) =>
          list.length === 0 ? (
            <p className="muted">{t('exceptions.none')}</p>
          ) : (
            <table className="stacking">
              <thead>
                <tr>
                  <th>{t('exceptions.rule')}</th>
                  <th>{t('exceptions.what')}</th>
                  <th>{t('exceptions.reason')}</th>
                  <th>{t('exceptions.end')}</th>
                  <th>{t('exceptions.action')}</th>
                </tr>
              </thead>
              <tbody>
                {list.map((exception) => (
                  <tr key={exception.id}>
                    <td title={rules.find((rule) => rule.id === exception.ruleId)?.title}>{exception.ruleId}</td>
                    <td className="value" data-label={t('exceptions.what')}>
                      {[exception.source, exception.user, exception.target].filter(Boolean).join(' + ')}
                    </td>
                    <td className="value" data-label={t('exceptions.reason')}>
                      {exception.reason} <span className="muted">({exception.createdBy})</span>
                    </td>
                    <td data-label={t('exceptions.end')}>
                      {!exception.isActive ? (
                        <span className="warning">{t('exceptions.expired')}</span>
                      ) : exception.expiresAt ? (
                        formatTime(exception.expiresAt)
                      ) : (
                        t('exceptions.endless')
                      )}
                    </td>
                    <td>
                      <button
                        type="button"
                        disabled={action.isBusy}
                        aria-label={`${t('exceptions.remove')}: ${exception.ruleId} #${exception.id}`}
                        onClick={() =>
                          void action.run(async () => {
                            await send('DELETE', `/rules/exceptions/${exception.id}`);
                            await reload();
                          })
                        }
                      >
                        {t('exceptions.remove')}
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )
        }
      </Load>
      <details open={linked.has('rule')}>
        <summary>{t('exceptions.add')}</summary>
        <ExceptionForm rules={rules} linked={linked} onSaved={reload} />
      </details>
    </section>
  );
}

function ExceptionForm({ rules, linked, onSaved }: { rules: Rule[]; linked: URLSearchParams; onSaved: () => Promise<void> }) {
  const { t } = useTexts();
  const action = useAction();
  const [ruleId, setRuleId] = useState(linked.get('rule') ?? rules[0]?.id ?? '');
  const [source, setSource] = useState(linked.get('source') ?? '');
  const [user, setUser] = useState(linked.get('user') ?? '');
  const [target, setTarget] = useState('');
  const [reason, setReason] = useState('');
  const [expiresAt, setExpiresAt] = useState(() =>
    toLocalInput(new Date(Date.now() + defaultDays * 24 * 3600_000).toISOString()),
  );

  return (
    <Form
      action={action}
      submit={t('exceptions.save')}
      done={t('exceptions.saved')}
      onSubmit={() =>
        void action.run(async () => {
          await send('POST', '/rules/exceptions', {
            ruleId,
            source: source || null,
            user: user || null,
            target: target || null,
            reason,
            expiresAt: expiresAt ? fromLocalInput(expiresAt) : null,
          });
          setSource('');
          setUser('');
          setTarget('');
          setReason('');
          await onSaved();
        })
      }
    >
      <p className="muted">{t('exceptions.help')}</p>
      <Select label={t('exceptions.rule')} value={ruleId} onChange={(event) => setRuleId(event.target.value)}>
        {rules.map((rule) => (
          <option key={rule.id} value={rule.id}>
            {rule.id}: {rule.title}
          </option>
        ))}
      </Select>
      <Field
        label={t('exceptions.source')}
        hint={t('exceptions.sourceHint')}
        spellCheck={false}
        value={source}
        onChange={(event) => setSource(event.target.value)}
      />
      <Field
        label={t('exceptions.user')}
        hint={t('exceptions.userHint')}
        spellCheck={false}
        maxLength={500}
        value={user}
        onChange={(event) => setUser(event.target.value)}
      />
      <Field
        label={t('exceptions.target')}
        hint={t('exceptions.targetHint')}
        spellCheck={false}
        maxLength={500}
        value={target}
        onChange={(event) => setTarget(event.target.value)}
      />
      <TextArea
        label={t('exceptions.reason')}
        hint={t('exceptions.reasonHint')}
        required
        rows={2}
        maxLength={500}
        value={reason}
        onChange={(event) => setReason(event.target.value)}
      />
      <Field
        label={t('exceptions.end')}
        hint={t('exceptions.endHint')}
        type="datetime-local"
        value={expiresAt}
        onChange={(event) => setExpiresAt(event.target.value)}
      />
    </Form>
  );
}

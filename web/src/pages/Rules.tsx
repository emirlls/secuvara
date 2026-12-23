import { type Rule, send, useApi } from '../api';
import { ErrorText, Load } from '../components/Feedback';
import { useAction } from '../components/Form';
import { Severity } from '../components/Severity';
import { useTexts } from '../i18n';
import { useSession } from '../session';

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
          <ul className="rows">
            {all.map((rule) => (
              <li key={rule.id}>
                <div>
                  <h2>{rule.title}</h2>
                  <p>{rule.description}</p>
                  <p className="muted">{[rule.id, ...rule.mitreTechniques].join(', ')}</p>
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
        )}
      </Load>
    </>
  );
}

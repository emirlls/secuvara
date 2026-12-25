import { useState } from 'react';
import { type AttackMap, type Technique, useApi } from '../api';
import { Load } from '../components/Feedback';
import { PeriodSwitch } from '../components/PeriodSwitch';
import { useTexts } from '../i18n';
import { Link } from '../router';

export function AttackMapPage() {
  const { t, language } = useTexts();
  const [days, setDays] = useState(30);
  const map = useApi<AttackMap>(`/attack-map?${new URLSearchParams({ days: `${days}`, language })}`, 60);

  return (
    <>
      <header className="page-head">
        <div>
          <h1>{t('attackMap.title')}</h1>
          <p>{t('attackMap.intro')}</p>
        </div>
        <PeriodSwitch days={days} onChange={setDays} />
      </header>
      <Load from={map}>{(data) => <Tactics map={data} />}</Load>
    </>
  );
}

export function Tactics({ map }: { map: AttackMap }) {
  const { t } = useTexts();
  const covered = map.tactics.filter(({ techniques }) => techniques.length > 0);
  const missing = map.tactics.filter(({ techniques }) => techniques.length === 0);

  return (
    <>
      <div className="tactics">
        {covered.map(({ tactic, techniques }) => (
          <section key={tactic}>
            <h2>{t(`tactic.${tactic}`)}</h2>
            <ul className="techniques">
              {techniques.map((technique) => (
                <TechniqueItem key={technique.id} technique={technique} />
              ))}
            </ul>
          </section>
        ))}
      </div>
      <section>
        <h2>{t('attackMap.missing')}</h2>
        <p>{missing.map(({ tactic }) => t(`tactic.${tactic}`)).join(', ')}</p>
        <p className="muted">{t('attackMap.limits')}</p>
      </section>
      <p className="muted">{t('attackMap.source', { version: map.version })}</p>
    </>
  );
}

/** Which of the rules that look for a technique are on. */
export function stateOf({ rules }: Technique) {
  const count = rules.filter((rule) => rule.isEnabled).length;
  return count === rules.length ? 'on' : count === 0 ? 'off' : 'partly';
}

function TechniqueItem({ technique }: { technique: Technique }) {
  const { t } = useTexts();
  const { id, name, rules, incidents } = technique;
  const state = stateOf(technique);

  return (
    <li className={incidents > 0 ? 'seen' : undefined}>
      <h3 lang="en">{name}</h3>
      <p className="muted">
        <a href={`https://attack.mitre.org/techniques/${id.replace('.', '/')}/`} target="_blank" rel="noreferrer">
          {id}
        </a>
      </p>
      <ul className="technique-rules">
        {rules.map((rule) => (
          <li key={rule.id}>
            {rule.title} <span className="muted">({rule.id})</span>
            {state === 'partly' && !rule.isEnabled && <span className="warning"> {t('app.off')}</span>}
          </li>
        ))}
      </ul>
      <p className={state === 'on' ? 'good' : 'warning'}>{t(`attackMap.${state}`)}</p>
      {incidents > 0 && (
        <p>
          <Link href={`/incidents?${new URLSearchParams({ technique: id })}`} aria-label={`${t('attackMap.incidents', { count: incidents })}: ${name}`}>
            {t('attackMap.incidents', { count: incidents })}
          </Link>
        </p>
      )}
    </li>
  );
}

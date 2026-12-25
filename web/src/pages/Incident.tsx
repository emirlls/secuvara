import { useState } from 'react';
import { type Activity, type Alert, type Blocks, type IncidentDetails, type Status, send, useApi } from '../api';
import { BlockForm, canBlock, EnableHelp, InForce, Unblock } from '../components/Blocking';
import { ErrorText, Load } from '../components/Feedback';
import { Form, Select, useAction } from '../components/Form';
import { IncidentTable } from '../components/IncidentTable';
import { isInside } from '../components/Perimeter';
import { Severity } from '../components/Severity';
import { useTexts } from '../i18n';
import { Link, navigate } from '../router';
import { useSession } from '../session';

const statuses: Status[] = ['new', 'investigating', 'resolved', 'falsePositive'];

export function IncidentPage({ id }: { id: string }) {
  const { t, language, formatTime } = useTexts();
  const { can } = useSession();
  const details = useApi<IncidentDetails>(`/incidents/${id}?language=${language}`, 30);

  return (
    <>
      <p>
        <Link href="/incidents">{t('incident.back')}</Link>
      </p>
      <Load from={details}>
        {({ incident, threatLists, alerts, activities, related }) => (
          <>
            <h1>{incident.title}</h1>
            {incident.pentest !== null && <p>{t('incident.pentestHelp', { name: incident.pentest })}</p>}
            <dl className="facts">
              <Fact name={t('incidents.severity')}>
                <Severity level={incident.severity} />
              </Fact>
              <Fact name={t('incidents.status')}>{t(`status.${incident.status}`)}</Fact>
              <Fact name={t('incident.assignee')}>{incident.assignee ?? t('incident.nobody')}</Fact>
              <Fact name={t('incident.source')}>
                {incident.sourceIp ?? t('incident.noSource')}
                {threatLists.length > 0 && (
                  <div className="warning">{t('incident.threatLists', { names: threatLists.join(', ') })}</div>
                )}
              </Fact>
              <Fact name={t('incident.host')}>{incident.host}</Fact>
              <Fact name={t('incident.stage')}>{t(`stage.${incident.stage}`)}</Fact>
              <Fact name={t('incident.outcome')}>{t(`outcome.${incident.outcome}`)}</Fact>
              <Fact name={t('incident.firstSeen')}>{formatTime(incident.firstSeenAt)}</Fact>
              <Fact name={t('incidents.lastSeen')}>{formatTime(incident.lastSeenAt)}</Fact>
            </dl>
            <div className="with-aside">
              <div>
                {alerts.length > 1 && (
                  <section>
                    <h2>{t('incident.story')}</h2>
                    <Story alerts={alerts} />
                  </section>
                )}
                <section>
                  <h2>{t('incident.findings')}</h2>
                  {alerts.map((alert) => (
                    <Finding key={alert.id} alert={alert}>
                      {alerts.length > 1 && can('handleIncidents') && <Separate id={incident.id} alert={alert} />}
                      {can('manageExceptions') && (
                        <p>
                          <Link
                            href={exceptionLink(alert, incident.sourceIp)}
                            aria-label={`${t('incident.except')}: ${alert.title}`}
                          >
                            {t('incident.except')}
                          </Link>
                        </p>
                      )}
                    </Finding>
                  ))}
                </section>
                {related.length > 0 && (
                  <section>
                    <h2>{t('incident.related')}</h2>
                    <p>{t('incident.relatedHelp')}</p>
                    <IncidentTable incidents={related} />
                  </section>
                )}
              </div>
              <section className="aside">
                <h2>{t('incident.handling')}</h2>
                <Activities activities={activities} />
                {can('handleIncidents') && (
                  <Decision
                    key={`${incident.status} ${incident.assignee}`}
                    id={incident.id}
                    current={incident.status}
                    assignee={incident.assignee ?? ''}
                    onSaved={details.reload}
                  />
                )}
                {incident.sourceIp !== null && <SourceBlock id={incident.id} address={incident.sourceIp} />}
              </section>
            </div>
          </>
        )}
      </Load>
    </>
  );
}

/** Fills in the form for an exception with what the finding is about. */
export function exceptionLink(alert: Alert, sourceIp: string | null): string {
  const user = alert.evidence?.[0]?.user;
  const about: Record<string, string> = sourceIp ? { source: sourceIp } : user ? { user } : {};
  return `/rules?${new URLSearchParams({ rule: alert.ruleId, ...about })}`;
}

/** Whether the source of the incident is blocked, and what can be done about it. */
function SourceBlock({ id, address }: { id: number; address: string }) {
  const { t, formatTime } = useTexts();
  const { can } = useSession();
  const blocks = useApi<Blocks>('/blocks', 5);
  const block = blocks.data?.blocks.find((candidate) => candidate.address === address);

  return (
    <>
      <h2>{t('blocks.source')}</h2>
      <Load from={blocks}>
        {(data) =>
          block ? (
            <>
              <p>
                {t('blocks.blockedUntil', { address, name: block.createdBy, time: formatTime(block.expiresAt) })}{' '}
                {t('blocks.inForce')}: <InForce block={block} blocks={data} />
              </p>
              <Unblock address={address} onChanged={blocks.reload} />
            </>
          ) : !canBlock(data) ? (
            <EnableHelp />
          ) : can('blockAddresses') ? (
            <BlockForm address={address} incidentId={id} onChanged={blocks.reload} />
          ) : (
            <p className="muted">{t('blocks.notBlocked')}</p>
          )
        }
      </Load>
    </>
  );
}

function Fact({ name, children }: { name: string; children: React.ReactNode }) {
  return (
    <div>
      <dt>{name}</dt>
      <dd>{children}</dd>
    </div>
  );
}

/** The findings in the order in which they happened, each as one step. */
function Story({ alerts }: { alerts: Alert[] }) {
  const { t, formatTime } = useTexts();
  const hasSeveral = new Set(alerts.map((alert) => alert.host)).size > 1;

  return (
    <ol className="story">
      {alerts.map((alert) => (
        <li key={alert.id} className={isInside(alert.stage) ? 'inside' : undefined}>
          <strong>{t(`stage.${alert.stage}`)}</strong>
          <a href={`#${alert.id}`}>{alert.title}</a>
          <span className="muted">
            <time dateTime={alert.firstEventAt}>{formatTime(alert.firstEventAt)}</time>
            {hasSeveral && <span className="value">{alert.host}</span>}
          </span>
        </li>
      ))}
    </ol>
  );
}

function Separate({ id, alert }: { id: number; alert: Alert }) {
  const { t } = useTexts();
  const action = useAction();

  return (
    <div>
      <button
        type="button"
        disabled={action.isBusy}
        aria-label={`${t('incident.separate')}: ${alert.title}`}
        title={t('incident.separateHelp')}
        onClick={() =>
          void action.run(async () => {
            const separated = await send<{ id: number }>('POST', `/incidents/${id}/alerts/${alert.id}/separate`);
            navigate(`/incidents/${separated.id}`);
          })
        }
      >
        {t('incident.separate')}
      </button>
      {action.error && <ErrorText error={action.error} />}
    </div>
  );
}

export function Finding({ alert, children }: { alert: Alert; children?: React.ReactNode }) {
  const { t, formatTime } = useTexts();

  return (
    <article className="finding" id={alert.id}>
      <h3>{alert.title}</h3>
      <p>{alert.description}</p>
      <p className="muted">
        {alert.eventCount === 1
          ? t('incident.oneEvent', { time: formatTime(alert.firstEventAt) })
          : t('incident.events', {
              count: alert.eventCount,
              from: formatTime(alert.firstEventAt),
              to: formatTime(alert.lastEventAt),
            })}
        . {t('incident.confidence', { confidence: t(`confidence.${alert.confidence}`) })}.{' '}
        {[alert.ruleId, ...alert.mitreTechniques].join(', ')}
      </p>
      <h4>{t('incident.advice')}</h4>
      <ol>
        {alert.advice.map((step) => (
          <li key={step}>{step}</li>
        ))}
      </ol>
      <EvidenceList alert={alert} />
      {children}
    </article>
  );
}

function EvidenceList({ alert }: { alert: Alert }) {
  const { t, formatTime } = useTexts();

  if (alert.evidence === null) {
    return <p className="muted">{t('incident.evidenceHidden')}</p>;
  }

  if (alert.evidence.length === 0) {
    return <p className="muted">{t('incident.evidenceEmpty')}</p>;
  }

  return (
    <details>
      <summary>
        {t('incident.evidence')} ({alert.evidence.length})
      </summary>
      <table className="stacking">
        <thead>
          <tr>
            <th>{t('incident.evidenceTime')}</th>
            <th>{t('incident.evidenceUser')}</th>
            <th>{t('incident.evidenceText')}</th>
          </tr>
        </thead>
        <tbody>
          {alert.evidence.map((event, index) => (
            <tr key={index}>
              <td>{formatTime(event.occurredAt)}</td>
              <td className="value">{event.user}</td>
              <td className="value">{event.excerpt ?? `${event.type} (${event.source})`}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </details>
  );
}

function Activities({ activities }: { activities: Activity[] }) {
  const { t, formatTime } = useTexts();

  function describe({ author, status, assignee }: Activity): string {
    const changes = [
      status && t('incident.changedStatus', { author, status: t(`status.${status}`) }),
      assignee !== null && (assignee ? t('incident.assigned', { author, assignee }) : t('incident.released', { author })),
    ].filter((change) => typeof change === 'string');

    return changes.join('. ') || t('incident.wroteNote', { author });
  }

  return activities.length === 0 ? (
    <p className="muted">{t('incident.noActivities')}</p>
  ) : (
    <ol className="activities">
      {activities.map((activity) => (
        <li key={activity.id}>
          <strong>{describe(activity)}</strong>{' '}
          <time dateTime={activity.at} className="muted">
            {formatTime(activity.at)}
          </time>
          {activity.note && <p className="note">{activity.note}</p>}
        </li>
      ))}
    </ol>
  );
}

interface DecisionProps {
  id: number;
  current: Status;
  /** Empty for nobody. */
  assignee: string;
  onSaved: () => Promise<void>;
}

function Decision({ id, current, assignee, onSaved }: DecisionProps) {
  const { t } = useTexts();
  const action = useAction();
  const { data: names = [] } = useApi<string[]>('/incidents/assignees');
  const [chosen, setChosen] = useState(assignee);
  const [status, setStatus] = useState(current);
  const [note, setNote] = useState('');

  return (
    <Form
      action={action}
      submit={t('incident.record')}
      onSubmit={() =>
        void action.run(async () => {
          await send('POST', `/incidents/${id}/activities`, {
            status: status === current ? null : status,
            assignee: chosen === assignee ? null : chosen,
            note: note || null,
          });
          setNote('');
          await onSaved();
        })
      }
    >
      <Select
        label={t('incident.newStatus')}
        value={status}
        onChange={(event) => setStatus(event.target.value as Status)}
      >
        {statuses.map((option) => (
          <option key={option} value={option}>
            {t(`status.${option}`)}
          </option>
        ))}
      </Select>
      <Select label={t('incident.assignee')} value={chosen} onChange={(event) => setChosen(event.target.value)}>
        <option value="">{t('incident.nobody')}</option>
        {/* Whoever takes care of it stays in the list, even without the right to do so by now. */}
        {[...new Set([...(assignee ? [assignee] : []), ...names])].map((name) => (
          <option key={name} value={name}>
            {name}
          </option>
        ))}
      </Select>
      <div className="field">
        <label htmlFor="note">{t('incident.note')}</label>
        <textarea
          id="note"
          rows={3}
          maxLength={4000}
          required={status === current && chosen === assignee}
          value={note}
          onChange={(event) => setNote(event.target.value)}
        />
      </div>
    </Form>
  );
}

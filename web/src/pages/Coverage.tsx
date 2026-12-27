import { useState } from 'react';
import { type Coverage, type Device, type JoinCode, type Machine, type SelfTest, send, useApi } from '../api';
import { ErrorText, Load } from '../components/Feedback';
import { Field, Form, useAction } from '../components/Form';
import { useTexts } from '../i18n';
import { useSession } from '../session';

// A machine without a web server has nothing to read for it, which is fine.
function stateClass(state: Machine['sources'][number]['state']) {
  return state === 'working' ? 'good' : state === 'notConfigured' ? 'muted' : 'warning';
}

export function CoveragePage() {
  const { t } = useTexts();
  const { can } = useSession();
  const coverage = useApi<Coverage>('/coverage', 15);
  const mayManage = can('manageSensors');

  return (
    <>
      <h1>{t('coverage.title')}</h1>
      <p>{t('coverage.intro')}</p>
      <Load from={coverage}>
        {({ machines, isListening, devices }) => (
          <>
            <div className="columns">
              {machines.map((machine) => (
                <MachineSection key={machine.id} machine={machine} mayManage={mayManage} onChanged={coverage.reload} />
              ))}
            </div>
            {devices.length > 0 && <DeviceSection devices={devices} />}
            {mayManage && <AddMachine isListening={isListening} />}
          </>
        )}
      </Load>
      <SelfTestSection />
    </>
  );
}

interface MachineProps {
  machine: Machine;
  mayManage: boolean;
  onChanged: () => Promise<void>;
}

function MachineSection({ machine, mayManage, onChanged }: MachineProps) {
  const { t, formatTime } = useTexts();
  const action = useAction();
  const { id, name, isLocal, sensor, version, lastSeenAt, clockDifference, sources } = machine;

  function revoke() {
    if (window.confirm(t('coverage.confirmRevoke', { name }))) {
      void action.run(async () => {
        await send('DELETE', `/sensors/${id}`);
        await onChanged();
      });
    }
  }

  return (
    <section>
      <h2 className="value">{name}</h2>
      {isLocal && <p className="muted">{t('coverage.server')}</p>}
      <p className={sensor === 'connected' ? 'state good' : 'state warning'}>{t(`sensor.${sensor}`)}</p>
      {clockDifference !== null && (
        <p className="warning">{t('coverage.clock', { seconds: Math.abs(clockDifference) })}</p>
      )}
      {version && <p className="muted">{t('coverage.version', { version })}</p>}
      {lastSeenAt && <p className="muted">{t('coverage.lastSeen', { time: formatTime(lastSeenAt) })}</p>}
      {sources.length === 0 ? (
        <p>{t('coverage.noSources')}</p>
      ) : (
        <ul className="rows" aria-label={t('coverage.sources', { name })}>
          {sources.map((source) => (
            <li key={source.name}>
              <span className="value">{source.name}</span>
              <span className={stateClass(source.state)}>{t(`source.${source.state}`)}</span>
            </li>
          ))}
        </ul>
      )}
      {action.error && <ErrorText error={action.error} />}
      {mayManage && !isLocal && (
        <button
          type="button"
          aria-label={`${t('coverage.revoke')}: ${name}`}
          disabled={action.isBusy}
          onClick={revoke}
        >
          {t('coverage.revoke')}
        </button>
      )}
    </section>
  );
}

function DeviceSection({ devices }: { devices: Device[] }) {
  const { t, formatTime } = useTexts();

  return (
    <section>
      <h2 id="devices">{t('devices.title')}</h2>
      <p>{t('devices.intro')}</p>
      <ul className="rows" aria-labelledby="devices">
        {devices.map(({ name, address, lastMessageAt, canArrive }) => (
          <li key={name}>
            <span className="value">
              {name} ({address})
            </span>
            <span className={canArrive && lastMessageAt ? 'good' : 'warning'}>
              {!canArrive
                ? t('devices.notListening')
                : lastMessageAt
                  ? t('devices.lastMessage', { time: formatTime(lastMessageAt) })
                  : t('devices.silent')}
            </span>
          </li>
        ))}
      </ul>
    </section>
  );
}

function AddMachine({ isListening }: { isListening: boolean }) {
  const { t } = useTexts();
  const action = useAction();
  const [name, setName] = useState('');
  const [join, setJoin] = useState<JoinCode & { name: string }>();

  return (
    <section>
      <h2>{t('coverage.add')}</h2>
      {isListening ? (
        <>
          <p>{t('coverage.addHelp')}</p>
          <Form
            action={action}
            submit={t('coverage.createCode')}
            onSubmit={() =>
              void action.run(async () => {
                setJoin(undefined);
                setJoin({ ...(await send<JoinCode>('POST', '/sensors/join-codes', { name: name.trim() })), name: name.trim() });
                setName('');
              })
            }
          >
            <Field
              label={t('coverage.name')}
              hint={t('coverage.nameHint')}
              required
              maxLength={63}
              autoComplete="off"
              spellCheck={false}
              value={name}
              onChange={(event) => setName(event.target.value)}
            />
          </Form>
          {join && (
            <div role="status">
              <p>{t('coverage.joinCommand', { name: join.name, minutes: join.validMinutes })}</p>
              <pre className="command">{`secuvara join ${t('coverage.serverPlaceholder')}:${join.port}`}</pre>
              <p>{t('coverage.joinCode')}</p>
              <pre className="command">{join.code}</pre>
            </div>
          )}
        </>
      ) : (
        <>
          <p>{t('coverage.notListening')}</p>
          <pre className="command">{'{ "sensors": { "address": "10.0.0.5" } }'}</pre>
        </>
      )}
    </section>
  );
}

const outcomeClass = { waiting: 'muted', noticed: 'good', missed: 'warning', nothingToTest: 'muted', failed: 'warning' };

function SelfTestSection() {
  const { t, formatTime } = useTexts();
  const selfTest = useApi<SelfTest>('/self-test', 15);

  return (
    <section>
      <h2>{t('selfTest.title')}</h2>
      <p>{t('selfTest.intro')}</p>
      <pre className="command">secuvara selftest</pre>
      <Load from={selfTest}>
        {({ test }) =>
          test === null ? (
            <p>{t('selfTest.never')}</p>
          ) : (
            <>
              <p className="muted">
                {t('selfTest.last', { time: formatTime(test.startedAt), name: test.startedBy })}
              </p>
              <ul className="rows">
                {test.checks.map((check) => (
                  <li key={check.kind}>
                    <span>{t(`selfTest.${check.kind}`)}</span>
                    <span className={outcomeClass[check.outcome]}>
                      {t(`selfTest.${check.outcome}`)}
                      {check.source && ` (${[check.source, ...check.ruleIds].join(', ')})`}
                    </span>
                  </li>
                ))}
              </ul>
            </>
          )
        }
      </Load>
    </section>
  );
}

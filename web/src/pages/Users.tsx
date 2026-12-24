import { useState } from 'react';
import { type Role, type User, send, useApi } from '../api';
import { ErrorText, Load } from '../components/Feedback';
import { Field, Form, useAction } from '../components/Form';
import { useTexts } from '../i18n';
import { useSession } from '../session';

const roles: Role[] = ['viewer', 'analyst', 'administrator'];

export function UsersPage() {
  const { t } = useTexts();
  const { reload: reloadSession } = useSession();
  const users = useApi<User[]>('/users');
  const action = useAction();

  function change(method: string, user: User, what: string, body?: unknown) {
    void action.run(async () => {
      await send(method, `/users/${user.id}/${what}`, body);
      await reloadSession();
      await users.reload();
    });
  }

  return (
    <>
      <h1>{t('users.title')}</h1>
      {action.error && <ErrorText error={action.error} />}
      <Load from={users}>
        {(all) => (
          <section>
            <table className="stacking">
              <thead>
                <tr>
                  <th>{t('users.name')}</th>
                  <th>{t('users.role')}</th>
                  <th>{t('users.mfa')}</th>
                  <th>{t('users.access')}</th>
                </tr>
              </thead>
              <tbody>
                {all.map((user) => (
                  <tr key={user.id}>
                    <td className="value">{user.name}</td>
                    <td>
                      <select
                        aria-label={`${t('users.role')}: ${user.name}`}
                        value={user.role}
                        disabled={action.isBusy}
                        onChange={(event) => change('PUT', user, 'role', { role: event.target.value })}
                      >
                        {roles.map((role) => (
                          <option key={role} value={role}>
                            {t(`role.${role}`)}
                          </option>
                        ))}
                      </select>
                    </td>
                    <td data-label={t('users.mfa')}>
                      {t(user.isMfaEnabled ? 'app.on' : 'app.off')}{' '}
                      {user.isMfaEnabled && (
                        <button
                          type="button"
                          disabled={action.isBusy}
                          onClick={() => {
                            if (window.confirm(t('users.confirmReset', { name: user.name }))) {
                              change('DELETE', user, 'mfa');
                            }
                          }}
                        >
                          {t('users.resetMfa')}
                        </button>
                      )}
                    </td>
                    <td data-label={t('users.access')}>
                      {t(user.isEnabled ? 'app.on' : 'app.off')}{' '}
                      <button
                        type="button"
                        disabled={action.isBusy}
                        onClick={() => {
                          if (!user.isEnabled || window.confirm(t('users.confirmDisable', { name: user.name }))) {
                            change('PUT', user, 'enabled', { isEnabled: !user.isEnabled });
                          }
                        }}
                      >
                        {t(user.isEnabled ? 'users.disable' : 'users.enable')}
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        )}
      </Load>
      <section>
        <h2>{t('users.add')}</h2>
        <NewUser onCreated={users.reload} />
      </section>
    </>
  );
}

function NewUser({ onCreated }: { onCreated: () => Promise<void> }) {
  const { t } = useTexts();
  const action = useAction();
  const [name, setName] = useState('');
  const [password, setPassword] = useState('');
  const [role, setRole] = useState<Role>('viewer');
  const [created, setCreated] = useState('');

  return (
    <Form
      action={action}
      submit={t('users.create')}
      done={t('users.created', { name: created })}
      onSubmit={() =>
        void action.run(async () => {
          await send('POST', '/users', { name, password, role });
          setCreated(name);
          setName('');
          setPassword('');
          await onCreated();
        })
      }
    >
      <Field
        label={t('users.name')}
        required
        autoComplete="off"
        value={name}
        onChange={(event) => setName(event.target.value)}
      />
      <Field
        label={t('users.password')}
        hint={t('setup.passwordHint')}
        type="password"
        required
        minLength={12}
        autoComplete="new-password"
        value={password}
        onChange={(event) => setPassword(event.target.value)}
      />
      <fieldset>
        <legend>{t('users.role')}</legend>
        {roles.map((option) => (
          <label key={option} className="check">
            <input type="radio" name="role" checked={role === option} onChange={() => setRole(option)} />
            <span>
              {t(`role.${option}`)} <small className="muted">{t(`roleHelp.${option}`)}</small>
            </span>
          </label>
        ))}
      </fieldset>
    </Form>
  );
}

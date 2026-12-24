import type { ReactNode } from 'react';
import type { ApiError, Loaded } from '../api';
import { isTextKey, useTexts } from '../i18n';

export function ErrorText({ error }: { error: ApiError }) {
  const { t } = useTexts();
  const key = `error.${error.code}`;

  return (
    <p className="error" role="alert">
      {error.status === 403 ? t('app.noPermission') : t(isTextKey(key) ? key : 'error.unexpected', { detail: error.detail ?? '' })}
    </p>
  );
}

/** Shows loaded data, or why there is none. */
export function Load<T>({ from, children }: { from: Loaded<T>; children: (data: T) => ReactNode }) {
  const { t } = useTexts();

  if (from.error?.status === 404) {
    return <p>{t('app.notFound')}</p>;
  }

  if (from.error) {
    return (
      <>
        <ErrorText error={from.error} />
        <button type="button" onClick={() => void from.reload()}>
          {t('app.retry')}
        </button>
      </>
    );
  }

  return from.data === undefined ? (
    <p className="muted" role="status">
      {t('app.loading')}
    </p>
  ) : (
    children(from.data)
  );
}

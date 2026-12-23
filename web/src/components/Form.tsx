import { type InputHTMLAttributes, type ReactNode, type SelectHTMLAttributes, type TextareaHTMLAttributes, useId, useState } from 'react';
import { ApiError } from '../api';
import { useTexts } from '../i18n';
import { ErrorText } from './Feedback';

/** Runs an action of a form and shows whether it worked. */
export function useAction() {
  const [error, setError] = useState<ApiError>();
  const [isBusy, setBusy] = useState(false);
  const [isDone, setDone] = useState(false);

  async function run(action: () => Promise<void>): Promise<boolean> {
    setBusy(true);
    setError(undefined);
    setDone(false);

    try {
      await action();
      setDone(true);
      return true;
    } catch (caught) {
      setError(caught instanceof ApiError ? caught : new ApiError(0, 'unexpected'));
      return false;
    } finally {
      setBusy(false);
    }
  }

  return { error, isBusy, isDone, run };
}

interface FormProps {
  action: ReturnType<typeof useAction>;
  submit: string;
  done?: string;
  onSubmit: () => void;
  children: ReactNode;
}

export function Form({ action, submit, done, onSubmit, children }: FormProps) {
  return (
    <form
      className="form"
      onSubmit={(event) => {
        event.preventDefault();
        onSubmit();
      }}
    >
      {children}
      {action.error && <ErrorText error={action.error} />}
      <div className="form-end">
        <button type="submit" className="primary" disabled={action.isBusy}>
          {submit}
        </button>
        <span role="status">{action.isDone && done}</span>
      </div>
    </form>
  );
}

interface FieldProps {
  label: string;
  hint?: string;
}

export function Field({ label, hint, ...input }: FieldProps & InputHTMLAttributes<HTMLInputElement>) {
  const id = useId();

  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      <input id={id} aria-describedby={hint ? `${id}-hint` : undefined} {...input} />
      {hint && (
        <small id={`${id}-hint`} className="muted">
          {hint}
        </small>
      )}
    </div>
  );
}

export function TextArea({ label, hint, ...area }: FieldProps & TextareaHTMLAttributes<HTMLTextAreaElement>) {
  const id = useId();

  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      <textarea id={id} aria-describedby={hint ? `${id}-hint` : undefined} {...area} />
      {hint && (
        <small id={`${id}-hint`} className="muted">
          {hint}
        </small>
      )}
    </div>
  );
}

export function Select({ label, children, ...select }: FieldProps & SelectHTMLAttributes<HTMLSelectElement>) {
  const id = useId();

  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      <select id={id} {...select}>
        {children}
      </select>
    </div>
  );
}

export function LanguageOptions() {
  const { t } = useTexts();
  return (['en', 'tr'] as const).map((language) => (
    <option key={language} value={language}>
      {t(`language.${language}`)}
    </option>
  ));
}

export function ThemeOptions() {
  const { t } = useTexts();
  return (['system', 'light', 'dark'] as const).map((theme) => (
    <option key={theme} value={theme}>
      {t(`theme.${theme}`)}
    </option>
  ));
}

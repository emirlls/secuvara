import { createContext, useContext } from 'react';
import { en } from './en';
import { tr } from './tr';

export type TextKey = keyof typeof en;

/** Every language needs every text. A missing one fails the build. */
export type Texts = Record<TextKey, string>;

export type Language = 'en' | 'tr';

export const languages: Record<Language, Texts> = { en, tr };

export function translate(language: Language, key: TextKey, values: Record<string, string | number> = {}): string {
  return languages[language][key].replace(/\{(\w+)\}/g, (_, name: string) => String(values[name] ?? ''));
}

export function isTextKey(key: string): key is TextKey {
  return key in en;
}

export const LanguageContext = createContext<Language>('en');

export function useTexts() {
  const language = useContext(LanguageContext);
  const date = new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'medium' });
  // A day has no time zone, so it must not be moved into one.
  const day = new Intl.DateTimeFormat(language, { day: 'numeric', month: 'short', timeZone: 'UTC' });
  const hour = new Intl.DateTimeFormat(language, { hour: '2-digit', minute: '2-digit' });

  return {
    language,
    t: (key: TextKey, values?: Record<string, string | number>) => translate(language, key, values),
    formatTime: (value: string) => date.format(new Date(value)),
    formatDay: (value: string) => day.format(new Date(value)),
    formatHour: (value: string) => hour.format(new Date(value)),
  };
}

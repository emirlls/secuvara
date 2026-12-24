import type { Theme } from '../api';
import { type Language, useTexts } from '../i18n';
import { Icon } from './Icon';

interface AppearanceProps {
  theme: Theme;
  onLanguage: (language: Language) => void;
  onTheme: (theme: Theme) => void;
}

/** Switches the language and the theme with one click. */
export function Appearance({ theme, onLanguage, onTheme }: AppearanceProps) {
  const { t, language } = useTexts();

  return (
    <div className="appearance">
      <div className="switch" role="group" aria-label={t('settings.language')}>
        {(['tr', 'en'] as const).map((option) => (
          <button
            key={option}
            type="button"
            lang={option}
            title={t(`language.${option}`)}
            aria-label={`${option.toUpperCase()}, ${t(`language.${option}`)}`}
            aria-pressed={option === language}
            onClick={() => onLanguage(option)}
          >
            {option.toUpperCase()}
          </button>
        ))}
      </div>
      <div className="switch" role="group" aria-label={t('settings.theme')}>
        {(['light', 'dark', 'system'] as const).map((option) => (
          <button
            key={option}
            type="button"
            title={t(`theme.${option}`)}
            aria-label={t(`theme.${option}`)}
            aria-pressed={option === theme}
            onClick={() => onTheme(option)}
          >
            <Icon name={option} />
          </button>
        ))}
      </div>
    </div>
  );
}

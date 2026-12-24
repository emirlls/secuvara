import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import { type Language, languages, translate } from './i18n';
import { Finding } from './pages/Incident';

const placeholders = (text: string) => [...text.matchAll(/\{\w+\}/g)].map(([name]) => name).sort();

test.each(Object.keys(languages) as Language[])('texts in %s use the same values as in English', (language) => {
  for (const [key, text] of Object.entries(languages.en)) {
    const translated = languages[language][key as keyof typeof languages.en];
    expect(translated, key).not.toBe('');
    expect(placeholders(translated), key).toEqual(placeholders(text));
  }
});

test('values are inserted into texts', () => {
  expect(translate('en', 'overview.many', { count: 3 })).toBe('3 incidents need your attention.');
});

test('HTML in logs is shown as text', () => {
  const html = renderToStaticMarkup(
    <Finding
      alert={{
        id: '1',
        ruleId: 'AUTH-001',
        host: 'server-1',
        title: 'title',
        description: 'description',
        advice: [],
        mitreTechniques: [],
        stage: 'accessAttempt',
        severity: 'high',
        confidence: 'high',
        eventCount: 1,
        firstEventAt: '2026-01-01T00:00:00Z',
        lastEventAt: '2026-01-01T00:00:00Z',
        evidence: [
          {
            occurredAt: '2026-01-01T00:00:00Z',
            type: 'auth.failure',
            source: 'journal/sshd',
            user: '<img src=x onerror=alert(1)>',
            excerpt: '<script>alert(1)</script>',
          },
        ],
      }}
    />,
  );

  expect(html).not.toMatch(/<(img|script)/);
  expect(html).toContain('&lt;script&gt;');
});

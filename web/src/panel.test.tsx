import { renderToStaticMarkup } from 'react-dom/server';
import { expect, test } from 'vitest';
import type { Alert, Machine, RecentAlert } from './api';
import { Perimeter } from './components/Perimeter';
import { axisOf, roundUp } from './components/scale';
import { isWatched } from './coverage';
import { type Language, languages, translate } from './i18n';
import { exceptionLink, Finding } from './pages/Incident';
import { stateOf } from './pages/AttackMap';
import { countOf, without } from './pages/Live';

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

const recent = (id: string): RecentAlert => ({
  id,
  incidentId: 1,
  title: 'title',
  severity: 'low',
  sourceIp: null,
  host: 'server-1',
  lastEventAt: '2026-01-01T00:00:00Z',
  pentest: null,
});

test('only findings that were not shown before count as new', () => {
  expect(without([recent('3'), recent('2')], [recent('2'), recent('1')])).toEqual([recent('3')]);
  expect(without([recent('1')], [])).toEqual([recent('1')]);
});

test('a full list says that there may be more', () => {
  expect(countOf([recent('1')])).toBe('1');
  expect(countOf(Array.from({ length: 100 }, (_, index) => recent(`${index}`)))).toBe('100+');
});

const machine: Machine = {
  id: 1,
  name: 'server-1',
  isLocal: true,
  sensor: 'connected',
  version: null,
  lastSeenAt: null,
  clockDifference: null,
  sources: [{ name: 'journal/sshd', state: 'working' }],
};

test.each([
  [true, { sources: [...machine.sources, { name: 'web', state: 'notConfigured' }] }],
  [false, { sources: [...machine.sources, { name: 'web', state: 'turnedOff' }] }],
  [false, { sources: [] }],
  [false, { sensor: 'lost' }],
] satisfies [boolean, Partial<Machine>][])('a machine counts as watched: %s for %j', (expected, change) => {
  expect(isWatched({ ...machine, ...change })).toBe(expected);
});

test.each([
  [0, 1, [1, 0]],
  [3, 3, [3, 0]],
  [24, 50, [50, 25, 0]],
  [100, 100, [100, 50, 0]],
  [101, 200, [200, 100, 0]],
])('the axis for %i ends at the round number %i', (value, top, ticks) => {
  expect(roundUp(value)).toBe(top);
  expect(axisOf(top)).toEqual(ticks);
});

test('the picture of the attacks says in words that somebody got inside', () => {
  const none = { none: 0, reconnaissance: 0, accessAttempt: 0, access: 0, persistence: 0, impact: 0 };

  expect(renderToStaticMarkup(<Perimeter stages={{ ...none, accessAttempt: 4 }} />)).toContain('None of them left traces inside.');
  expect(renderToStaticMarkup(<Perimeter stages={{ ...none, access: 1, impact: 2 }} />)).toContain('With traces inside: 3');
});

test('an exception starts with what the finding is about', () => {
  const alert = { ruleId: 'HOST-002', evidence: [{ user: 'CORP\\deploy' }] } as Alert;

  expect(exceptionLink(alert, '10.0.0.5')).toBe('/rules?rule=HOST-002&source=10.0.0.5');
  expect(exceptionLink(alert, null)).toBe('/rules?rule=HOST-002&user=CORP%5Cdeploy');
  expect(exceptionLink({ ...alert, evidence: null }, null)).toBe('/rules?rule=HOST-002');
});

test.each([
  ['on', [true, true]],
  ['partly', [true, false]],
  ['off', [false]],
])('a technique is %s when its rules are %j', (expected, rules) => {
  const technique = { id: 'T1078', name: 'Valid Accounts', incidents: 0 };

  expect(stateOf({ ...technique, rules: rules.map((isEnabled, index) => ({ id: `${index}`, title: '', isEnabled })) })).toBe(expected);
});

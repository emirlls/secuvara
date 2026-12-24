import { type ChildProcess, spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

const configuration = process.env.CONFIGURATION ?? 'Debug';
const port = 8481;
let directory: string;
let demo: ChildProcess;

/** Starts the demo and returns the password it shows. */
function start(): Promise<string> {
  // Windows has no way to ask a program to stop, so the demo cannot delete its data itself.
  directory = mkdtempSync(join(tmpdir(), 'secuvara-e2e-demo-'));
  demo = spawn('dotnet', [`../src/Secuvara.Server/bin/${configuration}/net10.0/secuvara-server.dll`, '--demo', `${port}`], {
    env: { ...process.env, TEMP: directory, TMP: directory, TMPDIR: directory },
  });
  let output = '';

  return new Promise((resolve, reject) => {
    demo.on('exit', () => reject(new Error(output)));
    demo.stderr!.on('data', (text: Buffer) => (output += text));
    demo.stdout!.on('data', (text: Buffer) => {
      output += text;
      // The output arrives in pieces, so the password is only complete at the end of its line.
      const password = /Password\s+(\S+)\r?\n/.exec(output)?.[1];

      if (password) {
        resolve(password);
      }
    });
  });
}

test.afterEach(async () => {
  demo.kill();
  await once(demo, 'close');
  rmSync(directory, { recursive: true, maxRetries: 5 });
});

test('the demo is labelled on every page', async ({ page }) => {
  const password = await start();
  const label = page.getByText('DEMO Everything here is invented.');

  await page.goto(`http://127.0.0.1:${port}/`);
  await expect(label).toBeVisible();
  await page.getByLabel('User name').fill('demo');
  await page.getByLabel('Password').fill(password);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('navigation')).toBeVisible();

  for (const [width, path] of [
    ...['/', '/live', '/trends', '/incidents', '/network', '/coverage', '/pentests/1', '/reports', '/rules'].map((path) => [1280, path] as const),
    ...['/', '/live'].map((path) => [360, path] as const),
  ]) {
    await page.setViewportSize({ width, height: 800 });
    await page.goto(`http://127.0.0.1:${port}${path}`);
    await expect(page.locator('main h1')).toBeVisible();
    await expect(label).toBeInViewport();
    await page.waitForLoadState('networkidle');
    expect(await page.evaluate(() => document.documentElement.scrollWidth), path).toBeLessThanOrEqual(width);
    const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
    expect(violations.map(({ id }) => `${path}: ${id}`)).toEqual([]);

    // Neither scrolled away nor covered by something else.
    await page.evaluate(() => window.scrollTo(0, 500));
    await label.click({ trial: true });
    await expect(label).toBeInViewport({ ratio: 1 });

    if (process.env.SCREENSHOTS) {
      await page.screenshot({ path: `${process.env.SCREENSHOTS}/demo-${width}${path.replaceAll('/', '-')}.png` });
    }
  }
});

import { execFileSync } from 'node:child_process';
import { createHmac } from 'node:crypto';
import { createSocket } from 'node:dgram';
import AxeBuilder from '@axe-core/playwright';
import { type Page, expect, test } from '@playwright/test';

const configuration = process.env.CONFIGURATION ?? 'Debug';
const password = 'correct horse battery';

function cli(...args: string[]): string {
  return execFileSync('dotnet', [`../src/Secuvara.Cli/bin/${configuration}/net10.0/secuvara.dll`, ...args], {
    encoding: 'utf8',
  });
}

/** Creates a code like an authenticator app does (RFC 6238). */
function totp(secret: string, stepsAhead = 0): string {
  const bits = [...secret]
    .map((c) => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(c).toString(2).padStart(5, '0'))
    .join('');
  const key = Buffer.from(bits.match(/.{8}/g)!.map((byte) => Number.parseInt(byte, 2)));
  const step = Buffer.alloc(8);
  step.writeBigInt64BE(BigInt(Math.floor(Date.now() / 30_000) + stepsAhead));
  const hash = createHmac('sha1', key).update(step).digest();
  const number = hash.readUInt32BE(hash.at(-1)! & 0xf) & 0x7fffffff;
  return `${number % 1_000_000}`.padStart(6, '0');
}

async function expectAccessible(page: Page, name: string) {
  const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
  expect(violations.map((v) => `${name}: ${v.id} ${v.nodes.map((n) => n.target).join(' ')}`)).toEqual([]);
}

async function capture(page: Page, name: string) {
  if (process.env.SCREENSHOTS) {
    await page.screenshot({ path: `${process.env.SCREENSHOTS}/${name}.png`, fullPage: true });
  }
}

test('an administrator sets up the panel, handles an attack and changes settings', async ({ page }) => {
  const problems: string[] = [];
  page.on('pageerror', (error) => problems.push(error.message));
  page.on('console', (message) => {
    if (/Content Security Policy/i.test(message.text())) {
      problems.push(message.text());
    }
  });
  let secret = '';

  await test.step('set up', async () => {
    await page.goto('/');
    await expect(page.getByRole('heading', { name: 'Set up Secuvara' })).toBeVisible();
    await page.getByRole('button', { name: 'TR, Türkçe' }).click();
    await page.getByRole('button', { name: 'Koyu' }).click();
    await expect(page.getByRole('heading', { name: 'Secuvara kurulumu' })).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
    await expectAccessible(page, 'setup, dark');
    await capture(page, 'setup-dark');
    await page.getByRole('button', { name: 'EN, English' }).click();
    await page.getByRole('button', { name: 'Light' }).click();
    await expect(page.getByRole('heading', { name: 'Set up Secuvara' })).toBeVisible();
    await expectAccessible(page, 'setup');
    await capture(page, 'setup');
    await page.getByLabel('Setup code').fill(cli('user', 'setup-code').trim().split(/\s+/).at(-1)!);
    await page.getByLabel('User name').fill('admin');
    await page.getByLabel('Password').fill(password);
    await page.getByRole('button', { name: 'Create administrator' }).click();

    await page.getByLabel('Your password').fill(password);
    await page.getByRole('button', { name: 'Show the code to scan' }).click();
    await expect(page.getByRole('img', { name: 'QR code' })).toBeVisible();
    await capture(page, 'mfa');
    secret = (await page.locator('.secret').innerText()).replace(/\s/g, '');
    await page.getByLabel('Code from your authenticator app').fill(totp(secret));
    await page.getByRole('button', { name: 'Turn on second factor' }).click();
    await expect(page.getByRole('heading', { name: 'No incident needs your attention.' })).toBeVisible();
  });

  await test.step('sign in again', async () => {
    await page.getByRole('button', { name: 'Sign out' }).click();
    // The menu has the same buttons and stays until the session has ended.
    await expect(page.getByLabel('User name')).toBeVisible();
    await page.getByRole('button', { name: 'Dark' }).click();
    await page.getByLabel('User name').fill('admin');
    await page.getByLabel('Password').fill(password);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await page.getByLabel('Code from your authenticator app').fill(totp(secret, 1));
    await page.getByRole('button', { name: 'Sign in' }).click();
    await expect(page.getByRole('navigation')).toBeVisible();
    await page.reload();
    await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
    await page.getByRole('button', { name: 'Light' }).click();
  });

  await test.step('watch an attack arrive', async () => {
    await page.getByRole('link', { name: 'Live' }).click();
    await expect(page.getByText('No findings match.')).toBeVisible();
    await page.getByRole('button', { name: 'Pause' }).click();
    execFileSync('dotnet', ['run', 'e2e/ReportAttack.cs']);

    // What arrives in the meantime is counted, but does not move what somebody reads. The page asks every five seconds.
    await expect(page.getByText(/^Paused\. New since then: [1-9]/)).toBeVisible({ timeout: 15_000 });
    await expect(page.getByText('No findings match.')).toBeVisible();
    await page.getByRole('button', { name: 'Continue' }).click();
    await expect(page.getByText(/^New since you opened this page: [1-9]/)).toBeVisible();
    await expect(page.getByRole('link', { name: 'Successful login after many failures' })).toBeVisible();
    await expectAccessible(page, 'live');
    await capture(page, 'live-new');

    await page.getByLabel('Severity from').selectOption('critical');
    await expect(page.getByRole('link', { name: 'An account became an administrator' })).toHaveCount(0);
    await expect(page.getByRole('link', { name: 'Successful login after many failures' })).toBeVisible();
    await page.getByLabel('Source or machine').fill('elsewhere');
    await page.getByRole('button', { name: 'Filter' }).click();
    await expect(page.getByText('No findings match.')).toBeVisible();
  });

  await test.step('handle an attack', async () => {
    await page.goto('/');
    await expect(page.getByRole('heading', { name: 'One incident needs your attention.' })).toBeVisible();
    await page.getByRole('link', { name: 'Successful login after many failures' }).click();
    await expect(page.getByRole('heading', { name: 'Step by step' })).toBeVisible();
    await expectAccessible(page, 'story');
    await capture(page, 'story');
    await page.getByText('Evidence (').first().click();
    await expect(page.getByText('<b>root</b>')).toBeVisible();
    await expect(page.getByText('onerror="window.attacked=true"').first()).toBeVisible();
    expect(await page.evaluate(() => 'attacked' in window)).toBe(false);

    await page.getByLabel('Status').selectOption('investigating');
    await page.getByLabel('Assigned to').selectOption('admin');
    await page.getByLabel('Note').fill('Asked the hoster.');
    await page.getByRole('button', { name: 'Save decision' }).click();
    await expect(page.getByText('admin set the status to Investigating. admin assigned it to admin')).toBeVisible();
    await expect(page.getByText('Asked the hoster.')).toBeVisible();

    await page
      .getByRole('button', { name: 'Move to its own incident: An account became an administrator' })
      .click();
    await expect(page.getByRole('heading', { level: 1, name: 'An account became an administrator' })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'Possibly related' })).toBeVisible();
    await expect(page.getByRole('link', { name: 'Successful login after many failures' })).toBeVisible();
  });

  await test.step('approve the gateway and its backup', async () => {
    await page.getByRole('link', { name: 'Network' }).click();
    await expect(page.getByText('Learned, awaiting approval')).toBeVisible();
    await page.getByRole('button', { name: 'Approve this hardware: 192.168.1.1, 00:00:5e:00:01:01' }).click();
    await expect(page.getByText('Approved', { exact: true })).toBeVisible();

    await page.getByLabel('Hardware address (MAC)').fill('nonsense');
    await page.getByRole('button', { name: 'Approve backup' }).click();
    await expect(page.getByText('This is not the hardware address of a single device.')).toBeVisible();
    await page.getByLabel('Hardware address (MAC)').fill('00-00-5E-00-01-02');
    await page.getByRole('button', { name: 'Approve backup' }).click();
    await expect(page.getByRole('button', { name: 'Withdraw: 192.168.1.1, 00:00:5e:00:01:02' })).toBeVisible();
  });

  await test.step('let another machine join', async () => {
    await page.getByRole('link', { name: 'Coverage' }).click();
    await page.getByLabel('Name of the machine').fill('web 1');
    await page.getByRole('button', { name: 'Create code' }).click();
    await expect(page.getByText('Use up to 63 letters without accents')).toBeVisible();
    await page.getByLabel('Name of the machine').fill('web-1');
    await page.getByRole('button', { name: 'Create code' }).click();
    await expect(page.getByText('secuvara join <server>:8472')).toBeVisible();
    await expectAccessible(page, 'join');
    await capture(page, 'join');
    const code = await page.locator('main [role=status] pre').last().innerText();
    execFileSync('dotnet', ['run', 'e2e/JoinMachine.cs', '127.0.0.1:8472', code]);

    await page.reload();
    await expect(page.getByRole('heading', { name: 'web-1' })).toBeVisible();
    await expect(page.getByText(/Its clock is wrong by 1\d\d seconds/)).toBeVisible();
    await page.getByRole('link', { name: 'Network' }).click();
    await expect(page.getByRole('button', { name: 'Approve this hardware: 10.1.0.1, 00:00:5e:00:01:09, web-1' })).toBeVisible();
    await page.goto('/incidents/1');
    await expect(page.getByText(/server-1, web-1|web-1, server-1/)).toBeVisible();
  });

  await test.step('see when a router sent its last message', async () => {
    const router = page.getByRole('list', { name: 'Network devices' }).getByRole('listitem');
    await page.goto('/coverage');
    await expect(router).toContainText('No message since the server started');
    const socket = createSocket('udp4');
    await new Promise((sent) => socket.send('<6>Dec 27 10:00:00 gw dnsmasq: started', 8473, '127.0.0.1', sent));
    socket.close();
    await page.reload();
    await expect(router).toContainText('router-1 (127.0.0.1)');
    await expect(router).toContainText('Last message');
  });

  await test.step('change settings here and on the command line', async () => {
    await page.getByRole('link', { name: 'Settings' }).click();
    await page.getByLabel('Keep events without an incident').fill('9');
    await page.getByRole('button', { name: 'Save changes' }).click();
    await expect.poll(() => cli('config', 'get', 'retention.events').trim()).toBe('9');

    cli('config', 'set', 'retention.events', '5');
    await page.getByLabel('Keep events without an incident').fill('8');
    await page.getByRole('button', { name: 'Save changes' }).click();
    await expect(page.getByText('Somebody else changed the settings')).toBeVisible();
    await expect(page.getByLabel('Keep events without an incident')).toHaveValue('5');
  });

  await test.step('set up mail and its recipients', async () => {
    await page.getByRole('link', { name: 'Mail' }).click();
    await expect(page.getByText('Nobody is notified yet.')).toBeVisible();
    await page.getByLabel('Name or address of the server').fill('127.0.0.1');
    await page.getByLabel('Port', { exact: true }).fill('1');
    await page.getByLabel('Mail address of the sender').fill('alerts@example.com');
    await page.getByRole('button', { name: 'Save changes' }).click();
    await expect(page.getByText('Mail is set up, but there is no recipient yet.')).toBeVisible();

    await page.getByLabel('Mail address', { exact: true }).fill('ops@example.com');
    await page.getByRole('button', { name: 'Save recipient' }).click();
    await expect(page.getByRole('cell', { name: 'ops@example.com', exact: true })).toBeVisible();
    await page.getByRole('button', { name: 'Edit: ops@example.com' }).click();
    await page.getByLabel('Report', { exact: true }).selectOption('weekly');
    await page.getByRole('button', { name: 'Save recipient' }).click();
    await expect(page.getByRole('cell', { name: 'Weekly, on Mondays' })).toBeVisible();
    await page.getByRole('button', { name: 'Cancel' }).click();

    await page.getByLabel('New password of the mail server').fill('do not show this');
    await page.getByRole('button', { name: 'Save password' }).click();
    await expect(page.getByText('A password for this server is stored.')).toBeVisible();

    await page.getByLabel('Send a test mail to').fill('ops@example.com');
    await page.getByRole('button', { name: 'Send test mail' }).click();
    await expect(page.getByText('The mail server does not answer.')).toBeVisible();
  });

  await test.step('notify a chat', async () => {
    await page.getByRole('link', { name: 'Chat and webhooks' }).click();
    await expect(page.getByText('There is no webhook yet.')).toBeVisible();
    await page.getByLabel('Name', { exact: true }).fill('Security team');
    await page.getByLabel('Address of the webhook').fill('http://chat.example.com/do-not-show-this');
    await page.getByRole('button', { name: 'Save webhook' }).click();
    await expect(page.getByText('The address must start with https://.')).toBeVisible();

    await page.getByLabel('Address of the webhook').fill('http://127.0.0.1:1/do-not-show-this');
    await page.getByRole('button', { name: 'Save webhook' }).click();
    await expect(page.getByRole('cell', { name: 'Security team', exact: true })).toBeVisible();
    await page.getByRole('button', { name: 'Edit: Security team' }).click();
    await page.getByLabel('Receiver').selectOption('teams');
    await page.getByRole('button', { name: 'Save webhook' }).click();
    await expect(page.getByRole('cell', { name: 'Microsoft Teams' })).toBeVisible();
    await page.getByRole('button', { name: 'Send test: Security team' }).click();
    await expect(page.getByText('The other side does not answer.')).toBeVisible();
    await expect(page.getByText('do-not-show-this')).toHaveCount(0);
  });

  await test.step('add a threat list', async () => {
    await page.getByRole('link', { name: 'Threat lists' }).click();
    await expect(page.getByText('There is no threat list yet.')).toBeVisible();
    await page.getByLabel('Name', { exact: true }).fill('Test list');
    await page.getByLabel('Address of the list').fill('http://lists.example.com/all.txt');
    await page.getByRole('button', { name: 'Save and download' }).click();
    await expect(page.getByText('The address must start with https://.')).toBeVisible();
    await page.getByLabel('Address of the list').fill('http://127.0.0.1:1/all.txt?key=do-not-show-this');
    await page.getByRole('button', { name: 'Save and download' }).click();
    await expect(page.getByText('http://127.0.0.1:1/all.txt', { exact: true })).toBeVisible();
    await expect(page.getByText('The other side does not answer.')).toBeVisible();
    await expect(page.getByText('do-not-show-this')).toHaveCount(0);
  });

  await test.step('block attacks on logins automatically', async () => {
    await page.getByRole('link', { name: 'Blocked addresses' }).click();
    await page.getByLabel('Automatic blocking').selectOption('On, for attacks on logins');
    await page.getByLabel('Length of an automatic block (hours)').fill('48');
    await page.getByRole('button', { name: 'Save changes', exact: true }).click();
    await expect(page.getByText('The sources of attacks on logins are blocked automatically.')).toBeVisible();
    await page.reload();
    await expect(page.getByLabel('Length of an automatic block (hours)')).toHaveValue('48');
    await page.getByLabel('Automatic blocking').selectOption('Off, only people block');
    await page.getByRole('button', { name: 'Save changes', exact: true }).click();
    await expect(page.getByText('The sources of attacks on logins are blocked automatically.')).toHaveCount(0);
  });

  // Before the attacker belongs to an authorized test, which does not count.
  await test.step('see which techniques were used', async () => {
    await page.getByRole('link', { name: 'Attack map' }).click();
    await expect(page.getByRole('heading', { name: 'Credential access' })).toBeVisible();
    await page.getByRole('link', { name: /^Incidents: [1-9]\d*: Valid Accounts$/ }).first().click();
    await expect(page.getByLabel('Only technique T1078')).toBeChecked();
    await expect(page.getByRole('link', { name: 'Successful login after many failures' })).toBeVisible();
  });

  await test.step('compare what testers did with what was detected', async () => {
    const day = new Date(Date.now() - 24 * 3600_000).toISOString().slice(0, 10);
    await page.getByRole('link', { name: 'Penetration tests' }).click();
    await page.getByLabel('Name').fill('Yearly test');
    await page.getByLabel('Start').fill(`${day}T00:00`);
    await page.getByLabel('End').fill(`${new Date(Date.now() + 48 * 3600_000).toISOString().slice(0, 10)}T00:00`);
    await page.getByLabel('Addresses of the testers').fill('0.0.0.0/0');
    await page.getByRole('button', { name: 'Allow test' }).click();
    await expect(page.getByText('Networks cannot be larger than /16')).toBeVisible();
    await page.getByLabel('Addresses of the testers').fill('203.0.113.0/24');
    await page.getByRole('button', { name: 'Allow test' }).click();
    await expect(page.getByRole('heading', { level: 1, name: 'Yearly test' })).toBeVisible();
    await expect(page.getByText('There is nothing to judge yet.')).toBeVisible();

    await page.getByLabel('Actions, one per line').fill('nonsense\n1');
    await page.getByRole('button', { name: 'Import', exact: true }).click();
    await expect(page.getByText('Line 2 cannot be read.')).toBeVisible();
    await page.getByLabel('Actions, one per line').fill(`${day}T03:00,,portScan,<b>nmap</b>`);
    await page.getByRole('button', { name: 'Import', exact: true }).click();
    await expect(page.getByText('Detected: 0 of 1 actions')).toBeVisible();
    await expect(page.getByText('<b>nmap</b>')).toBeVisible();
  });

  await test.step('keep something harmless out of a rule and change a threshold', async () => {
    await page.goto('/incidents/1');
    await page.getByRole('link', { name: /^Do not report this any more/ }).first().click();
    await expect(page.getByLabel('Address or network')).toHaveValue('203.0.113.7');
    await page.getByLabel('Address or network').fill('10.0.0.0/8');
    await page.getByLabel('Reason').fill('Our own <b>scanner</b>');
    await page.getByRole('button', { name: 'Add exception' }).click();
    await expect(page.getByText('This is not an address or network.')).toBeVisible();
    await page.getByLabel('Address or network').fill('10.0.0.5');
    await page.getByRole('button', { name: 'Add exception' }).click();
    await expect(page.getByRole('cell', { name: '10.0.0.5/32' })).toBeVisible();
    await expect(page.getByText('Our own <b>scanner</b>')).toBeVisible();

    await page.getByLabel('Change threshold: AUTH-002').click();
    await page.getByRole('spinbutton', { name: 'Count' }).fill('12');
    await page.getByRole('button', { name: 'Save changes' }).click();
    await expect(page.getByText('Threshold: 12 within 10 minutes. Changed; originally 8')).toBeVisible();
    await page.getByRole('button', { name: 'Restore original threshold' }).click();
    await expect(page.getByText('Changed; originally')).toBeHidden();
  });

  await test.step('read and download a report', async () => {
    await page.getByRole('link', { name: 'Reports' }).click();
    await expect(page.getByRole('heading', { name: 'Security report' })).toBeVisible();
    await page.getByLabel('Language of the report').selectOption('tr');
    await expect(page.getByRole('heading', { name: 'Güvenlik raporu' })).toBeVisible();

    const download = page.waitForEvent('download');
    await page.getByRole('link', { name: 'Download all incidents (CSV)' }).click();
    expect((await download).suggestedFilename()).toMatch(/^secuvara-[\d-]+\.csv$/);
  });

  await test.step('see how the last weeks went', async () => {
    await page.getByRole('link', { name: 'Trends' }).click();
    await expect(page.getByRole('heading', { name: 'Incidents by day' })).toBeVisible();
    await page.getByRole('button', { name: '7 days' }).click();
    await page.getByText('Show as table').click();
    await expect(page.getByRole('row')).toHaveCount(8);
  });

  await test.step('change language and theme from any page', async () => {
    await page.getByRole('button', { name: 'TR, Türkçe' }).click();
    await expect(page.getByRole('heading', { name: 'Eğilimler' })).toBeVisible();
    await page.getByRole('button', { name: 'Koyu' }).click();
    await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
    await page.reload();
    await expect(page.getByRole('heading', { name: 'Eğilimler' })).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  });

  // A third one appears once the sensor of the other machine has been silent for long enough.
  for (const [language, theme, heading] of [
    ['en', 'light', /^[23] incidents need your attention\.$/],
    ['en', 'dark', /^[23] incidents need your attention\.$/],
    ['tr', 'light', /^İlgilenmeniz gereken [23] olay var\.$/],
    ['tr', 'dark', /^İlgilenmeniz gereken [23] olay var\.$/],
  ] as const) {
    await test.step(`every page works in ${language}, ${theme}`, async () => {
      await page.goto('/account');
      const saved = page.waitForResponse((response) => response.url().endsWith('/api/account/preferences'));
      await page.locator('select').nth(0).selectOption(language);
      await page.locator('select').nth(1).selectOption(theme);
      await page.locator('button.primary').first().click();
      await saved;
      await expect(page.locator('html')).toHaveAttribute('lang', language);
      await expect(page.locator('html')).toHaveAttribute('data-theme', theme);

      for (const path of ['/', '/live', '/trends', '/incidents', '/incidents/1', '/network', '/reports', '/coverage', '/pentests', '/pentests/1', '/attack-map', '/rules', '/mail', '/webhooks', '/threat-lists', '/blocks', '/settings', '/users', '/audit', '/account']) {
        await page.goto(path);
        await expect(page.locator('main h1')).toBeVisible();
        await expect(page.locator('main [role=alert]')).toHaveCount(0);
        await page.waitForLoadState('networkidle');

        if (path === '/') {
          await expect(page.getByRole('heading', { name: heading })).toBeVisible();
        }

        await expectAccessible(page, path);
        await capture(page, `${language}-${theme}${path.replaceAll('/', '-')}`);
      }
    });
  }

  await test.step('no page is wider than a phone', async () => {
    await page.setViewportSize({ width: 360, height: 740 });
    await page.getByRole('button', { name: 'Menü' }).click();
    await expectAccessible(page, 'menu');
    await capture(page, 'phone-menu');
    await page.getByRole('link', { name: 'Kapsam' }).click();
    await expect(page.getByRole('link', { name: 'Kapsam' })).toBeHidden();

    // Words have another length in every language.
    for (const language of ['en', 'tr']) {
      await page.evaluate(
        (body) => fetch('/api/account/preferences', { method: 'PUT', headers: { 'X-Secuvara-Panel': '1', 'Content-Type': 'application/json' }, body }),
        JSON.stringify({ language, theme: 'dark' }),
      );

      for (const path of ['/', '/live', '/trends', '/incidents', '/incidents/1', '/network', '/reports', '/coverage', '/pentests', '/pentests/1', '/attack-map', '/rules', '/mail', '/webhooks', '/threat-lists', '/blocks', '/settings', '/users', '/audit', '/account']) {
        await page.goto(path);
        await expect(page.locator('main h1')).toBeVisible();
        await expect(page.locator('html')).toHaveAttribute('lang', language);
        await page.waitForLoadState('networkidle');
        expect(await page.evaluate(() => document.documentElement.scrollWidth), `${language}: ${path}`).toBeLessThanOrEqual(360);
        await capture(page, `phone-${language}${path.replaceAll('/', '-')}`);
      }
    }
  });

  await test.step('revoke the machine', async () => {
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.goto('/coverage');
    page.once('dialog', (dialog) => void dialog.accept());
    await page.getByRole('button', { name: 'İptal et: web-1' }).click();
    await expect(page.getByRole('heading', { name: 'web-1' })).toHaveCount(0);
  });

  expect(problems).toEqual([]);
});

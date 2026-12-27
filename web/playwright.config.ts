import { randomUUID } from 'node:crypto';
import { mkdtempSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { defineConfig } from '@playwright/test';

const port = 8471;
const configuration = process.env.CONFIGURATION ?? 'Debug';

// The configuration is loaded again by the process that runs the tests, which must see the same values.
process.env.SECUVARA_DATA_DIRECTORY ??= join(mkdtempSync(join(tmpdir(), 'secuvara-e2e-')), 'data');
process.env.SECUVARA_IPC_ENDPOINT ??=
  process.platform === 'win32'
    ? `secuvara-e2e-${randomUUID()}`
    : join(mkdtempSync(join(tmpdir(), 'scv-')), 'ipc', 'server.sock');
process.env.SECUVARA_CONFIG = join(process.env.SECUVARA_DATA_DIRECTORY, 'missing.json');
process.env.SECUVARA_PANEL__PORT = `${port}`;
process.env.SECUVARA_SENSORS__ADDRESS = '127.0.0.1';
process.env.SECUVARA_SENSORS__PORT = `${port + 1}`;
process.env.SECUVARA_DEVICES__ADDRESS = '127.0.0.1';
process.env.SECUVARA_DEVICES__PORT = `${port + 2}`;
process.env.SECUVARA_DEVICES__FROM__0__ADDRESS = '127.0.0.1';
process.env.SECUVARA_DEVICES__FROM__0__NAME = 'router-1';

export default defineConfig({
  testDir: 'e2e',
  outputDir: 'node_modules/.playwright',
  timeout: 300_000,
  forbidOnly: !!process.env.CI,
  // The first one shows failures without the log.
  reporter: process.env.CI ? [['github'], ['list']] : 'list',
  use: {
    baseURL: `http://127.0.0.1:${port}`,
    channel: process.env.BROWSER_CHANNEL,
    locale: 'en-US',
    trace: 'retain-on-failure',
  },
  webServer: {
    command: `dotnet ../src/Secuvara.Server/bin/${configuration}/net10.0/secuvara-server.dll`,
    url: `http://127.0.0.1:${port}/api/session`,
  },
});

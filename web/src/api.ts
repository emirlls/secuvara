import { useCallback, useEffect, useRef, useState } from 'react';

export type Severity = 'low' | 'medium' | 'high' | 'critical';
export type Confidence = 'low' | 'medium' | 'high';
export type Status = 'new' | 'investigating' | 'resolved' | 'falsePositive';
export type Stage = 'none' | 'reconnaissance' | 'accessAttempt' | 'access' | 'persistence' | 'impact';
export type Outcome = 'unknown' | 'attempted' | 'likelySucceeded' | 'confirmed';
export type Role = 'viewer' | 'analyst' | 'administrator';
export type Theme = 'system' | 'light' | 'dark';
export type Permission =
  | 'viewIncidents'
  | 'viewEvidence'
  | 'handleIncidents'
  | 'approveGateways'
  | 'manageExceptions'
  | 'blockAddresses'
  | 'exportReports'
  | 'managePentests'
  | 'manageSettings'
  | 'manageUsers'
  | 'manageSensors'
  | 'viewAudit';

export interface Session {
  state: 'setupRequired' | 'signedOut' | 'mfaSetupRequired' | 'signedIn';
  language: 'en' | 'tr';
  theme: Theme;
  /** Whether everything it shows is invented. */
  isDemo: boolean;
  user: SessionUser | null;
}

export interface SessionUser {
  id: string;
  name: string;
  role: Role;
  isMfaEnabled: boolean;
  language: 'en' | 'tr' | null;
  theme: Theme | null;
  permissions: Permission[];
}

export interface IncidentRow {
  id: number;
  title: string;
  status: Status;
  /** The user who takes care of it, or null for nobody. */
  assignee: string | null;
  severity: Severity;
  stage: Stage;
  outcome: Outcome;
  sourceIp: string | null;
  host: string;
  firstSeenAt: string;
  lastSeenAt: string;
  /** The name of the authorized test it belongs to, or null for a real attack. */
  pentest: string | null;
}

/** Something a rule found, as short as the live page shows it. */
export interface RecentAlert {
  id: string;
  incidentId: number;
  title: string;
  severity: Severity;
  sourceIp: string | null;
  host: string;
  lastEventAt: string;
  /** The name of the authorized test it belongs to, or null for a real attack. */
  pentest: string | null;
}

export interface IncidentList {
  incidents: IncidentRow[];
  total: number;
  pageSize: number;
}

export interface Evidence {
  occurredAt: string;
  type: string;
  source: string;
  user: string | null;
  excerpt: string | null;
}

export interface Alert {
  id: string;
  ruleId: string;
  host: string;
  title: string;
  description: string;
  advice: string[];
  mitreTechniques: string[];
  stage: Stage;
  severity: Severity;
  confidence: Confidence;
  eventCount: number;
  firstEventAt: string;
  lastEventAt: string;
  evidence: Evidence[] | null;
}

export interface Activity {
  id: number;
  at: string;
  author: string;
  status: Status | null;
  /** Who takes care of it since then, empty for nobody, or null for no change. */
  assignee: string | null;
  note: string | null;
}

export interface IncidentDetails {
  incident: IncidentRow;
  /** The threat lists on which its source is now. */
  threatLists: string[];
  alerts: Alert[];
  activities: Activity[];
  related: IncidentRow[];
}

export interface Coverage {
  /** The machine of the server first. */
  machines: Machine[];
  /** Whether other machines can join. */
  isListening: boolean;
  devices: Device[];
}

/** A router or firewall that may send messages. */
export interface Device {
  name: string;
  address: string;
  /** Null when it has not sent anything since the server started. */
  lastMessageAt: string | null;
  /** Whether the server could open the port. */
  canArrive: boolean;
}

export interface Machine {
  id: number;
  name: string;
  isLocal: boolean;
  sensor: 'neverConnected' | 'connected' | 'lost';
  version: string | null;
  lastSeenAt: string | null;
  /** By how many seconds its clock is wrong, or null when it is right. */
  clockDifference: number | null;
  sources: { name: string; state: 'starting' | 'working' | 'permissionDenied' | 'notFound' | 'failed' | 'notConfigured' | 'turnedOff' }[];
}

export interface JoinCode {
  code: string;
  port: number;
  validMinutes: number;
}

/** How many incidents got as far as each stage, and no further. */
export type StageCounts = Record<Stage, number>;

export interface NamedCount {
  name: string;
  count: number;
}

export interface Trends {
  /** Every day of the period, oldest first. */
  days: { date: string; outside: number; inside: number }[];
  incidents: number;
  /** Null when the incidents of the days before are no longer stored. */
  previousIncidents: number | null;
  inside: number;
  falseAlarms: number;
  authorizedTests: number;
  sourceCount: number;
  stages: StageCounts;
  rules: NamedCount[];
  sources: NamedCount[];
  hosts: NamedCount[];
}

export type Tactic =
  | 'reconnaissance'
  | 'resourceDevelopment'
  | 'initialAccess'
  | 'execution'
  | 'persistence'
  | 'privilegeEscalation'
  | 'stealth'
  | 'defenseImpairment'
  | 'credentialAccess'
  | 'discovery'
  | 'lateralMovement'
  | 'collection'
  | 'commandAndControl'
  | 'exfiltration'
  | 'impact';

export interface AttackMap {
  /** The version of MITRE ATT&CK. */
  version: string;
  /** All of them, in the order of the matrix. */
  tactics: { tactic: Tactic; techniques: Technique[] }[];
}

/** A technique that at least one rule looks for, even if it is turned off. */
export interface Technique {
  id: string;
  name: string;
  rules: { id: string; title: string; isEnabled: boolean }[];
  /** Without false alarms and authorized tests. */
  incidents: number;
}

export interface Overview {
  open: { severity: Severity; count: number }[];
  failedLogins: { hour: string; count: number }[];
  /** Incidents that started in the last 24 hours. */
  started: number;
  /** How far the open incidents got. */
  stages: StageCounts;
  latest: IncidentRow[];
  coverage: Coverage;
  /** Mails that could not be sent so far. */
  delayedMails: number;
  /** Webhooks that could not be reached at the last attempt. */
  failingWebhooks: number;
  /** Threat lists that could not be updated at the last attempt. */
  failingThreatLists: number;
  /** Null when no newer version is known. */
  newVersion: { version: string; page: string } | null;
}

export interface NetworkDevice {
  sensorId: number;
  /** The machine that sees it, or null when its sensor was revoked. */
  host: string | null;
  interface: string;
  address: string;
  mac: string;
  previousMac: string | null;
  /** Null for a device that is not a gateway. */
  state: 'awaitingApproval' | 'approved' | 'unexpected' | null;
  firstSeenAt: string;
  lastSeenAt: string;
  changedAt: string | null;
}

export interface GatewayApproval {
  sensorId: number;
  host: string | null;
  address: string;
  mac: string;
  approvedBy: string;
  approvedAt: string;
}

export interface Network {
  devices: NetworkDevice[];
  approvals: GatewayApproval[];
}

export interface Pentest {
  id: number;
  name: string;
  startsAt: string;
  endsAt: string;
  sources: string[];
  authorizedBy: string;
}

export const attackKinds = [
  'portScan',
  'passwordGuessing',
  'webScan',
  'sqlInjection',
  'pathTraversal',
  'sensitiveFile',
  'fileUpload',
  'commandExecution',
  'newAdministrator',
  'autostart',
  'gatewaySpoofing',
  'logClearing',
  'other',
] as const;

export type AttackKind = (typeof attackKinds)[number];

export interface PentestAction {
  id: number;
  startedAt: string;
  endedAt: string;
  kind: AttackKind;
  description: string;
  outcome: 'detected' | 'onlyOthers' | 'missed' | 'waiting';
  /** A likely reason why it was not detected, or null when none is known. */
  reason: 'noRule' | 'ruleOff' | 'sourceOff' | 'excepted' | 'dataDeleted' | null;
  basis: { incidentId: number; ruleId: string }[];
}

export interface PentestDetails {
  pentest: Pentest;
  actions: PentestAction[];
}

export interface SelfTest {
  /** Null when there has never been one. */
  test: {
    startedAt: string;
    startedBy: string;
    checks: {
      kind: 'login' | 'website';
      outcome: 'waiting' | 'noticed' | 'missed' | 'nothingToTest' | 'failed';
      source: string | null;
      ruleIds: string[];
    }[];
  } | null;
}

export interface Rule {
  id: string;
  title: string;
  description: string;
  severity: Severity;
  mitreTechniques: string[];
  isEnabled: boolean;
  /** Null for a rule that does not count. */
  threshold: Threshold | null;
  originalThreshold: Threshold | null;
  exceptions: number;
}

export interface Threshold {
  count: number;
  minutes: number;
}

export interface RuleException {
  id: number;
  ruleId: string;
  source: string | null;
  user: string | null;
  target: string | null;
  reason: string;
  createdBy: string;
  createdAt: string;
  expiresAt: string | null;
  isActive: boolean;
}

export interface Settings {
  version: number;
  settings: { key: string; value: string; allowed: string }[];
  startup: { address: string; port: number; usesHttps: boolean };
  storage: { usedBytes: number; limitBytes: number };
}

export type DetailLevel = 'summary' | 'technical';

export interface Recipient {
  address: string;
  name: string;
  language: 'en' | 'tr';
  /** Null for somebody who only wants reports. */
  immediateFrom: Severity | null;
  digest: 'never' | 'daily' | 'weekly';
  detail: DetailLevel;
}

export interface BlockedAddress {
  address: string;
  /** The incident that was the reason, if there was one. */
  incidentId: number | null;
  createdBy: string;
  createdAt: string;
  expiresAt: string;
  /** The machines that refuse the address right now. */
  machines: string[];
}

export interface Blocks {
  /** Whether attacks on logins are blocked without a person. */
  isAutomatic: boolean;
  machines: {
    name: string;
    sensor: Machine['sensor'];
    state: 'notAllowed' | 'working' | 'noFirewall' | 'failed';
  }[];
  blocks: BlockedAddress[];
}

export interface ThreatList {
  name: string;
  /** Without its query, which may contain a key. */
  address: string;
  entries: number;
  /** When the copy in use was downloaded, or null when there is none. */
  updatedAt: string | null;
  /** Null when the last download worked. */
  failure: 'unreachable' | 'certificateRefused' | 'refused' | 'tooLarge' | 'notAList' | null;
  failureDetail: string | null;
}

export interface Webhook {
  name: string;
  kind: 'slack' | 'teams' | 'discord' | 'generic';
  /** The part of the address that is not secret. */
  host: string;
  language: 'en' | 'tr';
  immediateFrom: Severity;
  detail: DetailLevel;
  lastSentAt: string | null;
  /** Null unless the last attempt failed. */
  failure: WebhookFailure | null;
  failureDetail: string | null;
}

export type WebhookFailure = 'addressMissing' | 'unreachable' | 'certificateRefused' | 'refused' | 'demo';

export type MailFailure =
  | 'passwordMissing'
  | 'passwordNeedsEncryption'
  | 'unreachable'
  | 'certificateRefused'
  | 'encryptionUnavailable'
  | 'signInRefused'
  | 'senderRefused'
  | 'recipientRefused'
  | 'messageRefused'
  | 'demo';

export interface MailRow {
  id: string;
  recipientAddress: string;
  subject: string;
  state: 'waiting' | 'sent' | 'failed';
  attempts: number;
  createdAtUtc: string;
  failure: MailFailure | null;
  failureDetail: string | null;
}

export interface Mail {
  isConfigured: boolean;
  hasPassword: boolean;
  isEncrypted: boolean;
  recipients: Recipient[];
  mails: MailRow[];
}

/** What a report says. The server makes files and mails from the same content. */
export interface ReportDocument {
  title: string;
  language: string;
  blocks: ReportBlock[];
}

export type ReportBlock =
  | { type: 'heading'; text: string }
  | { type: 'paragraph'; text: string; isWarning: boolean }
  | { type: 'bullets'; items: string[] }
  | { type: 'table'; headers: string[]; rows: string[][] }
  | { type: 'link'; text: string; address: string };

export interface User {
  id: string;
  name: string;
  role: Role;
  isEnabled: boolean;
  isMfaEnabled: boolean;
}

export interface AuditEntry {
  id: number;
  atUtc: string;
  actor: string;
  action: string;
  target: string | null;
  before: string | null;
  after: string | null;
}

export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    /** What the error is about, such as the number of a line. */
    readonly detail?: string,
  ) {
    super(code);
  }
}

/** Tells the app that the session has ended. */
export const sessionEnded = new EventTarget();

export async function send<T = void>(method: string, path: string, body?: unknown): Promise<T> {
  let response: Response;

  try {
    response = await fetch(`/api${path}`, {
      method,
      headers: { 'X-Secuvara-Panel': '1', ...(body === undefined ? {} : { 'Content-Type': 'application/json' }) },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new ApiError(0, 'unreachable');
  }

  const text = await response.text();
  const content: unknown = response.headers.get('Content-Type')?.includes('json') && text ? JSON.parse(text) : undefined;

  if (response.ok) {
    return content as T;
  }

  if (response.status === 401 && path !== '/session') {
    sessionEnded.dispatchEvent(new Event('ended'));
  }

  const { error: code, detail } = (content ?? {}) as { error?: string; detail?: string };
  throw new ApiError(response.status, response.status === 429 ? 'tooMany' : (code ?? 'unexpected'), detail);
}

export interface Loaded<T> {
  data?: T;
  error?: ApiError;
  reload: () => Promise<void>;
}

/** Loads something, and again whenever the path changes or the interval has passed. */
export function useApi<T>(path: string, refreshSeconds?: number): Loaded<T> {
  const [result, setResult] = useState<{ path: string; data?: T; error?: ApiError }>({ path });
  const latest = useRef(0);

  const reload = useCallback(async () => {
    const request = ++latest.current;
    let next: typeof result;

    try {
      next = { path, data: await send<T>('GET', path) };
    } catch (error) {
      next = { path, error: error instanceof ApiError ? error : new ApiError(0, 'unexpected') };
    }

    // An older answer may arrive after a newer one.
    if (request === latest.current) {
      setResult(next);
    }
  }, [path]);

  useEffect(() => {
    void reload();

    if (!refreshSeconds) {
      return;
    }

    const timer = setInterval(() => void reload(), refreshSeconds * 1000);
    return () => clearInterval(timer);
  }, [reload, refreshSeconds]);

  return result.path === path ? { data: result.data, error: result.error, reload } : { reload };
}

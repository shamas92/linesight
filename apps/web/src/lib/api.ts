import { createDemoDashboard } from './demoData';
import type {
  AuthUser,
  DashboardData,
  DashboardFilters,
  DashboardResult,
  LoginResponse,
  ProcessAlert,
  Role,
} from './types';

const API_BASE_URL = import.meta.env.VITE_API_BASE_URL ?? '/api';
const REQUEST_TIMEOUT_MS = 3500;

export const ACCESS_TOKEN_KEY = 'processlens.accessToken';
export const DEMO_USER_KEY = 'processlens.demoUser';

/** Error carrying the HTTP status so callers can react to 401s. */
export class ApiError extends Error {
  readonly status: number;

  constructor(message: string, status: number) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
  }
}

export function isUnauthorized(error: unknown): boolean {
  return error instanceof ApiError && error.status === 401;
}

// --- Token / demo-user storage -------------------------------------------------

export function getAccessToken(): string | null {
  try {
    return window.localStorage.getItem(ACCESS_TOKEN_KEY);
  } catch {
    return null;
  }
}

export function setAccessToken(token: string): void {
  try {
    window.localStorage.setItem(ACCESS_TOKEN_KEY, token);
  } catch {
    // Storage unavailable (private mode etc.); session simply won't persist.
  }
}

export function clearAccessToken(): void {
  try {
    window.localStorage.removeItem(ACCESS_TOKEN_KEY);
  } catch {
    // Ignore: nothing else we can do.
  }
}

function isRole(value: unknown): value is Role {
  return value === 'Viewer' || value === 'Operator' || value === 'Admin';
}

export function getDemoUser(): AuthUser | null {
  try {
    const raw = window.localStorage.getItem(DEMO_USER_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as Partial<AuthUser>;
    if (typeof parsed.username !== 'string' || !parsed.username || !isRole(parsed.role)) {
      return null;
    }
    return {
      username: parsed.username,
      role: parsed.role,
      authEnabled: parsed.authEnabled === true,
      demo: true,
    };
  } catch {
    return null;
  }
}

export function setDemoUser(user: AuthUser): void {
  try {
    window.localStorage.setItem(
      DEMO_USER_KEY,
      JSON.stringify({ username: user.username, role: user.role, authEnabled: user.authEnabled }),
    );
  } catch {
    // Ignore storage failures; the in-memory state still applies.
  }
}

export function clearDemoUser(): void {
  try {
    window.localStorage.removeItem(DEMO_USER_KEY);
  } catch {
    // Ignore.
  }
}

function authHeaders(extra: Record<string, string> = {}): Record<string, string> {
  const token = getAccessToken();
  return token ? { ...extra, Authorization: `Bearer ${token}` } : extra;
}

// --- Auth endpoints -------------------------------------------------------------

export async function login(username: string, password: string): Promise<LoginResponse> {
  const response = await fetch(`${API_BASE_URL}/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
    body: JSON.stringify({ username, password }),
  });
  if (!response.ok) {
    throw new ApiError(
      response.status === 401
        ? 'Sign-in failed: invalid username or password.'
        : `Sign-in failed with HTTP ${response.status}.`,
      response.status,
    );
  }
  return (await response.json()) as LoginResponse;
}

export async function fetchMe(): Promise<AuthUser> {
  const response = await fetch(`${API_BASE_URL}/auth/me`, {
    headers: authHeaders({ Accept: 'application/json' }),
  });
  if (!response.ok) {
    throw new ApiError(`Session check failed with HTTP ${response.status}.`, response.status);
  }
  const payload = (await response.json()) as AuthUser;
  return { authEnabled: payload.authEnabled === true, username: payload.username, role: payload.role };
}

// --- Dashboard ------------------------------------------------------------------

function isDashboardData(value: unknown): value is DashboardData {
  if (!value || typeof value !== 'object') return false;
  const candidate = value as Partial<DashboardData>;
  return (
    candidate.synthetic === true &&
    Array.isArray(candidate.equipment) &&
    Array.isArray(candidate.measurements) &&
    Array.isArray(candidate.alerts) &&
    (candidate.lots === undefined || Array.isArray(candidate.lots)) &&
    (candidate.auditEvents === undefined || Array.isArray(candidate.auditEvents)) &&
    typeof candidate.controlLimits === 'object' &&
    candidate.controlLimits !== null
  );
}

function normalizeDashboard(data: DashboardData): DashboardData {
  return {
    ...data,
    lots: data.lots ?? [],
    auditEvents: data.auditEvents ?? [],
  };
}

export async function fetchDashboard(filters: DashboardFilters): Promise<DashboardResult> {
  const params = new URLSearchParams({
    equipmentId: filters.equipmentId,
    lotId: filters.lotId,
    scenario: filters.scenario,
    recipe: filters.recipe,
    shift: filters.shift,
  });
  const controller = new AbortController();
  const timeout = window.setTimeout(() => controller.abort(), REQUEST_TIMEOUT_MS);

  try {
    const response = await fetch(`${API_BASE_URL}/dashboard?${params.toString()}`, {
      headers: authHeaders({ Accept: 'application/json' }),
      signal: controller.signal,
    });
    if (!response.ok) {
      throw new ApiError(`Dashboard API returned HTTP ${response.status}`, response.status);
    }
    const payload: unknown = await response.json();
    if (!isDashboardData(payload)) {
      throw new Error('Dashboard API returned an unexpected payload');
    }
    return { data: normalizeDashboard(payload), source: 'api' };
  } catch (error) {
    const reason = error instanceof Error ? error.message : 'Dashboard API unavailable';
    return {
      data: createDemoDashboard(filters),
      source: 'demo-fallback',
      warning: `${reason === 'Failed to fetch' ? 'Live API unavailable' : reason}. Showing built-in synthetic demo data.`,
      unauthorized: isUnauthorized(error),
    };
  } finally {
    window.clearTimeout(timeout);
  }
}

export async function acknowledgeAlert(
  alertId: string,
  actor: string,
  comment: string,
): Promise<ProcessAlert> {
  const response = await fetch(
    `${API_BASE_URL}/alerts/${encodeURIComponent(alertId)}/acknowledge`,
    {
      method: 'POST',
      headers: authHeaders({ 'Content-Type': 'application/json', Accept: 'application/json' }),
      body: JSON.stringify({ actor, comment }),
    },
  );
  if (!response.ok) {
    throw new ApiError(
      response.status === 401
        ? 'Your session has expired. Please sign in again.'
        : response.status === 403
          ? 'Operator role required to acknowledge alerts.'
          : `Acknowledge request failed with HTTP ${response.status}`,
      response.status,
    );
  }
  return (await response.json()) as ProcessAlert;
}

// --- Exports --------------------------------------------------------------------

export type ExportFormat = 'csv' | 'json' | 'knime';

export function exportUrl(format: ExportFormat): string {
  // Dashboard filters use equipment/lot codes, while the export endpoint is
  // keyed by GUIDs, so API exports are unfiltered (latest 500 measurements).
  return `${API_BASE_URL}/exports/measurements?format=${format}&take=500`;
}

const EXPORT_FILENAMES: Record<ExportFormat, string> = {
  csv: 'processlens-measurements.csv',
  json: 'processlens-measurements.json',
  knime: 'processlens-knime.csv',
};

function filenameFromDisposition(header: string | null, fallback: string): string {
  if (!header) return fallback;
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(header);
  return match ? decodeURIComponent(match[1]) : fallback;
}

/**
 * Download an export from the API. Plain links cannot send an Authorization
 * header, so with a stored token the file is fetched as a blob; without a
 * token this keeps the plain-link behaviour.
 */
export async function downloadExport(format: ExportFormat): Promise<void> {
  const token = getAccessToken();
  if (!token) {
    const link = document.createElement('a');
    link.href = exportUrl(format);
    link.download = EXPORT_FILENAMES[format];
    document.body.appendChild(link);
    link.click();
    link.remove();
    return;
  }

  const response = await fetch(exportUrl(format), {
    headers: { Authorization: `Bearer ${token}` },
  });
  if (!response.ok) {
    throw new ApiError(
      response.status === 401
        ? 'Your session has expired. Please sign in again.'
        : `Export failed with HTTP ${response.status}.`,
      response.status,
    );
  }
  const blob = await response.blob();
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = filenameFromDisposition(
    response.headers.get('Content-Disposition'),
    EXPORT_FILENAMES[format],
  );
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
}

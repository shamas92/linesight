import { createDemoDashboard } from './demoData';
import type {
  DashboardData,
  DashboardFilters,
  DashboardResult,
  ProcessAlert,
} from './types';

const API_BASE_URL = import.meta.env.VITE_API_BASE_URL ?? '/api';
const REQUEST_TIMEOUT_MS = 3500;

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
      headers: { Accept: 'application/json' },
      signal: controller.signal,
    });
    if (!response.ok) {
      throw new Error(`Dashboard API returned HTTP ${response.status}`);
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
      warning: `${reason}. Showing built-in synthetic demo data.`,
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
      headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
      body: JSON.stringify({ actor, comment }),
    },
  );
  if (!response.ok) {
    throw new Error(`Acknowledge request failed with HTTP ${response.status}`);
  }
  return (await response.json()) as ProcessAlert;
}

export type ExportFormat = 'csv' | 'json' | 'knime';

export function exportUrl(format: ExportFormat): string {
  // Dashboard filters use equipment/lot codes, while the export endpoint is
  // keyed by GUIDs, so API exports are unfiltered (latest 500 measurements).
  return `${API_BASE_URL}/exports/measurements?format=${format}&take=500`;
}

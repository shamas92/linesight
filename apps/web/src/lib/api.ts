import { createDemoDashboard } from './demoData';
import type { DashboardData, DashboardFilters, DashboardResult } from './types';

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
    typeof candidate.controlLimits === 'object' &&
    candidate.controlLimits !== null
  );
}

export async function fetchDashboard(filters: DashboardFilters): Promise<DashboardResult> {
  const params = new URLSearchParams({
    equipmentId: filters.equipmentId,
    lotId: filters.lotId,
    scenario: filters.scenario,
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
    return { data: payload, source: 'api' };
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

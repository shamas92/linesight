import { useEffect, useMemo, useRef, useState } from 'react';
import { SpcChart } from './components/SpcChart';
import { SecomPanel } from './components/SecomPanel';
import secomSummary from './lib/secom-summary.json';
import type { SecomSummary } from './lib/types';
import {
  acknowledgeAlert,
  clearAccessToken,
  clearDemoUser,
  downloadExport,
  fetchDashboard,
  fetchMe,
  fetchSecom,
  getAccessToken,
  getDemoUser,
  isUnauthorized,
  login,
  setAccessToken,
  setDemoUser,
  type ExportFormat,
} from './lib/api';
import { createDemoDashboard } from './lib/demoData';
import type {
  AuditEvent,
  AuthUser,
  DashboardFilters,
  DashboardResult,
  Measurement,
  ProcessAlert,
  Scenario,
} from './lib/types';

const scenarios: Array<{ value: Scenario; label: string; description: string }> = [
  { value: 'normal', label: 'Normal', description: 'Stable process variation' },
  { value: 'drift', label: 'Drift', description: 'Gradual upward trend' },
  { value: 'spike', label: 'Spike', description: 'Out-of-control excursion' },
  { value: 'missing-data', label: 'Missing data', description: 'Gaps in the stream' },
];

const shifts = [
  { value: 'early', label: 'Early' },
  { value: 'late', label: 'Late' },
  { value: 'night', label: 'Night' },
];

const GUID_PATTERN =
  /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;

const demoCatalogue = createDemoDashboard({
  equipmentId: 'all',
  lotId: 'all',
  scenario: 'normal',
  recipe: 'all',
  shift: 'all',
});
const allEquipment = demoCatalogue.equipment;
const allLots = [...new Set(allEquipment.map((item) => item.lotId))];

interface LocalAcknowledgement {
  acknowledgedBy: string;
  acknowledgementComment: string;
}

function csvCell(value: string | number | boolean | null): string {
  if (value === null) return '';
  const text = String(value);
  return /[",\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
}

function downloadBlob(filename: string, content: string, type: string) {
  const url = URL.createObjectURL(new Blob([content], { type }));
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
}

function formatAuditTime(timestamp: string): string {
  const parsed = new Date(timestamp);
  return Number.isNaN(parsed.getTime()) ? timestamp : parsed.toLocaleString();
}

function formatClock(timestamp: string): string {
  return new Intl.DateTimeFormat('en-GB', {
    hour: '2-digit',
    minute: '2-digit',
    timeZone: 'Europe/Berlin',
  }).format(new Date(timestamp));
}

function berlinMinutes(timestamp: string): number {
  const parts = new Intl.DateTimeFormat('en-GB', {
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
    timeZone: 'Europe/Berlin',
  }).formatToParts(new Date(timestamp));
  const hour = Number(parts.find((part) => part.type === 'hour')?.value ?? 0);
  const minute = Number(parts.find((part) => part.type === 'minute')?.value ?? 0);
  return hour * 60 + minute;
}

function alertMinutes(detectedAt: string): number | null {
  const match = /(\d{1,2}):(\d{2})/.exec(detectedAt);
  return match ? Number(match[1]) * 60 + Number(match[2]) : null;
}

const LIVE_POINT_CAP = 240;

function prefersReducedMotion(): boolean {
  try {
    return window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  } catch {
    return false;
  }
}

export default function App() {
  const [mode, setMode] = useState<'demo' | 'real'>('demo');
  const [secom, setSecom] = useState<SecomSummary>(secomSummary as SecomSummary);
  useEffect(() => {
    if (mode !== 'real') return;
    let cancelled = false;
    void fetchSecom().then((fresh) => {
      if (!cancelled && fresh) setSecom(fresh);
    });
    return () => { cancelled = true; };
  }, [mode]);
  const [filters, setFilters] = useState<DashboardFilters>({
    equipmentId: 'all',
    lotId: 'all',
    scenario: 'normal',
    recipe: 'all',
    shift: 'all',
  });
  const [result, setResult] = useState<DashboardResult>(() => ({
    data: createDemoDashboard(filters),
    source: 'demo-fallback',
  }));
  const [loading, setLoading] = useState(true);
  const [knownRecipes, setKnownRecipes] = useState<string[]>(() =>
    [...new Set(allEquipment.map((item) => item.recipe))].sort(),
  );
  const [localAcks, setLocalAcks] = useState<Record<string, LocalAcknowledgement>>({});
  const [localAuditEvents, setLocalAuditEvents] = useState<AuditEvent[]>([]);
  const [ackTarget, setAckTarget] = useState<ProcessAlert | null>(null);
  const [ackActor, setAckActor] = useState('Operator');
  const [ackComment, setAckComment] = useState('');
  const [ackSubmitting, setAckSubmitting] = useState(false);
  const [ackError, setAckError] = useState<string | null>(null);
  const [ackNotice, setAckNotice] = useState<string | null>(null);
  const [authUser, setAuthUser] = useState<AuthUser | null>(() => getDemoUser());
  const [hasToken, setHasToken] = useState<boolean>(() => getAccessToken() !== null);
  const [showLogin, setShowLogin] = useState(false);
  const [loginUsername, setLoginUsername] = useState('');
  const [loginPassword, setLoginPassword] = useState('');
  const [loginSubmitting, setLoginSubmitting] = useState(false);
  const [authError, setAuthError] = useState<string | null>(null);
  const [authNotice, setAuthNotice] = useState<string | null>(null);
  const [authVersion, setAuthVersion] = useState(0);
  const [live, setLive] = useState<boolean>(() => !prefersReducedMotion());
  const [lastUpdatedAt, setLastUpdatedAt] = useState<number>(() => Date.now());
  const [nowTick, setNowTick] = useState<number>(() => Date.now());
  const [liveMeasurements, setLiveMeasurements] = useState<Measurement[]>([]);
  const [liveAlerts, setLiveAlerts] = useState<ProcessAlert[]>([]);
  const [liveStatus, setLiveStatus] = useState<Record<string, string>>({});
  const [detailAlertId, setDetailAlertId] = useState<string | null>(null);
  const tickCountRef = useRef(0);
  const detailTriggerRef = useRef<HTMLElement | null>(null);
  const detailCloseRef = useRef<HTMLButtonElement | null>(null);

  const signedInViaApi = authUser !== null && !authUser.demo && hasToken;
  const canAcknowledge = authUser === null || authUser.role !== 'Viewer';

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    fetchDashboard(filters).then((nextResult) => {
      if (cancelled) return;
      setResult(nextResult);
      setLiveMeasurements([]);
      setLiveAlerts([]);
      setLiveStatus({});
      tickCountRef.current = 0;
      setLastUpdatedAt(Date.now());
      setLoading(false);
      if (nextResult.unauthorized && getAccessToken() !== null) {
        clearAccessToken();
        setHasToken(false);
        setAuthUser((current) => (current?.demo ? current : null));
        setShowLogin(true);
        setAuthNotice('Your session has expired. Please sign in again.');
      } else if (nextResult.unauthorized) {
        setAuthNotice('Sign in to see live data. Demo data is shown for now.');
      }
    });
    return () => {
      cancelled = true;
    };
  }, [filters, authVersion]);

  // Restore an API session from a stored token on first load.
  useEffect(() => {
    if (getAccessToken() === null) return;
    let cancelled = false;
    fetchMe()
      .then((me) => {
        if (cancelled) return;
        clearDemoUser();
        setAuthUser(me);
        setHasToken(true);
      })
      .catch((error: unknown) => {
        if (cancelled) return;
        if (isUnauthorized(error)) {
          clearAccessToken();
          setHasToken(false);
          setAuthUser((current) => (current?.demo ? current : null));
          setShowLogin(true);
          setAuthNotice('Your session has expired. Please sign in again.');
        }
        // Network failure: keep any local demo identity and demo fallback data.
      });
    return () => {
      cancelled = true;
    };
  }, []);

  useEffect(() => {
    setKnownRecipes((current) => {
      const merged = [...new Set([...current, ...result.data.equipment.map((i) => i.recipe)])].sort();
      return merged.length === current.length ? current : merged;
    });
  }, [result.data.equipment]);

  const data = useMemo(() => {
    const isDemo = result.source === 'demo-fallback';
    const measurements = isDemo
      ? [...result.data.measurements, ...liveMeasurements].slice(-LIVE_POINT_CAP)
      : result.data.measurements;
    const equipment = isDemo
      ? result.data.equipment.map((item) =>
          liveStatus[item.id]
            ? {
                ...item,
                lastSeen: 'just now',
                status: liveStatus[item.id] as typeof item.status,
              }
            : item,
        )
      : result.data.equipment;
    const alerts = [...(isDemo ? liveAlerts : []), ...result.data.alerts].map((alert) => {
      const local = localAcks[alert.id];
      if (!local || alert.acknowledged) return alert;
      return {
        ...alert,
        acknowledged: true,
        acknowledgedBy: local.acknowledgedBy,
        acknowledgementComment: local.acknowledgementComment,
      };
    });
    const seen = new Set<string>();
    const auditEvents = [...localAuditEvents, ...result.data.auditEvents].filter((event) => {
      if (seen.has(event.id)) return false;
      seen.add(event.id);
      return true;
    });
    return { ...result.data, equipment, measurements, alerts, auditEvents };
  }, [result.data, result.source, localAcks, localAuditEvents, liveMeasurements, liveAlerts, liveStatus]);

  const dataRef = useRef(data);
  dataRef.current = data;
  const filtersRef = useRef(filters);
  filtersRef.current = filters;

  // "Updated Xs ago" clock.
  useEffect(() => {
    const timer = window.setInterval(() => setNowTick(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, []);

  // Demo mode: add one new demo point every few seconds while live.
  useEffect(() => {
    if (!live || result.source !== 'demo-fallback') return;
    const timer = window.setInterval(() => {
      if (document.hidden) return;
      const current = dataRef.current;
      if (current.equipment.length === 0) return;
      tickCountRef.current += 1;
      const tick = tickCountRef.current;
      const scenario = filtersRef.current.scenario;
      const target =
        filtersRef.current.equipmentId !== 'all'
          ? (current.equipment.find((item) => item.id === filtersRef.current.equipmentId) ??
            current.equipment[0])
          : current.equipment[(tick - 1) % current.equipment.length];
      const ownPoints = current.measurements.filter((m) => m.equipmentId === target.id);
      const lastOwn = [...ownPoints].reverse().find((m) => m.value !== null);
      const lastAny = current.measurements[current.measurements.length - 1];
      const baseTime = lastAny ? new Date(lastAny.timestamp).getTime() : Date.now();
      const timestamp = new Date(baseTime + 15 * 60_000).toISOString();
      const { centerLine, upperControlLimit, lowerControlLimit } = current.controlLimits;
      const offset = lastOwn?.value !== undefined && lastOwn?.value !== null
        ? Math.max(-1.2, Math.min(1.2, lastOwn.value - centerLine))
        : 0;
      // Small deterministic wiggle so the demo is repeatable.
      const wiggle = Math.sin(tick * 1.7) * 0.35 + Math.cos(tick * 0.9) * 0.2;
      let value: number | null;
      if (scenario === 'missing-data' && tick % 4 === 0) {
        value = null;
      } else if (scenario === 'drift') {
        value = Number(((lastOwn?.value ?? centerLine + offset) + 0.14 + wiggle * 0.3).toFixed(2));
      } else if (scenario === 'spike' && tick % 6 === 0) {
        value = Number((upperControlLimit + 0.9 + Math.abs(wiggle)).toFixed(2));
      } else {
        value = Number((centerLine + offset * 0.6 + wiggle).toFixed(2));
      }
      const point: Measurement = {
        timestamp,
        value,
        lotId: target.lotId,
        equipmentId: target.id,
      };
      setLiveMeasurements((points) => [...points, point].slice(-LIVE_POINT_CAP));
      const outside =
        value !== null && (value > upperControlLimit || value < lowerControlLimit);
      setLiveStatus((status) => ({
        ...status,
        [target.id]: outside ? 'alarm' : target.status === 'alarm' ? 'warning' : target.status,
      }));
      if (outside) {
        setLiveAlerts((alerts) => {
          const recentForTool = alerts.some(
            (alert) => alert.equipmentId === target.id && !alert.acknowledged,
          );
          if (recentForTool) return alerts;
          return [
            {
              id: `AL-LIVE-${tick}`,
              severity: 'critical' as const,
              equipmentId: target.id,
              lotId: target.lotId,
              rule: 'Safe limit',
              message:
                value !== null && value > upperControlLimit
                  ? 'A new measurement went above the safe limit.'
                  : 'A new measurement went below the safe limit.',
              detectedAt: `${formatClock(timestamp)} CET`,
              acknowledged: false,
            },
            ...alerts,
          ].slice(0, 20);
        });
      }
      setLastUpdatedAt(Date.now());
    }, 3000);
    return () => window.clearInterval(timer);
  }, [live, result.source]);

  // API mode: quietly refresh every few seconds while live.
  useEffect(() => {
    if (!live || result.source !== 'api') return;
    let cancelled = false;
    const timer = window.setInterval(() => {
      if (document.hidden) return;
      void fetchDashboard(filtersRef.current).then((nextResult) => {
        if (cancelled) return;
        if (nextResult.unauthorized) {
          setLive(false);
          if (getAccessToken() !== null) {
            clearAccessToken();
            setHasToken(false);
            setAuthUser((current) => (current?.demo ? current : null));
            setShowLogin(true);
            setAuthNotice('Your session has expired. Please sign in again.');
          }
          return;
        }
        setResult(nextResult);
        setLastUpdatedAt(Date.now());
      });
    }, 5000);
    return () => {
      cancelled = true;
      window.clearInterval(timer);
    };
  }, [live, result.source]);

  const summary = useMemo(() => {
    const activeAlerts = data.alerts.filter((alert) => !alert.acknowledged).length;
    const averageYield =
      data.equipment.length === 0
        ? 0
        : data.equipment.reduce((sum, item) => sum + item.yieldPercent, 0) / data.equipment.length;
    const validMeasurements = data.measurements.filter(
      (measurement) => measurement.value !== null,
    ).length;
    const completeness =
      data.measurements.length === 0 ? 0 : (validMeasurements / data.measurements.length) * 100;
    return { activeAlerts, averageYield, completeness };
  }, [data]);

  const updateFilter = <Key extends keyof DashboardFilters>(key: Key, value: DashboardFilters[Key]) => {
    setFilters((current) => ({ ...current, [key]: value }));
  };

  const isLocalAck = (alert: ProcessAlert) =>
    result.source !== 'api' || alert.id.startsWith('SIM-') || !GUID_PATTERN.test(alert.id);

  const applyLocalAck = (alert: ProcessAlert, actor: string, comment: string) => {
    setLocalAcks((current) => ({
      ...current,
      [alert.id]: { acknowledgedBy: actor, acknowledgementComment: comment },
    }));
    setLocalAuditEvents((current) => [
      {
        id: `AUD-LOCAL-${alert.id}-${Date.now()}`,
        timestamp: new Date().toISOString(),
        actor,
        action: 'Alert marked as seen (demo)',
        entityType: 'Alert',
        entityId: alert.id,
        details: comment || 'Acknowledged locally in demo mode; not sent to the API.',
      },
      ...current,
    ]);
  };

  const enterDemoMode = () => {
    const demoUser: AuthUser = {
      username: 'demo-operator',
      role: 'Operator',
      authEnabled: false,
      demo: true,
    };
    setDemoUser(demoUser);
    setAuthUser(demoUser);
    setShowLogin(false);
    setLoginPassword('');
    setAuthError(null);
    setAuthNotice(
      'You are in demo mode as demo-operator. No real sign-in was used.',
    );
  };

  const submitLogin = async () => {
    if (loginSubmitting) return;
    const username = loginUsername.trim();
    if (!username || !loginPassword) {
      setAuthError('Enter both a username and a password.');
      return;
    }
    setLoginSubmitting(true);
    setAuthError(null);
    setAuthNotice(null);
    try {
      const session = await login(username, loginPassword);
      setAccessToken(session.accessToken);
      setHasToken(true);
      clearDemoUser();
      let me: AuthUser = {
        authEnabled: true,
        username: session.username,
        role: session.role,
      };
      try {
        me = await fetchMe();
      } catch {
        // Login succeeded; keep the identity from the login response.
      }
      setAuthUser(me);
      setShowLogin(false);
      setLoginPassword('');
      setAuthNotice(
        me.authEnabled
          ? `Signed in as ${me.username} (${me.role}).`
          : `Signed in as ${me.username} (${me.role}). Server authentication is disabled.`,
      );
      setAuthVersion((version) => version + 1);
    } catch (error) {
      if (result.source === 'demo-fallback') {
        // API unreachable: fall back to a clearly labelled local demo identity.
        enterDemoMode();
      } else {
        setAuthError(
          error instanceof Error ? error.message : 'Sign-in failed. Try again.',
        );
      }
    } finally {
      setLoginSubmitting(false);
    }
  };

  const signOut = () => {
    clearAccessToken();
    clearDemoUser();
    setHasToken(false);
    setAuthUser(null);
    setAckTarget(null);
    setAuthError(null);
    setAuthNotice('Signed out.');
    setAuthVersion((version) => version + 1);
  };

  const handleSessionExpired = () => {
    clearAccessToken();
    setHasToken(false);
    setAuthUser((current) => (current?.demo ? current : null));
    setShowLogin(true);
    setAuthNotice('Your session has expired. Please sign in again.');
  };

  const submitAcknowledgement = async () => {
    if (!ackTarget || ackSubmitting) return;
    const actor = signedInViaApi && authUser ? authUser.username : ackActor.trim() || 'Operator';
    const comment = ackComment.trim();
    setAckSubmitting(true);
    setAckError(null);
    setAckNotice(null);
    try {
      if (isLocalAck(ackTarget)) {
        applyLocalAck(ackTarget, actor, comment);
        setAckNotice('Saved in this browser only. Nothing was sent to the server.');
      } else {
        await acknowledgeAlert(ackTarget.id, actor, comment);
        const refreshed = await fetchDashboard(filters);
        setResult(refreshed);
        if (refreshed.source !== 'api') {
          applyLocalAck(ackTarget, actor, comment);
        }
        setAckNotice(`Marked as seen by ${actor}.`);
      }
      setAckTarget(null);
      setAckComment('');
    } catch (error) {
      if (isUnauthorized(error)) {
        handleSessionExpired();
        setAckTarget(null);
      }
      setAckError(
        error instanceof Error
          ? `Could not save: ${error.message}`
          : 'Could not save. Try again.',
      );
    } finally {
      setAckSubmitting(false);
    }
  };

  const exportDemo = (format: ExportFormat) => {
    const { metric, unit } = data.controlLimits;
    if (format === 'json') {
      downloadBlob(
        'linesight-measurements.json',
        JSON.stringify(
          {
            synthetic: true,
            exportedAt: new Date().toISOString(),
            metric,
            unit,
            measurements: data.measurements,
          },
          null,
          2,
        ),
        'application/json',
      );
      return;
    }
    const headers =
      format === 'knime'
        ? ['Timestamp', 'Equipment', 'Lot', 'Value', 'Unit', 'Metric', 'Synthetic']
        : ['timestamp', 'equipmentId', 'lotId', 'value', 'unit', 'metric', 'synthetic'];
    const rows = data.measurements.map((m) =>
      [m.timestamp, m.equipmentId, m.lotId, m.value, unit, metric, true].map(csvCell).join(','),
    );
    downloadBlob(
      format === 'knime' ? 'linesight-knime.csv' : 'linesight-measurements.csv',
      [headers.join(','), ...rows].join('\n'),
      'text/csv',
    );
  };

  const handleExport = async (format: ExportFormat) => {
    if (result.source !== 'api') {
      exportDemo(format);
      return;
    }
    try {
      await downloadExport(format);
    } catch (error) {
      if (isUnauthorized(error)) {
        handleSessionExpired();
      } else {
        setAuthError(
          error instanceof Error ? error.message : 'Download failed. Try again.',
        );
      }
    }
  };

  const selectedEquipment =
    filters.equipmentId === 'all'
      ? null
      : (data.equipment.find((item) => item.id === filters.equipmentId) ?? null);
  const selectedLot =
    filters.lotId === 'all' ? null : (data.lots.find((lot) => lot.id === filters.lotId) ?? null);

  const detailAlert = detailAlertId
    ? (data.alerts.find((alert) => alert.id === detailAlertId) ?? null)
    : null;

  const openAlertDetail = (alert: ProcessAlert, trigger?: HTMLElement | null) => {
    detailTriggerRef.current = trigger ?? null;
    setDetailAlertId(alert.id);
  };

  const closeAlertDetail = () => {
    setDetailAlertId(null);
    const trigger = detailTriggerRef.current;
    detailTriggerRef.current = null;
    if (trigger && document.contains(trigger)) trigger.focus();
  };

  useEffect(() => {
    if (!detailAlertId) return;
    detailCloseRef.current?.focus();
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') closeAlertDetail();
    };
    document.addEventListener('keydown', onKeyDown);
    return () => document.removeEventListener('keydown', onKeyDown);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [detailAlertId]);

  const detailNearby = useMemo(() => {
    if (!detailAlert) return [];
    const own = data.measurements.filter((m) => m.equipmentId === detailAlert.equipmentId);
    if (own.length === 0) return [];
    const target = alertMinutes(detailAlert.detectedAt);
    if (target === null) return own.slice(-8);
    let best = 0;
    let bestDiff = Number.POSITIVE_INFINITY;
    own.forEach((measurement, index) => {
      const diff = Math.abs(berlinMinutes(measurement.timestamp) - target);
      if (diff < bestDiff) {
        bestDiff = diff;
        best = index;
      }
    });
    return own.slice(Math.max(0, best - 4), best + 5);
  }, [detailAlert, data.measurements]);

  const detailOtherAlerts = detailAlert
    ? data.alerts.filter(
        (alert) => alert.equipmentId === detailAlert.equipmentId && alert.id !== detailAlert.id,
      )
    : [];

  const startAck = (alert: ProcessAlert) => {
    setAckTarget(alert);
    setAckError(null);
    setAckNotice(null);
    if (authUser && !signedInViaApi) setAckActor(authUser.username);
  };

  const updatedSeconds = Math.max(0, Math.round((nowTick - lastUpdatedAt) / 1000));
  const updatedText =
    updatedSeconds < 2
      ? 'Updated just now'
      : updatedSeconds < 60
        ? `Updated ${updatedSeconds}s ago`
        : `Updated ${Math.round(updatedSeconds / 60)} min ago`;

  const exportButtons: Array<{ format: ExportFormat; label: string }> = [
    { format: 'csv', label: 'Download CSV' },
    { format: 'json', label: 'Download JSON' },
    { format: 'knime', label: 'Download KNIME CSV' },
  ];

  return (
    <div className="app-shell">
      <header className="topbar">
        <a className="brand" href="#main-content" aria-label="LineSight dashboard home">
          <span className="brand-mark" aria-hidden="true">LS</span>
          <strong>LineSight</strong>
        </a>
        <div className="header-status">
          {mode === 'real' ? (
            <span className="synthetic-badge">Real data · UCI SECOM</span>
          ) : (
            <span className="synthetic-badge">Demo data</span>
          )}
          <span className={result.source === 'api' ? 'source-badge api' : 'source-badge fallback'}>
            {result.source === 'api' ? 'Live data' : 'Demo mode'}
          </span>
          {authUser ? (
            <>
              <span className="user-chip" aria-label={`Signed in as ${authUser.username}, role ${authUser.role}`}>
                {authUser.username} · {authUser.role} ·{' '}
                {authUser.demo
                  ? 'Demo auth (local only)'
                  : authUser.authEnabled
                    ? 'Auth enabled'
                    : 'Auth disabled'}
              </span>
              <button type="button" className="btn small" onClick={signOut}>
                Sign out
              </button>
            </>
          ) : (
            <button
              type="button"
              className="btn small"
              aria-expanded={showLogin}
              onClick={() => {
                setShowLogin((current) => !current);
                setAuthError(null);
              }}
            >
              Sign in
            </button>
          )}
        </div>
      </header>

      <main id="main-content" className="dashboard">
        {(authNotice || authError) && (
          <div aria-live="polite">
            {authNotice && (
              <p className="notice auth-message" role="status">
                {authNotice}
              </p>
            )}
            {authError && (
              <p className="error-message auth-message" role="alert">
                {authError}
              </p>
            )}
          </div>
        )}

        {showLogin && !authUser && (
          <section className="panel-card auth-card" aria-labelledby="login-title">
            <div>
              <h2 id="login-title">Sign in</h2>
              <p>
                Viewers can look at the data. Operators and admins can mark alerts as seen.
                {result.source === 'demo-fallback' &&
                  ' The server is offline, so you will enter demo mode.'}
              </p>
            </div>
            <form
              className="login-form"
              onSubmit={(event) => {
                event.preventDefault();
                void submitLogin();
              }}
            >
              <label>
                Username
                <input
                  value={loginUsername}
                  onChange={(event) => setLoginUsername(event.target.value)}
                  autoComplete="username"
                  disabled={loginSubmitting}
                />
              </label>
              <label>
                Password
                <input
                  type="password"
                  value={loginPassword}
                  onChange={(event) => setLoginPassword(event.target.value)}
                  autoComplete="current-password"
                  disabled={loginSubmitting}
                />
              </label>
              <div className="ack-actions">
                <button type="submit" className="btn primary" disabled={loginSubmitting}>
                  {loginSubmitting ? 'Signing in…' : 'Sign in'}
                </button>
                {result.source === 'demo-fallback' && (
                  <button
                    type="button"
                    className="btn"
                    disabled={loginSubmitting}
                    onClick={enterDemoMode}
                  >
                    Use demo mode
                  </button>
                )}
                <button
                  type="button"
                  className="btn"
                  disabled={loginSubmitting}
                  onClick={() => setShowLogin(false)}
                >
                  Cancel
                </button>
              </div>
            </form>
          </section>
        )}

        <section className="title-row" aria-labelledby="dashboard-title">
          <div>
            <h1 id="dashboard-title">See which tool needs attention.</h1>
            <p className="lede">
              {mode === 'real'
                ? 'Real semiconductor factory data from 2008, with the failures marked.'
                : 'Check process data and review alerts. All data here is made up for the demo.'}
            </p>
            {mode === 'demo' && (
              <p className="source-note" aria-live="polite">
                {loading
                  ? 'Loading…'
                  : result.warning ?? 'Connected to the server.'}
              </p>
            )}
          </div>
          {mode === 'demo' && (
          <dl className="summary-stats" aria-label="Process summary">
            <div><dt>Yield</dt><dd>{summary.averageYield.toFixed(1)}%</dd></div>
            <div><dt>Open alerts</dt><dd>{summary.activeAlerts}</dd></div>
            <div><dt>Data complete</dt><dd>{summary.completeness.toFixed(0)}%</dd></div>
            <div><dt>Tools shown</dt><dd>{data.equipment.length}</dd></div>
          </dl>
          )}
        </section>

        <div className="scenario-grid mode-toggle" role="group" aria-label="Data mode">
          <button
            type="button"
            className={mode === 'demo' ? 'scenario active' : 'scenario'}
            aria-pressed={mode === 'demo'}
            onClick={() => setMode('demo')}
          >
            Demo data (live simulation)
          </button>
          <button
            type="button"
            className={mode === 'real' ? 'scenario active' : 'scenario'}
            aria-pressed={mode === 'real'}
            onClick={() => setMode('real')}
          >
            Real data (SECOM factory data)
          </button>
        </div>

        {mode === 'real' ? (
          <SecomPanel data={secom} />
        ) : (
          <>
        <section className="toolbar" aria-label="Filters, scenario and downloads">
          <div className="filter-grid">
            <label>
              Equipment
              <select
                value={filters.equipmentId}
                onChange={(event) => updateFilter('equipmentId', event.target.value)}
              >
                <option value="all">All equipment</option>
                {allEquipment.map((item) => (
                  <option key={item.id} value={item.id}>
                    {item.id} — {item.name}
                  </option>
                ))}
              </select>
            </label>
            <label>
              Lot
              <select value={filters.lotId} onChange={(event) => updateFilter('lotId', event.target.value)}>
                <option value="all">All lots</option>
                {allLots.map((lotId) => (
                  <option key={lotId} value={lotId}>
                    {lotId}
                  </option>
                ))}
              </select>
            </label>
            <label>
              Recipe
              <select
                value={filters.recipe}
                onChange={(event) => updateFilter('recipe', event.target.value)}
              >
                <option value="all">All recipes</option>
                {knownRecipes.map((recipe) => (
                  <option key={recipe} value={recipe}>
                    {recipe}
                  </option>
                ))}
              </select>
            </label>
            <label>
              Shift
              <select
                value={filters.shift}
                onChange={(event) => updateFilter('shift', event.target.value)}
              >
                <option value="all">All shifts</option>
                {shifts.map((shift) => (
                  <option key={shift.value} value={shift.value}>
                    {shift.label}
                  </option>
                ))}
              </select>
            </label>
          </div>
          <fieldset className="scenario-fieldset">
            <legend>Scenario</legend>
            <div className="scenario-grid">
              {scenarios.map((scenario) => (
                <button
                  key={scenario.value}
                  type="button"
                  className={filters.scenario === scenario.value ? 'scenario active' : 'scenario'}
                  aria-pressed={filters.scenario === scenario.value}
                  onClick={() => updateFilter('scenario', scenario.value)}
                >
                  {scenario.label}
                </button>
              ))}
            </div>
          </fieldset>
          <div className="live-control">
            <button
              type="button"
              className={live ? 'btn live-toggle on' : 'btn live-toggle'}
              aria-pressed={live}
              aria-label="Live updates"
              onClick={() => setLive((current) => !current)}
            >
              <span className="live-dot" aria-hidden="true" />
              {live ? 'Live' : 'Paused'}
            </button>
            <span className="updated-text">{live ? updatedText : 'Updates paused'}</span>
          </div>
          <div className="export-actions">
            {exportButtons.map(({ format, label }) => (
              <button
                key={format}
                type="button"
                className="btn"
                title={
                  result.source === 'api'
                    ? 'Download the latest 500 measurements'
                    : 'Download the measurements shown here'
                }
                onClick={() => void handleExport(format)}
              >
                {label}
              </button>
            ))}
          </div>
        </section>

        {(selectedEquipment || selectedLot) && (
          <section className="drilldown-grid" aria-label="Selected item details">
            {selectedEquipment && (
              <article className="panel-card" aria-labelledby="equipment-detail-title">
                <h2 id="equipment-detail-title">
                  {selectedEquipment.id} — {selectedEquipment.name}
                </h2>
                <dl className="detail-grid">
                  <div><dt>Status</dt><dd>{selectedEquipment.status}</dd></div>
                  <div><dt>Recipe</dt><dd>{selectedEquipment.recipe}</dd></div>
                  <div><dt>Shift</dt><dd>{selectedEquipment.shift}</dd></div>
                  <div><dt>Current lot</dt><dd>{selectedEquipment.lotId}</dd></div>
                  <div><dt>Throughput</dt><dd>{selectedEquipment.throughputPerHour}/h</dd></div>
                  <div><dt>Yield</dt><dd>{selectedEquipment.yieldPercent.toFixed(1)}%</dd></div>
                  <div><dt>Last seen</dt><dd>{selectedEquipment.lastSeen}</dd></div>
                  <div>
                    <dt>Measurements shown</dt>
                    <dd>
                      {data.measurements.filter((m) => m.equipmentId === selectedEquipment.id).length}
                    </dd>
                  </div>
                  <div>
                    <dt>Open alerts</dt>
                    <dd>
                      {
                        data.alerts.filter(
                          (a) => a.equipmentId === selectedEquipment.id && !a.acknowledged,
                        ).length
                      }
                    </dd>
                  </div>
                </dl>
              </article>
            )}
            {selectedLot && (
              <article className="panel-card" aria-labelledby="lot-detail-title">
                <h2 id="lot-detail-title">{selectedLot.id}</h2>
                <dl className="detail-grid">
                  <div><dt>Product</dt><dd>{selectedLot.product}</dd></div>
                  <div><dt>Status</dt><dd>{selectedLot.status}</dd></div>
                  <div><dt>Measurements</dt><dd>{selectedLot.measurementCount}</dd></div>
                  <div><dt>Open alerts</dt><dd>{selectedLot.openAlertCount}</dd></div>
                </dl>
              </article>
            )}
          </section>
        )}

        <section className="main-panel" aria-label="Chart and tool status">
          <SpcChart data={data} onAlertSelect={(alert) => openAlertDetail(alert)} />
          <aside className="equipment-list" aria-labelledby="equipment-title">
            <div className="equipment-list-head">
              <h2 id="equipment-title">Tool status</h2>
              <p>Pick a tool to see its chart and alerts.</p>
            </div>
            {data.equipment.map((item) => (
              <button
                key={item.id}
                type="button"
                className={`equipment-row status-${item.status}`}
                onClick={() => updateFilter('equipmentId', item.id)}
                aria-label={`Show ${item.id}, ${item.name}, status ${item.status}`}
                aria-pressed={filters.equipmentId === item.id}
              >
                <span className="status-dot" aria-hidden="true" />
                <span className="equipment-row-main">
                  <strong>{item.id}</strong>
                  <small>{item.name} · {item.recipe} · {item.shift} shift</small>
                  <small>{item.lotId} · {item.throughputPerHour}/h · last update {item.lastSeen}</small>
                </span>
                <span className="equipment-row-side">
                  <span className="status-word">{item.status}</span>
                  <small>{item.yieldPercent.toFixed(1)}% good</small>
                </span>
              </button>
            ))}
            {data.equipment.length === 0 && (
              <p className="empty-state">No tools match these filters.</p>
            )}
          </aside>
        </section>

        <section className="alerts-card" aria-labelledby="alerts-title">
          <div className="section-heading">
            <div>
              <h2 id="alerts-title">Alerts to review</h2>
            </div>
            <p>{data.alerts.length} alerts shown</p>
          </div>

          {ackNotice && (
            <p className="notice" role="status">
              {ackNotice}
            </p>
          )}
          {ackError && (
            <p className="error-message" role="alert">
              {ackError}
            </p>
          )}

          {ackTarget && (
            <form
              className="ack-form"
              aria-label={`Mark alert ${ackTarget.rule} on ${ackTarget.equipmentId} as seen`}
              onSubmit={(event) => {
                event.preventDefault();
                void submitAcknowledgement();
              }}
            >
              <div>
                <strong>
                  Mark {ackTarget.rule} on {ackTarget.equipmentId} as seen
                </strong>
                <small>
                  {isLocalAck(ackTarget)
                    ? 'Demo only. This is saved in your browser, not on the server.'
                    : 'This will be saved on the server and added to the history.'}
                </small>
              </div>
              <label>
                Your name
                <input
                  value={signedInViaApi && authUser ? authUser.username : ackActor}
                  onChange={(event) => setAckActor(event.target.value)}
                  disabled={ackSubmitting || signedInViaApi}
                  aria-describedby={signedInViaApi ? 'ack-actor-note' : undefined}
                />
                {signedInViaApi && (
                  <small id="ack-actor-note">
                    From your account.
                  </small>
                )}
              </label>
              <label>
                Note (optional)
                <input
                  value={ackComment}
                  onChange={(event) => setAckComment(event.target.value)}
                  disabled={ackSubmitting}
                  placeholder="What did you check?"
                />
              </label>
              <div className="ack-actions">
                <button type="submit" className="btn primary" disabled={ackSubmitting}>
                  {ackSubmitting ? 'Saving…' : 'Mark as seen'}
                </button>
                <button
                  type="button"
                  className="btn"
                  disabled={ackSubmitting}
                  onClick={() => {
                    setAckTarget(null);
                    setAckError(null);
                  }}
                >
                  Cancel
                </button>
              </div>
            </form>
          )}

          {data.alerts.length === 0 ? (
            <p className="empty-state">No alerts for this tool and lot.</p>
          ) : (
            <div className="table-wrap">
              <table>
                <caption>Alerts for the selected tool and lot</caption>
                <thead>
                  <tr>
                    <th scope="col">Severity</th>
                    <th scope="col">Tool</th>
                    <th scope="col">Lot</th>
                    <th scope="col">Rule</th>
                    <th scope="col">What happened</th>
                    <th scope="col">Time</th>
                    <th scope="col">Status</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {data.alerts.map((alert) => (
                    <tr
                      key={alert.id}
                      className="alert-row"
                      onClick={(event) => openAlertDetail(alert, event.currentTarget)}
                    >
                      <td><span className={`severity severity-${alert.severity}`}>{alert.severity}</span></td>
                      <td><strong>{alert.equipmentId}</strong></td>
                      <td>{alert.lotId}</td>
                      <td>{alert.rule}</td>
                      <td>{alert.message}</td>
                      <td>{alert.detectedAt}</td>
                      <td>
                        {alert.acknowledged ? (
                          <>
                            Seen
                            {alert.acknowledgedBy && (
                              <span className="ack-meta"> by {alert.acknowledgedBy}</span>
                            )}
                            {alert.acknowledgementComment && (
                              <span className="ack-meta">{alert.acknowledgementComment}</span>
                            )}
                          </>
                        ) : (
                          'Open'
                        )}
                      </td>
                      <td>
                        <div className="row-actions">
                          <button
                            type="button"
                            className="btn small"
                            aria-label={`Details for alert ${alert.rule} on ${alert.equipmentId}`}
                            onClick={(event) => {
                              event.stopPropagation();
                              openAlertDetail(alert, event.currentTarget);
                            }}
                          >
                            Details
                          </button>
                          {!alert.acknowledged && (
                            <button
                              type="button"
                              className="btn small"
                              disabled={!canAcknowledge}
                              title={canAcknowledge ? undefined : 'Operators only'}
                              aria-label={`Mark alert ${alert.rule} on ${alert.equipmentId} as seen`}
                              onClick={(event) => {
                                event.stopPropagation();
                                startAck(alert);
                              }}
                            >
                              Mark as seen
                            </button>
                          )}
                        </div>
                        {!alert.acknowledged && !canAcknowledge && (
                          <span className="ack-meta">Operators only</span>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        <section className="panel-card audit-card" aria-labelledby="audit-title">
          <div className="section-heading">
            <div>
              <h2 id="audit-title">History</h2>
            </div>
            <p>{data.auditEvents.length} events</p>
          </div>
          {data.auditEvents.length === 0 ? (
            <p className="empty-state">Nothing here yet. Alerts you mark as seen will show up here.</p>
          ) : (
            <ul className="audit-list">
              {data.auditEvents.map((event) => (
                <li key={event.id}>
                  <div className="audit-main">
                    <strong>{event.action}</strong>
                    <span>
                      {event.entityType} {event.entityId}
                    </span>
                  </div>
                  <p>{event.details}</p>
                  <small>
                    {formatAuditTime(event.timestamp)} · {event.actor}
                  </small>
                </li>
              ))}
            </ul>
          )}
        </section>
          </>
        )}
      </main>

      {detailAlert && (
        <div
          className="dialog-backdrop"
          onClick={(event) => {
            if (event.target === event.currentTarget) closeAlertDetail();
          }}
        >
          <section
            className="alert-dialog"
            role="dialog"
            aria-modal="true"
            aria-labelledby="alert-detail-title"
          >
            <div className="dialog-head">
              <div>
                <h2 id="alert-detail-title">Alert details</h2>
                <p className="dialog-sub">
                  {detailAlert.equipmentId} · {detailAlert.lotId} · {detailAlert.detectedAt}
                </p>
              </div>
              <button
                type="button"
                ref={detailCloseRef}
                className="btn small"
                onClick={closeAlertDetail}
              >
                Close
              </button>
            </div>

            <p className="dialog-message">{detailAlert.message}</p>

            <dl className="detail-grid dialog-grid">
              <div>
                <dt>Tool</dt>
                <dd>{detailAlert.equipmentId}</dd>
              </div>
              <div>
                <dt>Lot</dt>
                <dd>{detailAlert.lotId}</dd>
              </div>
              <div>
                <dt>Rule</dt>
                <dd>{detailAlert.rule}</dd>
              </div>
              <div>
                <dt>Severity</dt>
                <dd>
                  <span className={`severity severity-${detailAlert.severity}`}>
                    {detailAlert.severity}
                  </span>
                </dd>
              </div>
              <div>
                <dt>Time</dt>
                <dd>{detailAlert.detectedAt}</dd>
              </div>
              <div>
                <dt>Status</dt>
                <dd>{detailAlert.acknowledged ? 'Seen' : 'Open'}</dd>
              </div>
              {detailAlert.acknowledged && detailAlert.acknowledgedBy && (
                <div>
                  <dt>Marked seen by</dt>
                  <dd>{detailAlert.acknowledgedBy}</dd>
                </div>
              )}
              {detailAlert.acknowledgementComment && (
                <div>
                  <dt>Note</dt>
                  <dd>{detailAlert.acknowledgementComment}</dd>
                </div>
              )}
            </dl>

            <h3 className="dialog-h3">Measurements near this alert</h3>
            <p className="dialog-sub">
              Safe range {data.controlLimits.lowerControlLimit.toFixed(1)}–
              {data.controlLimits.upperControlLimit.toFixed(1)} {data.controlLimits.unit}
            </p>
            {detailNearby.length === 0 ? (
              <p className="empty-state">No measurements for this tool are shown.</p>
            ) : (
              <ul className="nearby-list">
                {detailNearby.map((measurement, index) => {
                  const outside =
                    measurement.value !== null &&
                    (measurement.value > data.controlLimits.upperControlLimit ||
                      measurement.value < data.controlLimits.lowerControlLimit);
                  return (
                    <li key={`${measurement.timestamp}-${index}`}>
                      <span>{formatClock(measurement.timestamp)}</span>
                      <strong>
                        {measurement.value === null
                          ? 'Missing'
                          : `${measurement.value.toFixed(2)} ${data.controlLimits.unit}`}
                      </strong>
                      {outside && <span className="outside-word">Outside safe range</span>}
                    </li>
                  );
                })}
              </ul>
            )}

            {detailOtherAlerts.length > 0 && (
              <>
                <h3 className="dialog-h3">Other alerts for {detailAlert.equipmentId}</h3>
                <ul className="other-alerts">
                  {detailOtherAlerts.map((alert) => (
                    <li key={alert.id}>
                      <button
                        type="button"
                        className="other-alert-btn"
                        onClick={(event) => openAlertDetail(alert, event.currentTarget)}
                      >
                        <span className={`severity severity-${alert.severity}`}>
                          {alert.severity}
                        </span>
                        <span>
                          {alert.rule} · {alert.detectedAt} ·{' '}
                          {alert.acknowledged ? 'Seen' : 'Open'}
                        </span>
                      </button>
                    </li>
                  ))}
                </ul>
              </>
            )}

            {!detailAlert.acknowledged && (
              <div className="dialog-actions">
                <button
                  type="button"
                  className="btn primary"
                  disabled={!canAcknowledge}
                  title={canAcknowledge ? undefined : 'Operators only'}
                  onClick={() => {
                    const alert = detailAlert;
                    closeAlertDetail();
                    startAck(alert);
                  }}
                >
                  Mark as seen
                </button>
                {!canAcknowledge && <span className="ack-meta">Operators only</span>}
              </div>
            )}
          </section>
        </div>
      )}

      <footer>
        <strong>LineSight</strong>
        <span>{mode === 'real' ? 'Real data: UCI SECOM (CC BY 4.0).' : 'Demo data only.'}</span>
      </footer>
    </div>
  );
}

import { useEffect, useMemo, useState } from 'react';
import { SpcChart } from './components/SpcChart';
import { acknowledgeAlert, exportUrl, fetchDashboard, type ExportFormat } from './lib/api';
import { createDemoDashboard } from './lib/demoData';
import type {
  AuditEvent,
  DashboardFilters,
  DashboardResult,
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

export default function App() {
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

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    fetchDashboard(filters).then((nextResult) => {
      if (!cancelled) {
        setResult(nextResult);
        setLoading(false);
      }
    });
    return () => {
      cancelled = true;
    };
  }, [filters]);

  useEffect(() => {
    setKnownRecipes((current) => {
      const merged = [...new Set([...current, ...result.data.equipment.map((i) => i.recipe)])].sort();
      return merged.length === current.length ? current : merged;
    });
  }, [result.data.equipment]);

  const data = useMemo(() => {
    const alerts = result.data.alerts.map((alert) => {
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
    return { ...result.data, alerts, auditEvents };
  }, [result.data, localAcks, localAuditEvents]);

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
        action: 'Alert acknowledged (local demo)',
        entityType: 'Alert',
        entityId: alert.id,
        details: comment || 'Acknowledged locally in demo mode; not sent to the API.',
      },
      ...current,
    ]);
  };

  const submitAcknowledgement = async () => {
    if (!ackTarget || ackSubmitting) return;
    const actor = ackActor.trim() || 'Operator';
    const comment = ackComment.trim();
    setAckSubmitting(true);
    setAckError(null);
    setAckNotice(null);
    try {
      if (isLocalAck(ackTarget)) {
        applyLocalAck(ackTarget, actor, comment);
        setAckNotice('Local demo acknowledgement recorded. Nothing was sent to the API.');
      } else {
        await acknowledgeAlert(ackTarget.id, actor, comment);
        const refreshed = await fetchDashboard(filters);
        setResult(refreshed);
        if (refreshed.source !== 'api') {
          applyLocalAck(ackTarget, actor, comment);
        }
        setAckNotice(`Alert acknowledged by ${actor}.`);
      }
      setAckTarget(null);
      setAckComment('');
    } catch (error) {
      setAckError(
        error instanceof Error
          ? `Could not acknowledge the alert: ${error.message}`
          : 'Could not acknowledge the alert. Please retry.',
      );
    } finally {
      setAckSubmitting(false);
    }
  };

  const exportDemo = (format: ExportFormat) => {
    const { metric, unit } = data.controlLimits;
    if (format === 'json') {
      downloadBlob(
        'processlens-measurements.json',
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
      format === 'knime' ? 'processlens-knime.csv' : 'processlens-measurements.csv',
      [headers.join(','), ...rows].join('\n'),
      'text/csv',
    );
  };

  const selectedEquipment =
    filters.equipmentId === 'all'
      ? null
      : (data.equipment.find((item) => item.id === filters.equipmentId) ?? null);
  const selectedLot =
    filters.lotId === 'all' ? null : (data.lots.find((lot) => lot.id === filters.lotId) ?? null);

  const exportButtons: Array<{ format: ExportFormat; label: string }> = [
    { format: 'csv', label: 'Export CSV' },
    { format: 'json', label: 'Export JSON' },
    { format: 'knime', label: 'Export KNIME CSV' },
  ];

  return (
    <div className="app-shell">
      <header className="topbar">
        <a className="brand" href="#main-content" aria-label="ProcessLens dashboard home">
          <span className="brand-mark" aria-hidden="true">PL</span>
          <span>
            <strong>ProcessLens</strong>
            <small>Equipment data · SPC · Testability</small>
          </span>
        </a>
        <div className="header-status">
          <span className="synthetic-badge">Synthetic data</span>
          <span className={result.source === 'api' ? 'source-badge api' : 'source-badge fallback'}>
            {result.source === 'api' ? 'Live API' : 'Demo fallback'}
          </span>
        </div>
      </header>

      <main id="main-content" className="dashboard">
        <section className="hero" aria-labelledby="dashboard-title">
          <div>
            <p className="eyebrow">Industrial process observability</p>
            <h1 id="dashboard-title">See process drift before it becomes scrap.</h1>
            <p className="hero-copy">
              A synthetic equipment-data workspace for SPC rules, alert triage, reproducible
              simulations, and automated testing. No real fab, plant, lot, or operator data is used.
            </p>
          </div>
          <div className="hero-panel" aria-label="Current data source">
            <span>Data classification</span>
            <strong>Synthetic simulation</strong>
            <small aria-live="polite">
              {loading
                ? 'Refreshing dashboard…'
                : result.warning ?? 'Connected to the ProcessLens API.'}
            </small>
          </div>
        </section>

        <section className="controls" aria-labelledby="controls-title">
          <div>
            <p className="eyebrow">Explore</p>
            <h2 id="controls-title">Filters and simulation</h2>
          </div>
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
            <legend>Simulation scenario</legend>
            <div className="scenario-grid">
              {scenarios.map((scenario) => (
                <button
                  key={scenario.value}
                  type="button"
                  className={filters.scenario === scenario.value ? 'scenario active' : 'scenario'}
                  aria-pressed={filters.scenario === scenario.value}
                  onClick={() => updateFilter('scenario', scenario.value)}
                >
                  <strong>{scenario.label}</strong>
                  <small>{scenario.description}</small>
                </button>
              ))}
            </div>
          </fieldset>
        </section>

        <section className="export-toolbar" aria-labelledby="export-title">
          <div>
            <h2 id="export-title">Export measurements</h2>
            <p>
              {result.source === 'api'
                ? 'Downloads the latest 500 synthetic measurements from the API (unfiltered).'
                : 'In demo mode, exports the synthetic measurements currently in view.'}
            </p>
          </div>
          <div className="export-actions">
            {exportButtons.map(({ format, label }) =>
              result.source === 'api' ? (
                <a
                  key={format}
                  className="btn"
                  href={exportUrl(format)}
                  download
                  title="Latest 500 synthetic measurements, unfiltered"
                >
                  {label}
                </a>
              ) : (
                <button key={format} type="button" className="btn" onClick={() => exportDemo(format)}>
                  {label}
                </button>
              ),
            )}
          </div>
        </section>

        <section className="kpi-grid" aria-label="Process summary">
          <article>
            <span>Equipment in view</span>
            <strong>{data.equipment.length}</strong>
            <small>Synthetic tools reporting</small>
          </article>
          <article>
            <span>Average yield</span>
            <strong>{summary.averageYield.toFixed(1)}%</strong>
            <small>Across selected equipment</small>
          </article>
          <article>
            <span>Active alerts</span>
            <strong>{summary.activeAlerts}</strong>
            <small>Unacknowledged SPC events</small>
          </article>
          <article>
            <span>Data completeness</span>
            <strong>{summary.completeness.toFixed(0)}%</strong>
            <small>Expected measurements received</small>
          </article>
        </section>

        {(selectedEquipment || selectedLot) && (
          <section className="drilldown-grid" aria-label="Selection details">
            {selectedEquipment && (
              <article className="panel-card" aria-labelledby="equipment-detail-title">
                <p className="eyebrow">Equipment drill-down</p>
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
                    <dt>Measurements in view</dt>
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
                <p className="eyebrow">Lot drill-down</p>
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

        <section aria-labelledby="equipment-title">
          <div className="section-heading">
            <div>
              <p className="eyebrow">Tool health</p>
              <h2 id="equipment-title">Equipment status</h2>
            </div>
            <p>Select a card to focus the chart and alerts.</p>
          </div>
          <div className="equipment-grid">
            {data.equipment.map((item) => (
              <button
                key={item.id}
                type="button"
                className={`equipment-card status-${item.status}`}
                onClick={() => updateFilter('equipmentId', item.id)}
                aria-label={`Filter dashboard to ${item.id}, ${item.name}, status ${item.status}`}
              >
                <span className="equipment-card-top">
                  <strong>{item.id}</strong>
                  <span className="status-pill">{item.status}</span>
                </span>
                <span className="equipment-name">{item.name}</span>
                <span className="equipment-meta">
                  {item.area} · {item.recipe} · {item.shift} shift
                </span>
                <span className="equipment-stats">
                  <span><b>{item.lotId}</b><small>Current lot</small></span>
                  <span><b>{item.throughputPerHour}/h</b><small>Throughput</small></span>
                  <span><b>{item.yieldPercent.toFixed(1)}%</b><small>Yield</small></span>
                </span>
                <span className="last-seen">Last synthetic event {item.lastSeen}</span>
              </button>
            ))}
          </div>
          {data.equipment.length === 0 && (
            <p className="empty-state">No synthetic equipment matches the selected filters.</p>
          )}
        </section>

        <SpcChart data={data} />

        <section className="alerts-card" aria-labelledby="alerts-title">
          <div className="section-heading">
            <div>
              <p className="eyebrow">SPC events</p>
              <h2 id="alerts-title">Alerts requiring review</h2>
            </div>
            <p>{data.alerts.length} synthetic alerts in view</p>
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
              aria-label={`Acknowledge alert ${ackTarget.rule} on ${ackTarget.equipmentId}`}
              onSubmit={(event) => {
                event.preventDefault();
                void submitAcknowledgement();
              }}
            >
              <div>
                <strong>
                  Acknowledge {ackTarget.rule} on {ackTarget.equipmentId}
                </strong>
                <small>
                  {isLocalAck(ackTarget)
                    ? 'Local demo acknowledgement — recorded in this browser only, not sent to the API.'
                    : 'This acknowledgement is stored by the ProcessLens API and added to the audit trail.'}
                </small>
              </div>
              <label>
                Operator name
                <input
                  value={ackActor}
                  onChange={(event) => setAckActor(event.target.value)}
                  disabled={ackSubmitting}
                />
              </label>
              <label>
                Comment (optional)
                <input
                  value={ackComment}
                  onChange={(event) => setAckComment(event.target.value)}
                  disabled={ackSubmitting}
                  placeholder="What did you check?"
                />
              </label>
              <div className="ack-actions">
                <button type="submit" className="btn primary" disabled={ackSubmitting}>
                  {ackSubmitting ? 'Acknowledging…' : 'Confirm acknowledgement'}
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
            <p className="empty-state">No alerts match the selected equipment and lot.</p>
          ) : (
            <div className="table-wrap">
              <table>
                <caption>Synthetic SPC alerts for the selected equipment and lot</caption>
                <thead>
                  <tr>
                    <th scope="col">Severity</th>
                    <th scope="col">Equipment</th>
                    <th scope="col">Lot</th>
                    <th scope="col">Rule</th>
                    <th scope="col">Finding</th>
                    <th scope="col">Detected</th>
                    <th scope="col">State</th>
                    <th scope="col">Action</th>
                  </tr>
                </thead>
                <tbody>
                  {data.alerts.map((alert) => (
                    <tr key={alert.id}>
                      <td><span className={`severity severity-${alert.severity}`}>{alert.severity}</span></td>
                      <td><strong>{alert.equipmentId}</strong></td>
                      <td>{alert.lotId}</td>
                      <td>{alert.rule}</td>
                      <td>{alert.message}</td>
                      <td>{alert.detectedAt}</td>
                      <td>
                        {alert.acknowledged ? (
                          <>
                            Acknowledged
                            {alert.acknowledgedBy && (
                              <span className="ack-meta"> by {alert.acknowledgedBy}</span>
                            )}
                            {alert.acknowledgementComment && (
                              <span className="ack-meta">{alert.acknowledgementComment}</span>
                            )}
                          </>
                        ) : (
                          'Active'
                        )}
                      </td>
                      <td>
                        {!alert.acknowledged && (
                          <button
                            type="button"
                            className="btn small"
                            aria-label={`Acknowledge alert ${alert.rule} on ${alert.equipmentId}`}
                            onClick={() => {
                              setAckTarget(alert);
                              setAckError(null);
                              setAckNotice(null);
                            }}
                          >
                            Acknowledge
                          </button>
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
              <p className="eyebrow">Operator workflow</p>
              <h2 id="audit-title">Audit trail</h2>
            </div>
            <p>{data.auditEvents.length} synthetic audit events</p>
          </div>
          {data.auditEvents.length === 0 ? (
            <p className="empty-state">No audit events yet. Acknowledgements will appear here.</p>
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
      </main>

      <footer>
        <strong>ProcessLens</strong>
        <span>Synthetic data only. Built to demonstrate industrial software, SPC, and test automation.</span>
      </footer>
    </div>
  );
}

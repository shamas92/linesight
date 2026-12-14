import { useEffect, useMemo, useState } from 'react';
import { SpcChart } from './components/SpcChart';
import { fetchDashboard } from './lib/api';
import { createDemoDashboard } from './lib/demoData';
import type { DashboardFilters, DashboardResult, Scenario } from './lib/types';

const scenarios: Array<{ value: Scenario; label: string; description: string }> = [
  { value: 'normal', label: 'Normal', description: 'Stable process variation' },
  { value: 'drift', label: 'Drift', description: 'Gradual upward trend' },
  { value: 'spike', label: 'Spike', description: 'Out-of-control excursion' },
  { value: 'missing-data', label: 'Missing data', description: 'Gaps in the stream' },
];

const allEquipment = createDemoDashboard({ equipmentId: 'all', lotId: 'all', scenario: 'normal' }).equipment;
const allLots = [...new Set(allEquipment.map((item) => item.lotId))];

export default function App() {
  const [filters, setFilters] = useState<DashboardFilters>({
    equipmentId: 'all',
    lotId: 'all',
    scenario: 'normal',
  });
  const [result, setResult] = useState<DashboardResult>(() => ({
    data: createDemoDashboard(filters),
    source: 'demo-fallback',
  }));
  const [loading, setLoading] = useState(true);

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

  const summary = useMemo(() => {
    const activeAlerts = result.data.alerts.filter((alert) => !alert.acknowledged).length;
    const averageYield =
      result.data.equipment.length === 0
        ? 0
        : result.data.equipment.reduce((sum, item) => sum + item.yieldPercent, 0) /
          result.data.equipment.length;
    const validMeasurements = result.data.measurements.filter(
      (measurement) => measurement.value !== null,
    ).length;
    const completeness =
      result.data.measurements.length === 0
        ? 0
        : (validMeasurements / result.data.measurements.length) * 100;
    return { activeAlerts, averageYield, completeness };
  }, [result.data]);

  const updateFilter = <Key extends keyof DashboardFilters>(key: Key, value: DashboardFilters[Key]) => {
    setFilters((current) => ({ ...current, [key]: value }));
  };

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

        <section className="kpi-grid" aria-label="Process summary">
          <article>
            <span>Equipment in view</span>
            <strong>{result.data.equipment.length}</strong>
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

        <section aria-labelledby="equipment-title">
          <div className="section-heading">
            <div>
              <p className="eyebrow">Tool health</p>
              <h2 id="equipment-title">Equipment status</h2>
            </div>
            <p>Select a card to focus the chart and alerts.</p>
          </div>
          <div className="equipment-grid">
            {result.data.equipment.map((item) => (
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
                <span className="equipment-meta">{item.area} · {item.recipe}</span>
                <span className="equipment-stats">
                  <span><b>{item.lotId}</b><small>Current lot</small></span>
                  <span><b>{item.throughputPerHour}/h</b><small>Throughput</small></span>
                  <span><b>{item.yieldPercent.toFixed(1)}%</b><small>Yield</small></span>
                </span>
                <span className="last-seen">Last synthetic event {item.lastSeen}</span>
              </button>
            ))}
          </div>
          {result.data.equipment.length === 0 && (
            <p className="empty-state">No synthetic equipment matches the selected lot.</p>
          )}
        </section>

        <SpcChart data={result.data} />

        <section className="alerts-card" aria-labelledby="alerts-title">
          <div className="section-heading">
            <div>
              <p className="eyebrow">SPC events</p>
              <h2 id="alerts-title">Alerts requiring review</h2>
            </div>
            <p>{result.data.alerts.length} synthetic alerts in view</p>
          </div>
          {result.data.alerts.length === 0 ? (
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
                  </tr>
                </thead>
                <tbody>
                  {result.data.alerts.map((alert) => (
                    <tr key={alert.id}>
                      <td><span className={`severity severity-${alert.severity}`}>{alert.severity}</span></td>
                      <td><strong>{alert.equipmentId}</strong></td>
                      <td>{alert.lotId}</td>
                      <td>{alert.rule}</td>
                      <td>{alert.message}</td>
                      <td>{alert.detectedAt}</td>
                      <td>{alert.acknowledged ? 'Acknowledged' : 'Active'}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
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

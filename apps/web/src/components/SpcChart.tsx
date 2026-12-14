import { useMemo, useRef, useState } from 'react';
import type { DashboardData, Measurement, ProcessAlert } from '../lib/types';

interface SpcChartProps {
  data: DashboardData;
  onAlertSelect?: (alert: ProcessAlert) => void;
}

const WIDTH = 920;
const HEIGHT = 340;
const PADDING = { top: 28, right: 28, bottom: 44, left: 58 };

type RangeChoice = 30 | 60 | 'all';
const rangeChoices: Array<{ value: RangeChoice; label: string }> = [
  { value: 30, label: 'Last 30' },
  { value: 60, label: 'Last 60' },
  { value: 'all', label: 'All' },
];

function formatTime(timestamp: string): string {
  return new Intl.DateTimeFormat('en-GB', {
    hour: '2-digit',
    minute: '2-digit',
    timeZone: 'Europe/Berlin',
  }).format(new Date(timestamp));
}

/** Minutes since midnight in Berlin time, for matching alert times to points. */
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
  if (!match) return null;
  return Number(match[1]) * 60 + Number(match[2]);
}

export function SpcChart({ data, onAlertSelect }: SpcChartProps) {
  const { centerLine, upperControlLimit, lowerControlLimit, metric, unit } = data.controlLimits;
  const [range, setRange] = useState<RangeChoice>('all');
  const [activeIndex, setActiveIndex] = useState<number | null>(null);
  const [focusIndex, setFocusIndex] = useState<number | null>(null);
  const svgRef = useRef<SVGSVGElement | null>(null);

  const measurements = useMemo(
    () => (range === 'all' ? data.measurements : data.measurements.slice(-range)),
    [data.measurements, range],
  );

  const values = measurements
    .map((measurement) => measurement.value)
    .filter((value): value is number => value !== null);
  const min = Math.min(lowerControlLimit - 0.7, ...values);
  const max = Math.max(upperControlLimit + 0.7, ...values);
  const plotWidth = WIDTH - PADDING.left - PADDING.right;
  const plotHeight = HEIGHT - PADDING.top - PADDING.bottom;
  const x = (index: number) =>
    PADDING.left +
    (measurements.length <= 1 ? plotWidth / 2 : (index / (measurements.length - 1)) * plotWidth);
  const y = (value: number) => PADDING.top + ((max - value) / (max - min)) * plotHeight;

  const segments: Measurement[][] = [];
  let current: Measurement[] = [];
  measurements.forEach((measurement) => {
    if (measurement.value === null) {
      if (current.length) segments.push(current);
      current = [];
    } else {
      current.push(measurement);
    }
  });
  if (current.length) segments.push(current);

  const pointIndex = new Map(measurements.map((measurement, index) => [measurement, index]));
  const ticks = [lowerControlLimit, centerLine, upperControlLimit];
  const first = measurements[0];
  const last = measurements[measurements.length - 1];
  const latest = [...measurements].reverse().find((m) => m.value !== null);
  const highest = values.length ? Math.max(...values) : null;
  const lowest = values.length ? Math.min(...values) : null;

  // Place each alert on the closest point from the same tool.
  const alertMarkers = useMemo(() => {
    const markers: Array<{ alert: ProcessAlert; index: number; stack: number }> = [];
    const usedAtIndex = new Map<number, number>();
    for (const alert of data.alerts) {
      const target = alertMinutes(alert.detectedAt);
      if (target === null) continue;
      let bestIndex = -1;
      let bestDiff = Number.POSITIVE_INFINITY;
      measurements.forEach((measurement, index) => {
        if (measurement.equipmentId !== alert.equipmentId || measurement.value === null) return;
        const diff = Math.abs(berlinMinutes(measurement.timestamp) - target);
        if (diff < bestDiff) {
          bestDiff = diff;
          bestIndex = index;
        }
      });
      if (bestIndex < 0) continue;
      const stack = usedAtIndex.get(bestIndex) ?? 0;
      usedAtIndex.set(bestIndex, stack + 1);
      markers.push({ alert, index: bestIndex, stack });
    }
    return markers;
  }, [data.alerts, measurements]);

  const active =
    activeIndex !== null && measurements[activeIndex]?.value !== null
      ? measurements[activeIndex]
      : null;
  const rovingIndex = focusIndex ?? measurements.length - 1;

  const moveFocus = (nextIndex: number) => {
    const clamped = Math.max(0, Math.min(measurements.length - 1, nextIndex));
    setFocusIndex(clamped);
    setActiveIndex(clamped);
    svgRef.current
      ?.querySelector<SVGCircleElement>(`[data-point-index="${clamped}"]`)
      ?.focus();
  };

  return (
    <figure className="chart-card">
      <figcaption>
        <div>
          <h2>{metric} trend</h2>
          <p className="chart-subtitle">
            Average {centerLine.toFixed(1)} {unit} · safe range {lowerControlLimit.toFixed(1)}–
            {upperControlLimit.toFixed(1)} {unit}
          </p>
        </div>
        <div className="chart-legend" aria-label="Chart legend">
          <span>
            <i className="legend-line measurement" /> Measurement
          </span>
          <span>
            <i className="legend-line limit" /> Safe limit
          </span>
          <span>
            <i className="legend-line center" /> Average
          </span>
          <span>
            <i className="legend-marker" aria-hidden="true" /> Alert
          </span>
        </div>
      </figcaption>

      <div className="chart-tools">
        <div className="range-grid" role="group" aria-label="How many points to show">
          {rangeChoices.map((choice) => (
            <button
              key={String(choice.value)}
              type="button"
              className={range === choice.value ? 'range-btn active' : 'range-btn'}
              aria-pressed={range === choice.value}
              onClick={() => {
                setRange(choice.value);
                setActiveIndex(null);
                setFocusIndex(null);
              }}
            >
              {choice.label}
            </button>
          ))}
        </div>
        <p className="chart-summary">
          Showing {measurements.length} points
          {latest && latest.value !== null
            ? ` · Latest ${latest.value.toFixed(2)} ${unit} at ${formatTime(latest.timestamp)}`
            : ''}
          {highest !== null && lowest !== null
            ? ` · Highest ${highest.toFixed(2)} · Lowest ${lowest.toFixed(2)} ${unit}`
            : ''}
        </p>
      </div>

      {measurements.length === 0 ? (
        <p className="empty-state">No measurements match these filters.</p>
      ) : (
        <div className="chart-wrap">
          <svg
            ref={svgRef}
            className="spc-chart"
            viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
            role="group"
            aria-labelledby="spc-chart-title spc-chart-description"
            onMouseLeave={() => setActiveIndex(null)}
          >
            <title id="spc-chart-title">{metric} SPC trend chart</title>
            <desc id="spc-chart-description">
              Demo measurements against an average of {centerLine} {unit} and a safe range of{' '}
              {lowerControlLimit} to {upperControlLimit} {unit}. Use the left and right arrow
              keys on a point to read values.
            </desc>
            <rect
              x={PADDING.left}
              y={y(upperControlLimit)}
              width={plotWidth}
              height={y(lowerControlLimit) - y(upperControlLimit)}
              className="control-band"
            />
            {ticks.map((tick) => (
              <g key={tick}>
                <line
                  x1={PADDING.left}
                  x2={WIDTH - PADDING.right}
                  y1={y(tick)}
                  y2={y(tick)}
                  className={tick === centerLine ? 'center-line' : 'limit-line'}
                />
                <text x={PADDING.left - 12} y={y(tick) + 4} textAnchor="end" className="axis-label">
                  {tick.toFixed(1)}
                </text>
              </g>
            ))}
            <text
              x={WIDTH - PADDING.right}
              y={y(upperControlLimit) - 8}
              textAnchor="end"
              className="limit-label"
            >
              UCL {upperControlLimit.toFixed(1)} {unit}
            </text>
            <text
              x={WIDTH - PADDING.right}
              y={y(lowerControlLimit) + 18}
              textAnchor="end"
              className="limit-label"
            >
              LCL {lowerControlLimit.toFixed(1)} {unit}
            </text>
            {segments.map((segment, segmentIndex) => (
              <polyline
                key={segmentIndex}
                className="measurement-line"
                points={segment
                  .map(
                    (measurement) =>
                      `${x(pointIndex.get(measurement) ?? 0)},${y(measurement.value ?? centerLine)}`,
                  )
                  .join(' ')}
              />
            ))}
            {measurements.map((measurement, index) =>
              measurement.value === null ? null : (
                <circle
                  key={`${measurement.timestamp}-${measurement.equipmentId}-${index}`}
                  data-point-index={index}
                  cx={x(index)}
                  cy={y(measurement.value)}
                  r={
                    measurement.value > upperControlLimit ||
                    measurement.value < lowerControlLimit
                      ? 5
                      : 3.5
                  }
                  tabIndex={index === rovingIndex ? 0 : -1}
                  role="button"
                  aria-label={`${measurement.equipmentId} at ${formatTime(measurement.timestamp)}: ${measurement.value.toFixed(2)} ${unit}`}
                  className={
                    measurement.value > upperControlLimit ||
                    measurement.value < lowerControlLimit
                      ? 'measurement-point out-of-control'
                      : 'measurement-point'
                  }
                  onMouseEnter={() => setActiveIndex(index)}
                  onClick={() => setActiveIndex(index)}
                  onFocus={() => {
                    setFocusIndex(index);
                    setActiveIndex(index);
                  }}
                  onBlur={() => setActiveIndex(null)}
                  onKeyDown={(event) => {
                    if (event.key === 'ArrowRight') {
                      event.preventDefault();
                      moveFocus(index + 1);
                    } else if (event.key === 'ArrowLeft') {
                      event.preventDefault();
                      moveFocus(index - 1);
                    } else if (event.key === 'Escape') {
                      setActiveIndex(null);
                    }
                  }}
                >
                  <title>
                    {measurement.equipmentId}, {measurement.lotId},{' '}
                    {formatTime(measurement.timestamp)}: {measurement.value.toFixed(2)} {unit}
                  </title>
                </circle>
              ),
            )}
            {alertMarkers.map(({ alert, index, stack }) => {
              const point = measurements[index];
              if (!point || point.value === null) return null;
              const cx = x(index);
              const cy = y(point.value) - 16 - stack * 15;
              return (
                <path
                  key={alert.id}
                  d={`M ${cx} ${cy - 6} L ${cx + 6} ${cy} L ${cx} ${cy + 6} L ${cx - 6} ${cy} Z`}
                  className={`alert-marker severity-marker-${alert.severity}`}
                  onClick={() => onAlertSelect?.(alert)}
                >
                  <title>
                    Alert: {alert.rule} on {alert.equipmentId} at {alert.detectedAt}
                  </title>
                </path>
              );
            })}
            {first && (
              <text x={PADDING.left} y={HEIGHT - 14} className="axis-label">
                {formatTime(first.timestamp)}
              </text>
            )}
            {last && (
              <text x={WIDTH - PADDING.right} y={HEIGHT - 14} textAnchor="end" className="axis-label">
                {formatTime(last.timestamp)}
              </text>
            )}
          </svg>
          {active && active.value !== null && activeIndex !== null && (
            <div
              className="chart-tooltip"
              role="status"
              style={{
                left: `${Math.min(88, Math.max(4, (x(activeIndex) / WIDTH) * 100))}%`,
                top: `${Math.max(2, (y(active.value) / HEIGHT) * 100 - 14)}%`,
              }}
            >
              <strong>
                {active.value.toFixed(2)} {unit}
              </strong>
              <span>
                {active.equipmentId} · {formatTime(active.timestamp)}
              </span>
              {(active.value > upperControlLimit || active.value < lowerControlLimit) && (
                <span className="tooltip-warn">Outside safe range</span>
              )}
            </div>
          )}
        </div>
      )}
    </figure>
  );
}

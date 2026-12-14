import type { DashboardData, Measurement } from '../lib/types';

interface SpcChartProps {
  data: DashboardData;
}

const WIDTH = 920;
const HEIGHT = 340;
const PADDING = { top: 28, right: 28, bottom: 44, left: 58 };

function formatTime(timestamp: string): string {
  return new Intl.DateTimeFormat('en-GB', {
    hour: '2-digit',
    minute: '2-digit',
    timeZone: 'Europe/Berlin',
  }).format(new Date(timestamp));
}

export function SpcChart({ data }: SpcChartProps) {
  const { centerLine, upperControlLimit, lowerControlLimit, metric, unit } = data.controlLimits;
  const values = data.measurements
    .map((measurement) => measurement.value)
    .filter((value): value is number => value !== null);
  const min = Math.min(lowerControlLimit - 0.7, ...values);
  const max = Math.max(upperControlLimit + 0.7, ...values);
  const plotWidth = WIDTH - PADDING.left - PADDING.right;
  const plotHeight = HEIGHT - PADDING.top - PADDING.bottom;
  const x = (index: number) =>
    PADDING.left + (data.measurements.length <= 1 ? plotWidth / 2 : (index / (data.measurements.length - 1)) * plotWidth);
  const y = (value: number) => PADDING.top + ((max - value) / (max - min)) * plotHeight;

  const segments: Measurement[][] = [];
  let current: Measurement[] = [];
  data.measurements.forEach((measurement) => {
    if (measurement.value === null) {
      if (current.length) segments.push(current);
      current = [];
    } else {
      current.push(measurement);
    }
  });
  if (current.length) segments.push(current);

  const pointIndex = new Map(data.measurements.map((measurement, index) => [measurement, index]));
  const ticks = [lowerControlLimit, centerLine, upperControlLimit];
  const first = data.measurements[0];
  const last = data.measurements[data.measurements.length - 1];

  return (
    <figure className="chart-card">
      <figcaption>
        <div>
          <h2>{metric} trend</h2>
          <p className="chart-subtitle">
            Center line {centerLine.toFixed(1)} {unit} · control limits {lowerControlLimit.toFixed(1)}–{upperControlLimit.toFixed(1)} {unit}
          </p>
        </div>
        <div className="chart-legend" aria-label="Chart legend">
          <span><i className="legend-line measurement" /> Measurement</span>
          <span><i className="legend-line limit" /> Control limit</span>
          <span><i className="legend-line center" /> Center line</span>
        </div>
      </figcaption>

      {data.measurements.length === 0 ? (
        <p className="empty-state">No synthetic measurements match the selected filters.</p>
      ) : (
        <svg
          className="spc-chart"
          viewBox={`0 0 ${WIDTH} ${HEIGHT}`}
          role="img"
          aria-labelledby="spc-chart-title spc-chart-description"
        >
          <title id="spc-chart-title">{metric} SPC trend chart</title>
          <desc id="spc-chart-description">
            Synthetic measurements plotted against a center line of {centerLine} {unit}, an upper
            control limit of {upperControlLimit} {unit}, and a lower control limit of{' '}
            {lowerControlLimit} {unit}.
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
          <text x={WIDTH - PADDING.right} y={y(upperControlLimit) - 8} textAnchor="end" className="limit-label">
            UCL {upperControlLimit.toFixed(1)} {unit}
          </text>
          <text x={WIDTH - PADDING.right} y={y(lowerControlLimit) + 18} textAnchor="end" className="limit-label">
            LCL {lowerControlLimit.toFixed(1)} {unit}
          </text>
          {segments.map((segment, segmentIndex) => (
            <polyline
              key={segmentIndex}
              className="measurement-line"
              points={segment
                .map((measurement) => `${x(pointIndex.get(measurement) ?? 0)},${y(measurement.value ?? centerLine)}`)
                .join(' ')}
            />
          ))}
          {data.measurements.map((measurement, index) =>
            measurement.value === null ? null : (
              <circle
                key={`${measurement.timestamp}-${measurement.equipmentId}-${index}`}
                cx={x(index)}
                cy={y(measurement.value)}
                r={measurement.value > upperControlLimit || measurement.value < lowerControlLimit ? 5 : 3.5}
                className={
                  measurement.value > upperControlLimit || measurement.value < lowerControlLimit
                    ? 'measurement-point out-of-control'
                    : 'measurement-point'
                }
              >
                <title>
                  {measurement.equipmentId}, {measurement.lotId}, {formatTime(measurement.timestamp)}:{' '}
                  {measurement.value.toFixed(2)} {unit}
                </title>
              </circle>
            ),
          )}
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
      )}
    </figure>
  );
}

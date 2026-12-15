import { useMemo, useState } from 'react';
import type { SecomSummary } from '../lib/types';

/**
 * Real-data mode: the UCI SECOM dataset, explained in plain words.
 * Real semiconductor production data from 2008; sensor names and
 * units were removed by the donor, so sensors stay anonymous here.
 */
export function SecomPanel({ data }: { data: SecomSummary }) {
  const [sensorId, setSensorId] = useState(data.topSensors[0]?.id);
  const sensor =
    data.topSensors.find((s) => s.id === sensorId) ?? data.topSensors[0];

  const chart = useMemo(() => {
    if (!sensor) return null;
    const points = sensor.series.filter((p) => p.v !== null);
    const values = points.map((p) => p.v as number);
    const low = Math.min(sensor.controlLow, ...values);
    const high = Math.max(sensor.controlHigh, ...values);
    const span = high - low || 1;
    const width = 900;
    const height = 260;
    const x = (i: number) => (i / Math.max(1, points.length - 1)) * width;
    const y = (v: number) => height - ((v - low) / span) * height;
    const path = points
      .map((p, i) => `${i === 0 ? 'M' : 'L'}${x(i).toFixed(1)},${y(p.v as number).toFixed(1)}`)
      .join(' ');
    return { points, path, width, height, y, x };
  }, [sensor]);

  const model = data.model;
  const caught = `${model.truePositives} of ${model.testFails}`;

  return (
    <section className="secom" aria-labelledby="secom-title">
      <div className="panel-card">
        <h2 id="secom-title">Real factory data: SECOM</h2>
        <p>
          This is real data from a semiconductor factory, collected in{' '}
          {data.from.slice(0, 4)}. Each of the {data.units.toLocaleString()}{' '}
          units was measured by {data.sensors} sensors, then tested:{' '}
          {data.passes.toLocaleString()} passed and {data.fails} failed (
          {(data.failRate * 100).toFixed(1)}%). The factory removed the
          sensor names and units before sharing, so sensors are called
          Sensor 1, Sensor 2, and so on. Nothing here is made up.
        </p>
        <dl className="summary-stats" aria-label="SECOM summary">
          <div><dt>Units</dt><dd>{data.units.toLocaleString()}</dd></div>
          <div><dt>Failed</dt><dd>{data.fails}</dd></div>
          <div><dt>Sensors</dt><dd>{data.sensors}</dd></div>
          <div><dt>Usable sensors</dt><dd>{data.usableSensors}</dd></div>
        </dl>
        <p className="source-note">
          {data.usableSensors} of {data.sensors} sensors are usable. The
          rest never change, or are missing too often to trust.
        </p>
      </div>

      <div className="panel-card">
        <h3>Which sensors warn about failure?</h3>
        <p>
          These sensors read clearly different on failed units than on
          passed units. Pick one to see its readings over time. Red dots
          are units that failed the final test. The dashed lines are the
          safe range, worked out from passed units only.
        </p>
        <div className="scenario-grid" role="group" aria-label="Choose a sensor">
          {data.topSensors.map((s) => (
            <button
              key={s.id}
              type="button"
              className={sensor?.id === s.id ? 'scenario active' : 'scenario'}
              aria-pressed={sensor?.id === s.id}
              onClick={() => setSensorId(s.id)}
            >
              {s.id}
            </button>
          ))}
        </div>
        {sensor && chart && (
          <>
            <p>
              <strong>{sensor.id}</strong> (anonymized, unit unknown):
              passed units average {sensor.passMean}, failed units
              average {sensor.failMean}. Missing readings:{' '}
              {sensor.missingPercent}%.
            </p>
            <svg
              className="secom-chart"
              viewBox={`0 0 ${chart.width} ${chart.height}`}
              role="img"
              aria-label={`${sensor.id} readings over time with safe range and failed units marked`}
            >
              <line
                x1="0" x2={chart.width}
                y1={chart.y(sensor.controlHigh)} y2={chart.y(sensor.controlHigh)}
                className="secom-limit"
              />
              <line
                x1="0" x2={chart.width}
                y1={chart.y(sensor.controlLow)} y2={chart.y(sensor.controlLow)}
                className="secom-limit"
              />
              <path d={chart.path} className="secom-line" fill="none" />
              {chart.points.map((p, i) =>
                p.fail ? (
                  <circle
                    key={i}
                    cx={chart.x(i)}
                    cy={chart.y(p.v as number)}
                    r="4"
                    className="secom-fail"
                  />
                ) : null,
              )}
            </svg>
            <p className="source-note">
              Every fourth unit is drawn, in production order from{' '}
              {data.from} to {data.to}.
            </p>
          </>
        )}
      </div>

      <div className="panel-card">
        <h3>Failure rate by week</h3>
        <p>
          The fail rate was not steady. It started high, improved, then
          rose again. That drift is exactly what process monitoring is
          for: catching the change early.
        </p>
        <div className="secom-weeks">
          {data.weekly.map((week) => (
            <div key={week.week} className="secom-week">
              <span>{week.week.slice(5)}</span>
              <div
                className="secom-week-bar"
                style={{ height: `${Math.max(4, week.failRate * 300)}px` }}
                title={`${week.week}: ${week.fails} of ${week.units} failed`}
              />
              <span>{(week.failRate * 100).toFixed(0)}%</span>
            </div>
          ))}
        </div>
      </div>

      <div className="panel-card">
        <h3>Can we predict failures before the final test?</h3>
        <p>
          A simple model learned from the first {model.trainUnits.toLocaleString()}{' '}
          units, then was tested on the next {model.testUnits} units it
          had never seen. It caught {caught} failures before the final
          test. It also raised {model.falsePositives} false alarms, so
          about 1 in {Math.max(2, Math.round(1 / Math.max(model.precision, 0.01)))}{' '}
          alarms was a real failure.
        </p>
        <p>
          That is useful, not magic. Failures are rare and the process
          drifted over time, which makes later units harder to predict.
          The honest score: balanced error rate{' '}
          {(model.balancedErrorRate * 100).toFixed(0)}% (50% is guessing),
          ROC AUC {model.rocAuc.toFixed(2)} (0.50 is guessing, 1.00 is
          perfect).
        </p>
        <p className="source-note">
          {model.kind}. Trained on earlier production, tested on later
          production, so the score cannot cheat by memorising.
        </p>
      </div>

      <p className="source-note">
        Data: {data.attribution}.{' '}
        <a href={data.sourceUrl} target="_blank" rel="noreferrer">
          Dataset page
        </a>
      </p>
    </section>
  );
}

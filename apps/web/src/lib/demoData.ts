import type { DashboardData, DashboardFilters, Measurement, Scenario } from './types';

const equipment = [
  {
    id: 'ETCH-01',
    name: 'Etch Chamber 01',
    area: 'Etch Bay A',
    status: 'running' as const,
    recipe: 'ETCH-OX-42',
    lotId: 'LOT-2401',
    throughputPerHour: 38,
    yieldPercent: 98.7,
    lastSeen: '12 sec ago',
  },
  {
    id: 'LITHO-03',
    name: 'Lithography Scanner 03',
    area: 'Litho Bay B',
    status: 'warning' as const,
    recipe: 'LITHO-193I-7',
    lotId: 'LOT-2402',
    throughputPerHour: 31,
    yieldPercent: 96.9,
    lastSeen: '28 sec ago',
  },
  {
    id: 'MET-02',
    name: 'Metrology Station 02',
    area: 'Metrology Lab',
    status: 'running' as const,
    recipe: 'CD-SEM-18',
    lotId: 'LOT-2401',
    throughputPerHour: 44,
    yieldPercent: 99.2,
    lastSeen: '9 sec ago',
  },
  {
    id: 'DEP-05',
    name: 'Deposition Tool 05',
    area: 'Thin Films',
    status: 'alarm' as const,
    recipe: 'CVD-NIT-11',
    lotId: 'LOT-2403',
    throughputPerHour: 22,
    yieldPercent: 93.4,
    lastSeen: '1 min ago',
  },
];

const baseValues = [
  100.2, 99.8, 100.4, 100.1, 99.7, 100.3, 100.6, 100.0, 99.9, 100.5, 100.2, 99.8,
  100.4, 100.7, 100.1, 99.9, 100.3, 100.5, 100.0, 99.8, 100.2, 100.6, 100.1, 99.9,
];

function scenarioValues(scenario: Scenario): Array<number | null> {
  if (scenario === 'drift') {
    return baseValues.map((value, index) => Number((value + index * 0.16).toFixed(2)));
  }
  if (scenario === 'spike') {
    return baseValues.map((value, index) =>
      index === 15 ? 104.8 : index === 16 ? 103.9 : value,
    );
  }
  if (scenario === 'missing-data') {
    return baseValues.map((value, index) => ([5, 6, 13, 14, 20].includes(index) ? null : value));
  }
  return baseValues;
}

function measurementsFor(filters: DashboardFilters): Measurement[] {
  const selectedEquipment =
    filters.equipmentId === 'all'
      ? equipment
      : equipment.filter((item) => item.id === filters.equipmentId);
  const start = new Date('2026-12-14T08:00:00+01:00');

  return selectedEquipment.flatMap((item, equipmentIndex) =>
    scenarioValues(filters.scenario)
      .map((value, index) => ({
        timestamp: new Date(start.getTime() + index * 15 * 60_000).toISOString(),
        value:
          value === null
            ? null
            : Number((value + equipmentIndex * 0.18 + (item.id === 'DEP-05' ? 0.7 : 0)).toFixed(2)),
        lotId: item.lotId,
        equipmentId: item.id,
      }))
      .filter((measurement) => filters.lotId === 'all' || measurement.lotId === filters.lotId),
  );
}

export function createDemoDashboard(filters: DashboardFilters): DashboardData {
  const scenarioAlert =
    filters.scenario === 'drift'
      ? {
          id: 'AL-SIM-DRIFT',
          severity: 'warning' as const,
          equipmentId: 'LITHO-03',
          lotId: 'LOT-2402',
          rule: 'Nelson Rule 2',
          message: 'Nine consecutive points are trending above the center line.',
          detectedAt: '10:45 CET',
          acknowledged: false,
        }
      : filters.scenario === 'spike'
        ? {
            id: 'AL-SIM-SPIKE',
            severity: 'critical' as const,
            equipmentId: 'ETCH-01',
            lotId: 'LOT-2401',
            rule: 'Western Electric Rule 1',
            message: 'Measurement exceeded the upper control limit.',
            detectedAt: '11:45 CET',
            acknowledged: false,
          }
        : filters.scenario === 'missing-data'
          ? {
              id: 'AL-SIM-GAP',
              severity: 'warning' as const,
              equipmentId: 'MET-02',
              lotId: 'LOT-2401',
              rule: 'Data completeness',
              message: 'Five expected measurements are missing from the stream.',
              detectedAt: '11:15 CET',
              acknowledged: false,
            }
          : null;

  const alerts = [
    ...(scenarioAlert ? [scenarioAlert] : []),
    {
      id: 'AL-1048',
      severity: 'critical' as const,
      equipmentId: 'DEP-05',
      lotId: 'LOT-2403',
      rule: 'Cpk threshold',
      message: 'Process capability dropped below the synthetic review threshold.',
      detectedAt: '11:32 CET',
      acknowledged: false,
    },
    {
      id: 'AL-1047',
      severity: 'warning' as const,
      equipmentId: 'LITHO-03',
      lotId: 'LOT-2402',
      rule: 'Nelson Rule 5',
      message: 'Two of three points are in Zone A or beyond.',
      detectedAt: '11:18 CET',
      acknowledged: true,
    },
    {
      id: 'AL-1046',
      severity: 'info' as const,
      equipmentId: 'MET-02',
      lotId: 'LOT-2401',
      rule: 'Calibration reminder',
      message: 'Synthetic calibration check is due during the next planned stop.',
      detectedAt: '10:58 CET',
      acknowledged: false,
    },
  ].filter(
    (alert) =>
      (filters.equipmentId === 'all' || alert.equipmentId === filters.equipmentId) &&
      (filters.lotId === 'all' || alert.lotId === filters.lotId),
  );

  return {
    generatedAt: new Date().toISOString(),
    synthetic: true,
    equipment:
      filters.equipmentId === 'all'
        ? equipment
        : equipment.filter((item) => item.id === filters.equipmentId),
    measurements: measurementsFor(filters),
    alerts,
    controlLimits: {
      centerLine: 100,
      upperControlLimit: 102,
      lowerControlLimit: 98,
      unit: 'nm',
      metric: 'Critical dimension',
    },
  };
}

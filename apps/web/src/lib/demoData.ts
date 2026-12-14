import type { DashboardData, DashboardFilters, Measurement, Scenario } from './types';

const equipment = [
  {
    id: 'ETCH-01',
    name: 'Etch Chamber 01',
    area: 'Etch Bay A',
    status: 'running' as const,
    recipe: 'ETCH-OX-42',
    shift: 'early' as const,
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
    shift: 'late' as const,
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
    shift: 'early' as const,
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
    shift: 'night' as const,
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

function equipmentFor(filters: DashboardFilters) {
  return equipment.filter(
    (item) =>
      (filters.equipmentId === 'all' || item.id === filters.equipmentId) &&
      (filters.recipe === 'all' || item.recipe === filters.recipe) &&
      (filters.shift === 'all' || item.shift === filters.shift),
  );
}

function measurementsFor(filters: DashboardFilters): Measurement[] {
  const selectedEquipment = equipmentFor(filters);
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
      acknowledgedBy: 'Operator (demo)',
      acknowledgementComment: 'Synthetic trend reviewed; watching next lot.',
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
  ];
  const visibleEquipmentIds = new Set(equipmentFor(filters).map((item) => item.id));
  const visibleAlerts = alerts.filter(
    (alert) =>
      visibleEquipmentIds.has(alert.equipmentId) &&
      (filters.lotId === 'all' || alert.lotId === filters.lotId),
  );

  const lotCatalogue = [
    { id: 'LOT-2401', product: 'Synthetic logic wafer', status: 'In process' },
    { id: 'LOT-2402', product: 'Synthetic memory wafer', status: 'In process' },
    { id: 'LOT-2403', product: 'Synthetic power wafer', status: 'On hold (synthetic review)' },
  ];
  const allMeasurements = measurementsFor({ ...filters, equipmentId: 'all', lotId: 'all', recipe: 'all', shift: 'all' });
  const lots = lotCatalogue
    .filter((lot) => filters.lotId === 'all' || lot.id === filters.lotId)
    .map((lot) => ({
      ...lot,
      measurementCount: allMeasurements.filter((m) => m.lotId === lot.id).length,
      openAlertCount: alerts.filter((a) => a.lotId === lot.id && !a.acknowledged).length,
    }));

  const auditEvents = [
    {
      id: 'AUD-DEMO-3',
      timestamp: '2026-12-14T10:18:00+01:00',
      actor: 'Operator (demo)',
      action: 'Alert acknowledged',
      entityType: 'Alert',
      entityId: 'AL-1047',
      details: 'Synthetic trend reviewed; watching next lot.',
    },
    {
      id: 'AUD-DEMO-2',
      timestamp: '2026-12-14T09:30:00+01:00',
      actor: 'ProcessLens simulator',
      action: 'Simulation generated',
      entityType: 'Scenario',
      entityId: filters.scenario,
      details: 'Synthetic measurements generated for operator review.',
    },
    {
      id: 'AUD-DEMO-1',
      timestamp: '2026-12-14T08:00:00+01:00',
      actor: 'ProcessLens simulator',
      action: 'Demo dataset loaded',
      entityType: 'Dashboard',
      entityId: 'synthetic-demo',
      details: 'Built-in synthetic demo data; no real plant data.',
    },
  ];

  return {
    generatedAt: new Date().toISOString(),
    synthetic: true,
    equipment: equipmentFor(filters),
    measurements: measurementsFor(filters),
    alerts: visibleAlerts,
    lots,
    auditEvents,
    controlLimits: {
      centerLine: 100,
      upperControlLimit: 102,
      lowerControlLimit: 98,
      unit: 'nm',
      metric: 'Critical dimension',
    },
  };
}

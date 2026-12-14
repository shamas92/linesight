export type EquipmentStatus = 'running' | 'warning' | 'alarm' | 'idle';
export type AlertSeverity = 'critical' | 'warning' | 'info';
export type Scenario = 'normal' | 'drift' | 'spike' | 'missing-data';
export type Shift = 'early' | 'late' | 'night';

export interface Equipment {
  id: string;
  name: string;
  area: string;
  status: EquipmentStatus;
  recipe: string;
  shift: Shift;
  lotId: string;
  throughputPerHour: number;
  yieldPercent: number;
  lastSeen: string;
}

export interface Measurement {
  timestamp: string;
  value: number | null;
  lotId: string;
  equipmentId: string;
}

export interface ProcessAlert {
  id: string;
  severity: AlertSeverity;
  equipmentId: string;
  lotId: string;
  rule: string;
  message: string;
  detectedAt: string;
  acknowledged: boolean;
  acknowledgedBy?: string | null;
  acknowledgementComment?: string | null;
}

export interface LotSummary {
  id: string;
  product: string;
  status: string;
  measurementCount: number;
  openAlertCount: number;
}

export interface AuditEvent {
  id: string;
  timestamp: string;
  actor: string;
  action: string;
  entityType: string;
  entityId: string;
  details: string;
}

export interface DashboardData {
  generatedAt: string;
  synthetic: true;
  equipment: Equipment[];
  measurements: Measurement[];
  alerts: ProcessAlert[];
  lots: LotSummary[];
  auditEvents: AuditEvent[];
  controlLimits: {
    centerLine: number;
    upperControlLimit: number;
    lowerControlLimit: number;
    unit: string;
    metric: string;
  };
}

export interface DashboardFilters {
  equipmentId: string;
  lotId: string;
  scenario: Scenario;
  recipe: string;
  shift: string;
}

export type DashboardSource = 'api' | 'demo-fallback';

export interface DashboardResult {
  data: DashboardData;
  source: DashboardSource;
  warning?: string;
}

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

export type Role = 'Viewer' | 'Operator' | 'Admin';

export interface AuthUser {
  authEnabled: boolean;
  username: string;
  role: Role;
  /** True when this identity exists only in this browser (demo mode). */
  demo?: boolean;
}

export interface LoginResponse {
  accessToken: string;
  tokenType: string;
  expiresAt: string;
  username: string;
  role: Role;
}

export interface DashboardResult {
  data: DashboardData;
  source: DashboardSource;
  warning?: string;
  /** True when the API answered 401; the stored token should be cleared. */
  unauthorized?: boolean;
}

export interface SecomSensor {
  id: string;
  column: number;
  missingPercent: number;
  passMean: number;
  failMean: number;
  effectSize: number;
  controlLow: number;
  controlHigh: number;
  series: Array<{ t: string; v: number | null; fail: boolean }>;
}

export interface SecomSummary {
  synthetic: false;
  source: string;
  attribution: string;
  sourceUrl: string;
  units: number;
  sensors: number;
  usableSensors: number;
  fails: number;
  passes: number;
  failRate: number;
  from: string;
  to: string;
  weekly: Array<{ week: string; units: number; fails: number; failRate: number }>;
  topSensors: SecomSensor[];
  model: {
    kind: string;
    trainUnits: number;
    testUnits: number;
    testFails: number;
    truePositives: number;
    falsePositives: number;
    falseNegatives: number;
    trueNegatives: number;
    recall: number;
    specificity: number;
    precision: number;
    balancedErrorRate: number;
    rocAuc: number;
  };
}

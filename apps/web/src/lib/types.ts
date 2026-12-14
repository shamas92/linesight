export type EquipmentStatus = 'running' | 'warning' | 'alarm' | 'idle';
export type AlertSeverity = 'critical' | 'warning' | 'info';
export type Scenario = 'normal' | 'drift' | 'spike' | 'missing-data';

export interface Equipment {
  id: string;
  name: string;
  area: string;
  status: EquipmentStatus;
  recipe: string;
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
}

export interface DashboardData {
  generatedAt: string;
  synthetic: true;
  equipment: Equipment[];
  measurements: Measurement[];
  alerts: ProcessAlert[];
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
}

export type DashboardSource = 'api' | 'demo-fallback';

export interface DashboardResult {
  data: DashboardData;
  source: DashboardSource;
  warning?: string;
}

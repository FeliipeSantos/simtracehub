import type { Accent } from "@/lib/accent";

// Types mirroring the SimTraceHub Cloud API v1 contracts (see docs/api.md / Swagger at /swagger).

export type UserDto = {
  id: string;
  email: string;
  displayName: string;
  role: string;
  units: "metric" | "imperial";
  timeZone: string;
  createdAt: string;
  lastLoginAt: string | null;
  /** Whether other drivers can compare against this driver's laps. */
  shareLaps: boolean;
  /** ISO 3166-1 alpha-2 code, or null. */
  country: string | null;
  emailSystem: boolean;
  emailPersonal: boolean;
  accentColor: Accent;
};

export type FavoriteItem = { code: string; name: string; simulator: string | null; driveTimeMs: number; laps: number };

export type ProfileStats = {
  period: "all" | "3m";
  memberSince: string;
  driveTimeMs: number;
  laps: number;
  validLaps: number;
  cleanRate: number;
  sessions: number;
  favorites: { games: FavoriteItem[]; tracks: FavoriteItem[]; cars: FavoriteItem[] };
};

/** A lap that can be added to the lap view: the driver's own, or one shared by another driver. */
export type LapCandidate = { lap: Lap; session: SessionSummary; driver: string; isMine: boolean };

export type AuthResult = {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
  user: UserDto;
};

export type Paged<T> = { items: T[]; page: number; pageSize: number; totalCount: number; totalPages: number };

export type CatalogRef = { id: string; code: string; name: string };

export type SessionSummary = {
  id: string;
  clientSessionId: string;
  simulator: CatalogRef;
  track: CatalogRef;
  car: CatalogRef;
  sessionType: string | null;
  status: "active" | "completed" | "abandoned";
  startedAt: string;
  endedAt: string | null;
  durationMs: number;
  lapCount: number;
  bestLapMs: number | null;
  deviceId: string | null;
  validLapCount: number;
  /** Time on track: sum of the timed laps. */
  activeTimeMs: number;
};

export type LapResult = {
  sampleCount: number;
  maxSpeedKph: number | null;
  avgSpeedKph: number | null;
  fullThrottleRatio: number | null;
  brakingRatio: number | null;
  computedAt: string;
};

export type Lap = {
  id: string;
  sessionId: string;
  lapNumber: number;
  lapTimeMs: number | null;
  isValid: boolean;
  startedAt: string | null;
  sectorTimesMs: number[];
  result: LapResult | null;
  /** Track surface at the end of the lap, as reported by the game. */
  trackCondition: "dry" | "wet" | null;
  /** Tyre compound as the game names it (e.g. "dry_compound", "soft"). */
  tyreCompound: string | null;
  /** Air and track temperatures (°C) at the end of the lap. */
  airTempC: number | null;
  trackTempC: number | null;
  /** What the lap is, from the pits and flags the game reports (null = not enough to tell). */
  kind: LapKind | null;
};

export type LapKind = "pace" | "out" | "in" | "pit" | "start" | "caution";

export type SessionDetail = { session: SessionSummary; laps: Lap[] };

export type LapHistoryItem = { lap: Lap; session: SessionSummary };

export type Totals = { sessions: number; laps: number; validLaps: number; driveTimeMs: number; tracks: number; cars: number };

export type Dashboard = {
  totals: Totals;
  today: Totals;
  activity: { date: string; laps: number; validLaps: number; driveTimeMs: number }[];
  recentSessions: SessionSummary[];
  personalBests: {
    simulator: string;
    track: string;
    trackName: string;
    car: string;
    carName: string;
    lapTimeMs: number;
    lapId: string;
    sessionId: string;
    setAt: string;
  }[];
  streak: { currentDays: number; longestDays: number; drivenToday: boolean };
  /** Current date in the user's time zone (yyyy-mm-dd). */
  localDate: string;
};

export type SessionAnalytics = {
  sessionId: string;
  timedLaps: number;
  validLaps: number;
  bestLapMs: number | null;
  averageLapMs: number | null;
  consistencyStdDevMs: number | null;
  optimalLapMs: number | null;
  maxSpeedKph: number | null;
  avgSpeedKph: number | null;
  fullThrottleRatio: number | null;
  brakingRatio: number | null;
  sectors: { sector: number; bestMs: number | null; averageMs: number | null }[];
  laps: { lapId: string; lapNumber: number; lapTimeMs: number | null; isValid: boolean; deltaToBestMs: number | null }[];
  /** User's best valid lap for the same simulator + track + car (all sessions). */
  personalBestMs: number | null;
  personalBestLapId: string | null;
  /** Valid laps that measure pace (not pits, race start or yellow); laps of unknown kind count. */
  paceLaps: number;
  unknownKindLaps: number;
  paceAverageMs: number | null;
  /** How much slower each lap is than the one before (ms). Negative = getting faster. */
  paceTrendMsPerLap: number | null;
};

/** A track + car with timed laps (evolution page). */
export type ProgressCombo = { simulator: CatalogRef; track: CatalogRef; car: CatalogRef; sessions: number; bestLapMs: number | null; lastSessionAt: string };

/** One session of the evolution; pace and consistency as on the session page. */
export type ProgressSession = {
  sessionId: string;
  startedAt: string;
  sessionType: string | null;
  timedLaps: number;
  validLaps: number;
  bestLapMs: number | null;
  /** Number of that lap in the session. */
  bestLapNumber: number | null;
  paceLaps: number;
  paceAverageMs: number | null;
  consistencyStdDevMs: number | null;
  optimalLapMs: number | null;
  sectorBestMs: (number | null)[];
  trackCondition: "dry" | "wet" | "mixed" | null;
  /** The best lap beat every earlier session. */
  isRecord: boolean;
};

export type Progress = { simulator: CatalogRef; track: CatalogRef; car: CatalogRef; sessions: ProgressSession[] };

export type LeaderboardEntry = {
  simulator: CatalogRef;
  track: CatalogRef;
  car: CatalogRef;
  lapTimeMs: number;
  sectorTimesMs: number[];
  lapId: string;
  sessionId: string;
  lapNumber: number;
  setAt: string;
  validLaps: number;
};

export type TelemetrySeries = {
  sessionId: string;
  lap: number | null;
  totalSamples: number;
  returnedSamples: number;
  time: string[];
  lapNumber: number[];
  channels: Record<string, (number | null)[]>;
};

export type LapComparison = {
  axis: "distance" | "time";
  laps: {
    lapId: string;
    sessionId: string;
    lapNumber: number;
    lapTimeMs: number | null;
    isValid: boolean;
    track: string;
    car: string;
    sessionStartedAt: string;
    sectorTimesMs: number[];
    deltaToReferenceMs: number | null;
  }[];
  traces: { lapId: string; x: number[]; channels: Record<string, (number | null)[]> }[];
  sectorDeltasMs: (number | null)[];
};

export type Device = {
  id: string;
  name: string;
  appVersion: string | null;
  platform: string | null;
  status: "active" | "revoked";
  keyPrefix: string;
  lastSeenAt: string | null;
  createdAt: string;
  revokedAt: string | null;
};

export type DeviceRegistered = { device: Device; deviceKey: string };

export type Subscription = {
  plan: string;
  planName: string;
  status: string;
  startedAt: string;
  currentPeriodEnd: string | null;
  limits: { maxDevices: number; maxSessionsPerMonth: number | null; telemetryRetentionDays: number; storageLimitMb: number };
  features: string[];
  usage: { activeDevices: number; sessionsThisMonth: number };
};

export type ProblemDetails = {
  status?: number;
  title?: string;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]>;
  correlationId?: string;
};

/** Track limits: left and right edges as [x, z] world points (same axes as the recorded car position). */
export type TrackLimits = {
  trackId: string;
  available: boolean;
  limits: { left: number[][]; right: number[][] } | null;
  updatedAt: string | null;
  requestedByMe: boolean;
  requestedAt: string | null;
};

export type LeaderboardMode = "personal" | "overall";

export type LeaderboardTrackRow = {
  track: CatalogRef;
  bestLapMs: number;
  lapId: string;
  sessionId: string;
  lapNumber: number;
  car: CatalogRef;
  driver: string;
  isMine: boolean;
  setAt: string;
  diffMs: number | null;
  diffPct: number | null;
  trackTimeMs: number | null;
};

export type LeaderboardCarRow = {
  car: CatalogRef;
  bestLapMs: number;
  lapId: string;
  sessionId: string;
  lapNumber: number;
  driver: string;
  isMine: boolean;
  setAt: string;
  diffMs: number | null;
  diffPct: number | null;
  trackTimeMs: number | null;
  totalLaps: number | null;
};

export type LeaderboardLapRow = {
  rank: number;
  lapId: string;
  sessionId: string;
  lapNumber: number;
  lapTimeMs: number;
  sectorTimesMs: number[];
  trackCondition: "dry" | "wet" | null;
  tyreCompound: string | null;
  airTempC: number | null;
  trackTempC: number | null;
  driver: string;
  isMine: boolean;
  sessionStartedAt: string;
  diffMs: number;
  diffPct: number;
  isOverallBest: boolean;
};

export type LeaderboardTracks = { mode: LeaderboardMode; simulator: string; items: LeaderboardTrackRow[] };
export type LeaderboardCars = { mode: LeaderboardMode; simulator: CatalogRef; track: CatalogRef; items: LeaderboardCarRow[] };
export type LeaderboardLaps = {
  mode: LeaderboardMode;
  simulator: CatalogRef;
  track: CatalogRef;
  car: CatalogRef;
  overallBestMs: number | null;
  items: LeaderboardLapRow[];
};

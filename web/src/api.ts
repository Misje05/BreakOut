export type ComparisonOperator = "LessThan" | "GreaterThan";

export interface ConditionKindInfo {
  kind: string;
  category: "PriceMovement" | "Technical" | "Fundamental";
  label: string;
  description: string;
  isBoolean: boolean;
  unit: string | null;
  defaultPeriod: number | null;
  periodLabel: string | null;
  defaultOperator: ComparisonOperator;
  defaultThreshold: number | null;
}

export interface Condition {
  kind: string;
  operator: ComparisonOperator;
  threshold: number | null;
  period: number | null;
}

export interface Strategy {
  id: number;
  name: string;
  isActive: boolean;
  description: string;
  matchingCount: number;
  updatedAt: string;
  conditions: Condition[];
}

export interface StrategyInput {
  name: string;
  isActive: boolean;
  conditions: Condition[];
}

export interface SignalRow {
  id: number;
  strategyId: number;
  strategyName: string;
  ticker: string;
  instrumentName: string;
  triggeredAt: string;
  tradingDate: string;
  message: string;
  notifiedAt: string | null;
}

export interface InstrumentRow {
  id: number;
  ticker: string;
  name: string;
  exchange: string;
  isActive: boolean;
  lastBarDate: string | null;
  barCount: number;
}

export interface ScreeningRunRow {
  id: number;
  trigger: "Scheduled" | "Manual";
  status: "Pending" | "Running" | "Completed" | "Failed";
  requestedAt: string;
  startedAt: string | null;
  completedAt: string | null;
  summary: string | null;
  error: string | null;
}

export class UnauthorizedError extends Error {}

async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
  const res = await fetch(url, {
    method,
    credentials: "same-origin",
    headers: body === undefined ? undefined : { "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (res.status === 401 && !url.endsWith("/login")) throw new UnauthorizedError();
  if (!res.ok) {
    let message = `Feil ${res.status}`;
    try {
      const problem = await res.json();
      message = problem.detail ?? problem.title ?? message;
    } catch {
      /* not JSON */
    }
    throw new Error(message);
  }
  if (res.status === 204 || res.headers.get("content-length") === "0") return undefined as T;
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

export const api = {
  me: () => request<{ name: string }>("GET", "/api/auth/me"),
  login: (password: string) => request<void>("POST", "/api/auth/login", { password }),
  logout: () => request<void>("POST", "/api/auth/logout"),

  kinds: () => request<ConditionKindInfo[]>("GET", "/api/conditions/kinds"),
  strategies: () => request<Strategy[]>("GET", "/api/strategies"),
  createStrategy: (s: StrategyInput) => request<Strategy>("POST", "/api/strategies", s),
  updateStrategy: (id: number, s: StrategyInput) => request<Strategy>("PUT", `/api/strategies/${id}`, s),
  setActive: (id: number, isActive: boolean) => request<void>("PUT", `/api/strategies/${id}/active`, { isActive }),
  deleteStrategy: (id: number) => request<void>("DELETE", `/api/strategies/${id}`),

  signals: () => request<SignalRow[]>("GET", "/api/signals?take=100"),
  instruments: () => request<InstrumentRow[]>("GET", "/api/instruments"),
  runs: () => request<ScreeningRunRow[]>("GET", "/api/screening/runs"),
  runNow: () => request<{ id: number }>("POST", "/api/screening/run"),
};

const dateTime = new Intl.DateTimeFormat("nb-NO", { dateStyle: "short", timeStyle: "short" });
const date = new Intl.DateTimeFormat("nb-NO", { dateStyle: "medium" });
export const fmtDateTime = (iso: string) => dateTime.format(new Date(iso));
export const fmtDate = (isoDate: string) => date.format(new Date(isoDate + "T12:00:00"));

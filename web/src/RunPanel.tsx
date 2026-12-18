import { useCallback, useEffect, useState } from "react";
import { api, fmtDateTime, GROUP_LABEL, type CallEstimate, type ScreeningGroup, type ScreeningRunRow } from "./api.ts";

const STATUS: Record<ScreeningRunRow["status"], string> = {
  Pending: "I kø",
  Running: "Kjører",
  Completed: "Fullført",
  Failed: "Feilet",
};

const GROUPS: ScreeningGroup[] = ["Daily", "Saturday", "Sunday"];

/**
 * Latest screening run plus a "run now" button. Runs today's group by default; another group can be chosen,
 * with the provider calls it will use shown before running. Polls while a run is pending or running.
 */
export function RunPanel({ onError }: { onError: (e: unknown) => void }) {
  const [runs, setRuns] = useState<ScreeningRunRow[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [group, setGroup] = useState<ScreeningGroup | null>(null);
  const [estimate, setEstimate] = useState<CallEstimate | null>(null);

  const load = useCallback(() => api.runs().then(setRuns, onError), [onError]);
  const loadEstimate = useCallback(
    (g: ScreeningGroup | null) =>
      api.estimate(g ?? undefined).then((e) => {
        setEstimate(e);
        setGroup((current) => current ?? e.todayGroup);
      }, onError),
    [onError],
  );
  const busy = runs[0]?.status === "Pending" || runs[0]?.status === "Running";

  useEffect(() => {
    load();
  }, [load]);

  useEffect(() => {
    loadEstimate(group);
  }, [group, loadEstimate, busy]);

  useEffect(() => {
    if (!busy) return;
    const t = setInterval(load, 3000);
    return () => clearInterval(t);
  }, [busy, load]);

  async function runNow() {
    setError(null);
    try {
      await api.runNow(group ?? undefined);
      await load();
    } catch (e) {
      onError(e);
      setError(e instanceof Error ? e.message : String(e));
    }
  }

  const last = runs[0];
  return (
    <section className="run-panel">
      <div className="run-status">
        {last ? (
          <>
            <span className={`pill ${last.status.toLowerCase()}`}>{STATUS[last.status]}</span>
            <span className="muted">
              {last.trigger === "Manual" ? "Manuell" : "Planlagt"} screening ({GROUP_LABEL[last.group].toLowerCase()}) ·{" "}
              {fmtDateTime(last.completedAt ?? last.startedAt ?? last.requestedAt)}
            </span>
            {last.summary && <span className="run-summary">{last.summary}</span>}
            {last.error && <span className="error">{last.error}</span>}
          </>
        ) : (
          <span className="muted">
            Ingen screening kjørt ennå. Den kjører automatisk hver dag: hverdagsgruppen mandag–fredag, helgegruppene lørdag og søndag.
          </span>
        )}
        {estimate && <span className="run-summary">{estimate.text}</span>}
        {error && <span className="error">{error}</span>}
      </div>
      <div className="run-actions">
        <select
          aria-label="Gruppe"
          value={group ?? ""}
          onChange={(e) => setGroup(e.target.value as ScreeningGroup)}
          disabled={busy || group === null}
        >
          {GROUPS.map((g) => (
            <option key={g} value={g}>
              {GROUP_LABEL[g]}
              {estimate?.todayGroup === g ? " (i dag)" : ""}
            </option>
          ))}
        </select>
        <button className="primary" onClick={runNow} disabled={busy}>
          {busy ? "Kjører …" : "Kjør screening nå"}
        </button>
      </div>
    </section>
  );
}

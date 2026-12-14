import { useCallback, useEffect, useState } from "react";
import { api, fmtDateTime, type ScreeningRunRow } from "./api.ts";

const STATUS: Record<ScreeningRunRow["status"], string> = {
  Pending: "I kø",
  Running: "Kjører",
  Completed: "Fullført",
  Failed: "Feilet",
};

/** Latest screening run plus a "run now" button. Polls while a run is pending or running. */
export function RunPanel({ onError }: { onError: (e: unknown) => void }) {
  const [runs, setRuns] = useState<ScreeningRunRow[]>([]);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => api.runs().then(setRuns, onError), [onError]);
  const busy = runs[0]?.status === "Pending" || runs[0]?.status === "Running";

  useEffect(() => {
    load();
  }, [load]);

  useEffect(() => {
    if (!busy) return;
    const t = setInterval(load, 3000);
    return () => clearInterval(t);
  }, [busy, load]);

  async function runNow() {
    setError(null);
    try {
      await api.runNow();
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
              {last.trigger === "Manual" ? "Manuell" : "Planlagt"} screening · {fmtDateTime(last.completedAt ?? last.startedAt ?? last.requestedAt)}
            </span>
            {last.summary && <span className="run-summary">{last.summary}</span>}
            {last.error && <span className="error">{last.error}</span>}
          </>
        ) : (
          <span className="muted">Ingen screening kjørt ennå. Den kjører automatisk hver hverdag etter børsslutt.</span>
        )}
        {error && <span className="error">{error}</span>}
      </div>
      <button className="primary" onClick={runNow} disabled={busy}>
        {busy ? "Kjører …" : "Kjør screening nå"}
      </button>
    </section>
  );
}

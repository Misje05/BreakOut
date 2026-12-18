import { useCallback, useEffect, useState } from "react";
import { api, fmtDate, type ConditionKindInfo, type Strategy, type StrategyMatches } from "./api.ts";
import { StrategyEditor } from "./StrategyEditor.tsx";

type Editing = { mode: "new" } | { mode: "edit"; strategy: Strategy } | null;

export function StrategiesPage({ onError }: { onError: (e: unknown) => void }) {
  const [strategies, setStrategies] = useState<Strategy[] | null>(null);
  const [kinds, setKinds] = useState<ConditionKindInfo[]>([]);
  const [editing, setEditing] = useState<Editing>(null);
  const [confirmDelete, setConfirmDelete] = useState<number | null>(null);
  const [openMatches, setOpenMatches] = useState<number | null>(null);
  const [matches, setMatches] = useState<StrategyMatches | null>(null);

  const load = useCallback(() => api.strategies().then(setStrategies, onError), [onError]);

  useEffect(() => {
    load();
    api.kinds().then(setKinds, onError);
  }, [load, onError]);

  async function toggle(s: Strategy) {
    try {
      await api.setActive(s.id, !s.isActive);
      await load();
    } catch (e) {
      onError(e);
    }
  }

  async function toggleMatches(id: number) {
    if (openMatches === id) {
      setOpenMatches(null);
      return;
    }
    setOpenMatches(id);
    setMatches(null);
    try {
      setMatches(await api.matches(id));
    } catch (e) {
      setOpenMatches(null);
      onError(e);
    }
  }

  async function remove(id: number) {
    try {
      await api.deleteStrategy(id);
      setConfirmDelete(null);
      await load();
    } catch (e) {
      onError(e);
    }
  }

  if (editing) {
    return (
      <StrategyEditor
        kinds={kinds}
        initial={editing.mode === "edit" ? editing.strategy : null}
        onCancel={() => setEditing(null)}
        onSaved={() => {
          setEditing(null);
          load();
        }}
        onError={onError}
      />
    );
  }

  return (
    <section>
      <div className="section-head">
        <h2>Strategier</h2>
        <button className="primary" onClick={() => setEditing({ mode: "new" })}>
          Ny strategi
        </button>
      </div>

      {strategies === null ? (
        <p className="muted">Laster …</p>
      ) : strategies.length === 0 ? (
        <div className="card empty">Ingen strategier ennå. Lag din første med «Ny strategi».</div>
      ) : (
        <ul className="strategy-list">
          {strategies.map((s) => (
            <li key={s.id} className={`card strategy ${s.isActive ? "" : "paused"}`}>
              <div className="strategy-main">
                <div className="strategy-title">
                  <span className={`dot ${s.isActive ? "on" : "off"}`} aria-hidden="true" />
                  <h3>{s.name}</h3>
                  {s.isActive && s.matchingCount > 0 ? (
                    <button className="link-button small" onClick={() => toggleMatches(s.id)} aria-expanded={openMatches === s.id}>
                      {s.matchingCount} treff nå
                    </button>
                  ) : (
                    <span className="muted small">{s.isActive ? `${s.matchingCount} treff nå` : "Pauset"}</span>
                  )}
                </div>
                <p className="rule">{s.description}</p>
              </div>
              <div className="strategy-actions">
                <button onClick={() => toggle(s)}>{s.isActive ? "Pause" : "Aktiver"}</button>
                <button onClick={() => setEditing({ mode: "edit", strategy: s })}>Rediger</button>
                {confirmDelete === s.id ? (
                  <>
                    <button className="danger" onClick={() => remove(s.id)}>Bekreft sletting</button>
                    <button className="ghost" onClick={() => setConfirmDelete(null)}>Avbryt</button>
                  </>
                ) : (
                  <button className="ghost" onClick={() => setConfirmDelete(s.id)}>Slett</button>
                )}
              </div>
              {openMatches === s.id && <MatchList data={matches} />}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

/** Stocks matching a strategy right now, with fresh numbers from stored data. */
function MatchList({ data }: { data: StrategyMatches | null }) {
  if (data === null) return <p className="match-list muted">Laster treff …</p>;
  if (!data.hasRun) return <p className="match-list muted">{data.name} har ikke kjørt ennå.</p>;
  if (data.matches.length === 0) return <p className="match-list muted">Ingen aksjer matcher {data.name} nå.</p>;
  return (
    <ul className="match-list">
      {data.matches.map((m) => (
        <li key={m.instrumentId}>
          <strong>{m.ticker}</strong> <span className="muted">{m.name}</span>
          {m.details && <span className="details"> · {m.details}</span>}
          <span className="muted small"> · matcher siden {fmtDate(m.since)}</span>
          {m.group !== "Daily" && m.priceDate && <span className="muted small"> · kurs fra {fmtDate(m.priceDate)}</span>}
        </li>
      ))}
    </ul>
  );
}

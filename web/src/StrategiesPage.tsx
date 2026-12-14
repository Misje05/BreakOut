import { useCallback, useEffect, useState } from "react";
import { api, type ConditionKindInfo, type Strategy } from "./api.ts";
import { StrategyEditor } from "./StrategyEditor.tsx";

type Editing = { mode: "new" } | { mode: "edit"; strategy: Strategy } | null;

export function StrategiesPage({ onError }: { onError: (e: unknown) => void }) {
  const [strategies, setStrategies] = useState<Strategy[] | null>(null);
  const [kinds, setKinds] = useState<ConditionKindInfo[]>([]);
  const [editing, setEditing] = useState<Editing>(null);
  const [confirmDelete, setConfirmDelete] = useState<number | null>(null);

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
                  <span className="muted small">{s.isActive ? `${s.matchingCount} treff nå` : "Pauset"}</span>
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
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

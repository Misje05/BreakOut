import { useEffect, useState } from "react";
import { api, fmtDate, GROUP_LABEL, type InstrumentRow } from "./api.ts";

export function InstrumentsPage({ onError }: { onError: (e: unknown) => void }) {
  const [rows, setRows] = useState<InstrumentRow[] | null>(null);
  const [filter, setFilter] = useState("");

  useEffect(() => {
    api.instruments().then(setRows, onError);
  }, [onError]);

  const q = filter.trim().toLowerCase();
  const shown = rows?.filter((r) => !q || r.ticker.toLowerCase().includes(q) || r.name.toLowerCase().includes(q));

  return (
    <section>
      <div className="section-head">
        <h2>Aksjer</h2>
        <input className="search" placeholder="Søk ticker eller navn" value={filter} onChange={(e) => setFilter(e.target.value)} />
      </div>
      <p className="muted small">Universet styres av <code>data/oslo-universe.csv</code>. Hverdagsaksjene hentes mandag–fredag, helgeaksjene én gang i uken (lørdag eller søndag).</p>
      {shown === undefined ? (
        <p className="muted">Laster …</p>
      ) : (
        <div className="table-wrap card">
          <table>
            <thead>
              <tr>
                <th>Ticker</th>
                <th>Navn</th>
                <th>Gruppe</th>
                <th>Siste kurs</th>
                <th className="right">Dager med data</th>
              </tr>
            </thead>
            <tbody>
              {shown.map((r) => (
                <tr key={r.id} className={r.isActive ? "" : "inactive"}>
                  <td><strong>{r.ticker}</strong></td>
                  <td>{r.name}{!r.isActive && <span className="muted"> (inaktiv)</span>}</td>
                  <td className="nowrap">{GROUP_LABEL[r.group]}</td>
                  <td className="nowrap">{r.lastBarDate ? fmtDate(r.lastBarDate) : <span className="muted">Ingen data</span>}</td>
                  <td className="right">{r.barCount}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

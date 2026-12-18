import { useEffect, useState } from "react";
import { api, fmtDate, fmtDateTime, type SignalRow } from "./api.ts";

export function SignalsPage({ onError }: { onError: (e: unknown) => void }) {
  const [signals, setSignals] = useState<SignalRow[] | null>(null);

  useEffect(() => {
    api.signals().then(setSignals, onError);
  }, [onError]);

  return (
    <section>
      <div className="section-head">
        <h2>Signaler</h2>
        <span className="muted small">Når en aksje går fra å ikke matche til å matche en strategi</span>
      </div>
      {signals === null ? (
        <p className="muted">Laster …</p>
      ) : signals.length === 0 ? (
        <div className="card empty">Ingen signaler ennå.</div>
      ) : (
        <div className="table-wrap card">
          <table>
            <thead>
              <tr>
                <th>Handelsdag</th>
                <th>Strategi</th>
                <th>Aksje</th>
                <th>Detaljer</th>
                <th>Varslet</th>
              </tr>
            </thead>
            <tbody>
              {signals.map((s) => (
                <tr key={s.id}>
                  <td className="nowrap">{fmtDate(s.tradingDate)}</td>
                  <td>
                    {s.strategyName}
                    {s.isInitial && <span className="tag" title="Matchet da strategien ble aktivert, ikke et nytt brudd">Første oversikt</span>}
                  </td>
                  <td className="nowrap"><strong>{s.ticker}</strong> <span className="muted">{s.instrumentName}</span></td>
                  <td>{s.message.replace(`${s.strategyName}: `, "").split(" · ").slice(1).join(" · ")}</td>
                  <td className="nowrap muted">{s.notifiedAt ? fmtDateTime(s.notifiedAt) : "Ikke sendt"}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

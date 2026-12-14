import { useState, type FormEvent } from "react";
import { api, type Condition, type ConditionKindInfo, type Strategy } from "./api.ts";

const CATEGORIES: { id: ConditionKindInfo["category"]; label: string }[] = [
  { id: "PriceMovement", label: "Kursbevegelse" },
  { id: "Technical", label: "Teknisk" },
  { id: "Fundamental", label: "Fundamental" },
];

/** Editable row: numbers kept as strings so the user can type freely ("-", "7,"). */
interface Row {
  key: number;
  kind: string;
  operator: Condition["operator"];
  threshold: string;
  period: string;
}

let nextKey = 1;

function rowFromKind(info: ConditionKindInfo): Row {
  return {
    key: nextKey++,
    kind: info.kind,
    operator: info.defaultOperator,
    threshold: info.defaultThreshold?.toString().replace(".", ",") ?? "",
    period: info.defaultPeriod?.toString() ?? "",
  };
}

function parseNumber(s: string): number | null {
  const n = Number(s.trim().replace(/\s/g, "").replace(",", ".").replace("−", "-"));
  return s.trim() === "" || Number.isNaN(n) ? null : n;
}

export function StrategyEditor(props: {
  kinds: ConditionKindInfo[];
  initial: Strategy | null;
  onCancel: () => void;
  onSaved: () => void;
  onError: (e: unknown) => void;
}) {
  const { kinds, initial } = props;
  const byKind = new Map(kinds.map((k) => [k.kind, k]));

  const [name, setName] = useState(initial?.name ?? "");
  const [isActive, setIsActive] = useState(initial?.isActive ?? true);
  const [rows, setRows] = useState<Row[]>(() =>
    initial
      ? initial.conditions.map((c) => ({
          key: nextKey++,
          kind: c.kind,
          operator: c.operator,
          threshold: c.threshold?.toString().replace(".", ",") ?? "",
          period: c.period?.toString() ?? "",
        }))
      : kinds.length > 0
        ? [rowFromKind(kinds.find((k) => k.kind === "PeRatio") ?? kinds[0])]
        : [],
  );
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const update = (key: number, patch: Partial<Row>) => setRows((rs) => rs.map((r) => (r.key === key ? { ...r, ...patch } : r)));

  function changeKind(key: number, kind: string) {
    const info = byKind.get(kind)!;
    setRows((rs) => rs.map((r) => (r.key === key ? { ...rowFromKind(info), key } : r)));
  }

  async function save(e: FormEvent) {
    e.preventDefault();
    setError(null);

    const conditions: Condition[] = [];
    for (const r of rows) {
      const info = byKind.get(r.kind)!;
      const threshold = info.isBoolean ? null : parseNumber(r.threshold);
      if (!info.isBoolean && threshold === null) return setError(`${info.label}: skriv inn en gyldig grenseverdi.`);
      const period = info.defaultPeriod === null ? null : parseNumber(r.period);
      if (info.defaultPeriod !== null && (period === null || !Number.isInteger(period) || period < 1))
        return setError(`${info.label}: perioden må være et helt tall.`);
      conditions.push({ kind: r.kind, operator: r.operator, threshold, period });
    }

    setBusy(true);
    try {
      const input = { name: name.trim(), isActive, conditions };
      if (initial) await api.updateStrategy(initial.id, input);
      else await api.createStrategy(input);
      props.onSaved();
    } catch (err) {
      props.onError(err);
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className="card editor" onSubmit={save}>
      <h2>{initial ? `Rediger «${initial.name}»` : "Ny strategi"}</h2>

      <label className="field">
        <span>Navn</span>
        <input value={name} onChange={(e) => setName(e.target.value)} placeholder="F.eks. Fallen kjempe" maxLength={100} required />
      </label>

      <div className="conditions">
        <div className="conditions-head">
          <h3>Betingelser</h3>
          <span className="muted small">Alle må være oppfylt</span>
        </div>

        {rows.map((r, i) => {
          const info = byKind.get(r.kind);
          if (!info) return null;
          return (
            <div key={r.key} className="condition-row">
              <span className="and">{i === 0 ? "Hvis" : "og"}</span>
              <select aria-label="Betingelse" value={r.kind} onChange={(e) => changeKind(r.key, e.target.value)}>
                {CATEGORIES.map((cat) => (
                  <optgroup key={cat.id} label={cat.label}>
                    {kinds.filter((k) => k.category === cat.id).map((k) => (
                      <option key={k.kind} value={k.kind}>{k.label}</option>
                    ))}
                  </optgroup>
                ))}
              </select>

              {info.defaultPeriod !== null && (
                <label className="inline">
                  <input
                    aria-label={info.periodLabel ?? "Periode"}
                    className="num short"
                    inputMode="numeric"
                    value={r.period}
                    onChange={(e) => update(r.key, { period: e.target.value })}
                  />
                  <span className="muted small">{info.periodLabel}</span>
                </label>
              )}

              {!info.isBoolean && (
                <>
                  <select aria-label="Operator" value={r.operator} onChange={(e) => update(r.key, { operator: e.target.value as Condition["operator"] })}>
                    <option value="LessThan">under</option>
                    <option value="GreaterThan">over</option>
                  </select>
                  <label className="inline">
                    <input
                      aria-label="Grenseverdi"
                      className="num"
                      inputMode="decimal"
                      value={r.threshold}
                      onChange={(e) => update(r.key, { threshold: e.target.value })}
                    />
                    {info.unit && <span className="muted small">{info.unit}</span>}
                  </label>
                </>
              )}

              <button type="button" className="ghost icon" aria-label="Fjern betingelse" disabled={rows.length === 1}
                onClick={() => setRows((rs) => rs.filter((x) => x.key !== r.key))}>
                ✕
              </button>
              <p className="hint muted small">{info.description}</p>
            </div>
          );
        })}

        <button type="button" onClick={() => kinds.length && setRows((rs) => [...rs, rowFromKind(kinds[0])])} disabled={rows.length >= 20}>
          + Legg til betingelse
        </button>
      </div>

      <label className="checkbox">
        <input type="checkbox" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />
        <span>Aktiv: ta med i screeningen og send varsler</span>
      </label>
      {initial && <p className="muted small">Endrer du reglene, får du en ny oversikt over hva som matcher ved neste kjøring.</p>}

      {error && <p className="error">{error}</p>}
      <div className="editor-actions">
        <button type="button" className="ghost" onClick={props.onCancel}>Avbryt</button>
        <button className="primary" disabled={busy || !name.trim() || rows.length === 0}>
          {busy ? "Lagrer …" : "Lagre"}
        </button>
      </div>
    </form>
  );
}

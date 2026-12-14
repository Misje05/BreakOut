import { useCallback, useEffect, useState } from "react";
import { api, UnauthorizedError } from "./api.ts";
import { Login } from "./Login.tsx";
import { StrategiesPage } from "./StrategiesPage.tsx";
import { SignalsPage } from "./SignalsPage.tsx";
import { InstrumentsPage } from "./InstrumentsPage.tsx";
import { RunPanel } from "./RunPanel.tsx";

type Tab = "strategies" | "signals" | "instruments";
const TABS: { id: Tab; label: string }[] = [
  { id: "strategies", label: "Strategier" },
  { id: "signals", label: "Signaler" },
  { id: "instruments", label: "Aksjer" },
];

export function App() {
  const [auth, setAuth] = useState<"unknown" | "in" | "out">("unknown");
  const [tab, setTab] = useState<Tab>(() => (location.hash.slice(1) as Tab) || "strategies");

  useEffect(() => {
    api.me().then(() => setAuth("in"), () => setAuth("out"));
  }, []);

  useEffect(() => {
    history.replaceState(null, "", "#" + tab);
  }, [tab]);

  /** Wraps API calls in pages: a 401 sends the user back to login. */
  const onError = useCallback((e: unknown) => {
    if (e instanceof UnauthorizedError) setAuth("out");
  }, []);

  if (auth === "unknown") return null;
  if (auth === "out") return <Login onLogin={() => setAuth("in")} />;

  return (
    <div className="shell">
      <header className="topbar">
        <div className="brand">
          <svg viewBox="0 0 32 32" width="26" height="26" aria-hidden="true">
            <rect width="32" height="32" rx="7" fill="var(--accent)" />
            <path d="M7 22l6-6 4 4 8-9" stroke="white" strokeWidth="3" fill="none" strokeLinecap="round" strokeLinejoin="round" />
          </svg>
          <span>Breakout</span>
        </div>
        <nav className="tabs" role="tablist">
          {TABS.map((t) => (
            <button key={t.id} role="tab" aria-selected={tab === t.id} className={tab === t.id ? "tab active" : "tab"} onClick={() => setTab(t.id)}>
              {t.label}
            </button>
          ))}
        </nav>
        <button className="ghost" onClick={() => api.logout().finally(() => setAuth("out"))}>
          Logg ut
        </button>
      </header>

      <main className="content">
        <RunPanel onError={onError} />
        {tab === "strategies" && <StrategiesPage onError={onError} />}
        {tab === "signals" && <SignalsPage onError={onError} />}
        {tab === "instruments" && <InstrumentsPage onError={onError} />}
      </main>

      <footer className="footer">
        Breakout varsler når aksjer treffer reglene du selv har satt. Det er ikke investeringsråd.
      </footer>
    </div>
  );
}

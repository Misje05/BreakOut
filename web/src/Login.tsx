import { useState, type FormEvent } from "react";
import { api } from "./api.ts";

export function Login({ onLogin }: { onLogin: () => void }) {
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await api.login(password);
      onLogin();
    } catch (err) {
      setError(err instanceof Error ? err.message : "Innlogging feilet.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="login">
      <form className="card login-card" onSubmit={submit}>
        <h1>Breakout</h1>
        <p className="muted">Logg inn med passordet fra <code>ADMIN_PASSWORD</code> i <code>.env</code>.</p>
        <label className="field">
          <span>Passord</span>
          <input type="password" autoFocus autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} />
        </label>
        {error && <p className="error">{error}</p>}
        <button className="primary" disabled={busy || !password}>
          {busy ? "Logger inn …" : "Logg inn"}
        </button>
      </form>
    </div>
  );
}

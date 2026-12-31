import { useCallback, useEffect, useState } from "react";
import { api, messageOf } from "../api/client";
import type { AdminPayment, Page } from "../api/types";
import { formatTime } from "../api/labels";
import AdminGate from "../components/AdminGate";

const PAGE = 40;
const STATUSES = ["", "Submitted", "Verified", "Rejected"] as const;
const PURPOSES = ["", "CustomerRegistration", "ProviderRegistration"] as const;
const PURPOSE_LABEL: Record<string, string> = { CustomerRegistration: "Customer", ProviderRegistration: "Provider" };

/** Registration payments. An admin matches the reference against the bank account, then verifies or rejects it. */
export default function AdminPayments() {
  const [status, setStatus] = useState<(typeof STATUSES)[number]>("Submitted");
  const [purpose, setPurpose] = useState<(typeof PURPOSES)[number]>("");
  const [search, setSearch] = useState("");
  const [term, setTerm] = useState("");
  const [rows, setRows] = useState<AdminPayment[] | null>(null);
  const [total, setTotal] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [rejecting, setRejecting] = useState<string | null>(null);
  const [note, setNote] = useState("");

  useEffect(() => {
    const t = setTimeout(() => setTerm(search.trim()), 350);
    return () => clearTimeout(t);
  }, [search]);

  const query = useCallback(
    (skip: number) => {
      const p = new URLSearchParams({ take: String(PAGE), skip: String(skip) });
      if (status) p.set("status", status);
      if (purpose) p.set("purpose", purpose);
      if (term) p.set("search", term);
      return api.get<Page<AdminPayment>>(`/api/admin/payments?${p}`);
    },
    [status, purpose, term],
  );

  const reload = useCallback(async () => {
    try {
      const page = await query(0);
      setRows(page.items);
      setTotal(page.total);
      setError(null);
    } catch (e) {
      setError(messageOf(e));
    }
  }, [query]);

  useEffect(() => {
    setRows(null);
    void reload();
  }, [reload]);

  const more = async () => {
    if (!rows) return;
    try {
      const page = await query(rows.length);
      setRows([...rows, ...page.items]);
      setTotal(page.total);
    } catch (e) {
      setError(messageOf(e));
    }
  };

  const verify = async (p: AdminPayment) => {
    try {
      await api.post(`/api/admin/payments/${p.id}/verify`);
      await reload();
    } catch (e) {
      setError(messageOf(e));
    }
  };

  const reject = async (p: AdminPayment) => {
    try {
      await api.post(`/api/admin/payments/${p.id}/reject`, { note: note.trim() || null });
      setRejecting(null);
      setNote("");
      await reload();
    } catch (e) {
      setError(messageOf(e));
    }
  };

  const money = (p: AdminPayment) => `${p.currency === "INR" ? "₹" : p.currency + " "}${p.amount}`;

  return (
    <AdminGate title="Payments">
      <div className="row wrap">
        <input type="search" value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Search name, email or reference" aria-label="Search payments" />
        <select value={status} onChange={(e) => setStatus(e.target.value as (typeof STATUSES)[number])} aria-label="Status">
          {STATUSES.map((s) => (
            <option key={s} value={s}>
              {s || "Any status"}
            </option>
          ))}
        </select>
        <select value={purpose} onChange={(e) => setPurpose(e.target.value as (typeof PURPOSES)[number])} aria-label="Type">
          {PURPOSES.map((s) => (
            <option key={s} value={s}>
              {s ? PURPOSE_LABEL[s] : "Customers and providers"}
            </option>
          ))}
        </select>
      </div>
      <p className="note">
        Check each reference against your bank account or UPI statement. Verify it if the amount matches, or reject it so the person
        can pay again. Verifying a customer's payment lets them submit requests; verifying a provider's payment approves the provider.
      </p>

      {error && (
        <p className="error" role="alert">
          {error}
        </p>
      )}
      {rows === null && !error && <p className="muted">Loading…</p>}
      {rows && rows.length === 0 && <p>No payments match.</p>}
      {rows && rows.length > 0 && (
        <ul className="rows">
          {rows.map((p) => (
            <li key={p.id} className="offer">
              <div>
                <strong>{p.displayName || p.email || p.phone || "Unnamed"}</strong> · {PURPOSE_LABEL[p.purpose]} · {money(p)}
                <div className="muted">
                  Reference <strong>{p.reference}</strong> · {p.status.toLowerCase()} · {formatTime(p.createdAt)}
                </div>
                <div className="muted">{[p.email, p.phone].filter(Boolean).join(" · ")}</div>
                {p.note && <div className="muted">Note: {p.note}</div>}
                {rejecting === p.id && (
                  <div className="stack">
                    <label htmlFor={`note-${p.id}`}>Message to the person (optional)</label>
                    <input id={`note-${p.id}`} value={note} onChange={(e) => setNote(e.target.value)} maxLength={300} />
                    <div className="row wrap">
                      <button className="btn emergency-lite" onClick={() => void reject(p)}>
                        Reject payment
                      </button>
                      <button className="btn quiet" onClick={() => setRejecting(null)}>
                        Cancel
                      </button>
                    </div>
                  </div>
                )}
              </div>
              {p.status === "Submitted" && rejecting !== p.id && (
                <div className="row">
                  <button className="btn primary" onClick={() => void verify(p)}>
                    {p.purpose === "ProviderRegistration" ? "Verify and approve provider" : "Verify and register customer"}
                  </button>
                  <button className="btn quiet" onClick={() => setRejecting(p.id)}>
                    Reject
                  </button>
                </div>
              )}
            </li>
          ))}
        </ul>
      )}
      {rows && rows.length < total && (
        <p>
          <button className="btn" onClick={() => void more()}>
            Show more ({total - rows.length} left)
          </button>
        </p>
      )}
    </AdminGate>
  );
}

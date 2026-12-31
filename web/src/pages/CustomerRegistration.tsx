import { useEffect, useState, type FormEvent } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api, messageOf } from "../api/client";
import type { Me } from "../api/types";
import { useAuth } from "../auth";
import PaymentQr from "../components/PaymentQr";

interface Draft {
  make: string;
  model: string;
  registrationNumber: string;
  isElectric: boolean;
}

const blank = (): Draft => ({ make: "", model: "", registrationNumber: "", isElectric: false });
const MAX_VEHICLES = 10;

/**
 * Registration in two steps. Step 1: name, email, mobile number and one or more vehicles (saved straight away).
 * Step 2: the QR payment, Rs per vehicle. Someone who stops after step 1 lands on step 2 the next time they sign in.
 */
export default function CustomerRegistration() {
  const { me } = useAuth();

  if (me?.registrationStatus === "Registered") {
    return (
      <main className="signin">
        <h1>You are registered</h1>
        <p className="lead">You can ask for help any time.</p>
        <Link className="btn primary" to="/help">
          Get help
        </Link>
      </main>
    );
  }
  if (me?.registrationStatus === "Pending") return <WaitingForApproval />;
  return me?.registrationStatus === "PaymentDue" ? <PaymentStep /> : <DetailsStep />;
}

// ---------------------------------------------------------------- waiting for the admin

/** Paid, and waiting for an admin to confirm. Checks every 15 seconds, so the page moves on by itself once they do. */
function WaitingForApproval() {
  const { reloadMe } = useAuth();
  useEffect(() => {
    const t = setInterval(() => void reloadMe(), 15000);
    return () => clearInterval(t);
  }, [reloadMe]);

  return (
    <main className="signin">
      <h1>Thank you</h1>
      <p className="lead">
        We have your payment reference. An admin is confirming the payment, and you can ask for help as soon as they approve it. This
        page updates by itself.
      </p>
    </main>
  );
}

// ---------------------------------------------------------------- step 1

function DetailsStep() {
  const { me, setMe } = useAuth();
  const saved = me?.vehicleCount ?? 0;

  const [name, setName] = useState(me?.displayName ?? "");
  const [email, setEmail] = useState(me?.email ?? "");
  const [phone, setPhone] = useState(me?.loginPhone ?? "");
  const [vehicles, setVehicles] = useState<Draft[]>([blank()]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const change = (i: number, patch: Partial<Draft>) =>
    setVehicles((list) => list.map((v, idx) => (idx === i ? { ...v, ...patch } : v)));

  const filled = (v: Draft) => v.make.trim() && v.model.trim() && v.registrationNumber.trim();
  const touched = (v: Draft) => v.make.trim() || v.model.trim() || v.registrationNumber.trim();
  // A customer who already has saved vehicles may leave an untouched row empty.
  const used = vehicles.filter((v) => (saved > 0 ? touched(v) : true));
  const vehiclesOk = used.every(filled) && saved + used.length > 0;
  const ready = name.trim().length >= 2 && email.trim() && phone.trim() && vehiclesOk;

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!ready) return;
    setBusy(true);
    setError(null);
    try {
      // The answer says PaymentDue, so the page switches to the payment step.
      setMe(
        await api.post<Me>("/api/registration/customer", {
          name: name.trim(),
          email: email.trim(),
          phone: phone.trim(),
          vehicles: used.map((v) => ({
            make: v.make.trim(),
            model: v.model.trim(),
            registrationNumber: v.registrationNumber.trim(),
            isElectric: v.isElectric,
          })),
        }),
      );
    } catch (err) {
      setError(messageOf(err));
      setBusy(false);
    }
  };

  return (
    <main>
      <h1>Join as a customer</h1>
      <p className="lead">Step 1 of 2: your details and your vehicles. Next you pay the registration fee by QR code.</p>

      <form onSubmit={submit} className="stack-lg">
        <fieldset className="stack">
          <legend>Your details</legend>
          <label htmlFor="r-name">Name</label>
          <input id="r-name" value={name} onChange={(e) => setName(e.target.value)} maxLength={80} autoComplete="name" required />
          <label htmlFor="r-email">Email address</label>
          <input id="r-email" type="email" value={email} onChange={(e) => setEmail(e.target.value)} maxLength={254} autoComplete="email" autoCapitalize="none" required />
          <label htmlFor="r-phone">Mobile number</label>
          <input id="r-phone" type="tel" value={phone} onChange={(e) => setPhone(e.target.value)} autoComplete="tel" placeholder="98765 43210" required />
        </fieldset>

        <section className="stack">
          <h2>Your vehicles</h2>
          <p className="muted">The registration fee is charged for each vehicle.</p>
          {saved > 0 && <p className="muted">You already have {saved} saved {saved === 1 ? "vehicle" : "vehicles"}. Add more here if you like.</p>}
          {vehicles.map((v, i) => (
            <fieldset key={i} className="stack">
              <legend>Vehicle {i + 1}</legend>
              <label htmlFor={`rv-make-${i}`}>Make</label>
              <input id={`rv-make-${i}`} value={v.make} maxLength={60} onChange={(e) => change(i, { make: e.target.value })} placeholder="Maruti, Tata, Hyundai" />
              <label htmlFor={`rv-model-${i}`}>Model</label>
              <input id={`rv-model-${i}`} value={v.model} maxLength={60} onChange={(e) => change(i, { model: e.target.value })} placeholder="Swift, Nexon, Creta" />
              <label htmlFor={`rv-reg-${i}`}>Registration number</label>
              <input
                id={`rv-reg-${i}`}
                value={v.registrationNumber}
                maxLength={15}
                autoCapitalize="characters"
                onChange={(e) => change(i, { registrationNumber: e.target.value })}
                placeholder="MH12 AB 1234"
              />
              <label className="switch">
                <input type="checkbox" checked={v.isElectric} onChange={(e) => change(i, { isElectric: e.target.checked })} />
                <span>This is an electric vehicle</span>
              </label>
              {vehicles.length > 1 && (
                <button type="button" className="linklike" onClick={() => setVehicles((list) => list.filter((_, idx) => idx !== i))}>
                  Remove this vehicle
                </button>
              )}
            </fieldset>
          ))}
          {saved + vehicles.length < MAX_VEHICLES && (
            <p>
              <button type="button" className="btn" onClick={() => setVehicles((list) => [...list, blank()])}>
                Add another vehicle
              </button>
            </p>
          )}
        </section>

        {error && (
          <p className="error" role="alert">
            {error}
          </p>
        )}
        <button type="submit" className="btn primary" disabled={busy || !ready}>
          {busy ? "Saving…" : "Save and continue to payment"}
        </button>
      </form>
    </main>
  );
}

// ---------------------------------------------------------------- step 2

function PaymentStep() {
  const { setMe } = useAuth();
  const navigate = useNavigate();
  const [reference, setReference] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (reference.trim().length < 8) return;
    setBusy(true);
    setError(null);
    try {
      const updated = await api.post<Me>("/api/registration/customer/payment", { paymentReference: reference.trim() });
      setMe(updated);
      if (updated.registrationStatus === "Registered") navigate("/help", { replace: true });
    } catch (err) {
      setError(messageOf(err));
      setBusy(false);
    }
  };

  return (
    <main>
      <h1>Pay the registration fee</h1>
      <p className="lead">Step 2 of 2: your details and vehicles are saved. Pay by QR code to finish registering.</p>

      <form onSubmit={submit} className="stack-lg">
        <PaymentQr purpose="customer" reference={reference} onReference={setReference} />
        {error && (
          <p className="error" role="alert">
            {error}
          </p>
        )}
        <button type="submit" className="btn primary" disabled={busy || reference.trim().length < 8}>
          {busy ? "Sending…" : "I have paid, complete registration"}
        </button>
      </form>
    </main>
  );
}

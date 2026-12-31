import { useEffect, useState } from "react";
import { QRCodeSVG } from "qrcode.react";
import { api, messageOf } from "../api/client";
import type { PaymentInfo } from "../api/types";

interface Props {
  purpose: "customer" | "provider";
  reference: string;
  onReference: (value: string) => void;
}

const money = (currency: string, amount: number) => `${currency === "INR" ? "₹" : currency + " "}${amount}`;

/** Shows the UPI QR code for the registration fee and asks for the payment reference from the payer's app. */
export default function PaymentQr({ purpose, reference, onReference }: Props) {
  const [info, setInfo] = useState<PaymentInfo | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    api
      .get<PaymentInfo>("/api/registration/payment-info")
      .then(setInfo)
      .catch((e) => setError(messageOf(e)));
  }, []);

  if (error) {
    return (
      <p className="error" role="alert">
        {error}
      </p>
    );
  }
  if (!info) return <p className="muted">Loading payment details…</p>;

  const fee = purpose === "customer" ? info.customerTotal : info.providerFee;
  const uri = purpose === "customer" ? info.customerUri : info.providerUri;
  if (!uri) {
    return (
      <p className="error" role="alert">
        Payments are not set up yet. Please try again later.
      </p>
    );
  }

  return (
    <fieldset className="stack payment">
      <legend>Pay the registration fee</legend>
      <p>
        Scan this QR code with any UPI app (Google Pay, PhonePe, Paytm, your bank app) and pay{" "}
        <strong>{money(info.currency, fee)}</strong> to {info.payeeName}.
      </p>
      {purpose === "customer" && (
        <p className="muted">
          {money(info.currency, info.customerFeePerVehicle)} for each vehicle × {info.vehicleCount}{" "}
          {info.vehicleCount === 1 ? "vehicle" : "vehicles"} = <strong>{money(info.currency, info.customerTotal)}</strong>
        </p>
      )}
      <div className="qr-box" role="img" aria-label="UPI payment QR code">
        <QRCodeSVG value={uri} size={220} />
      </div>
      <p className="muted">
        UPI ID: <strong>{info.upiId}</strong>. On a phone you can also{" "}
        <a href={uri}>open your UPI app</a>.
      </p>
      <label htmlFor="pay-ref">Payment reference (UTR) from your UPI app</label>
      <input
        id="pay-ref"
        value={reference}
        onChange={(e) => onReference(e.target.value)}
        maxLength={40}
        autoCapitalize="characters"
        autoComplete="off"
        placeholder="For example 412345678901"
      />
      <p className="note">
        After you pay, your app shows a transaction or UTR number. Enter it here. We check it against our bank account, so it must
        match the payment you made.
      </p>
    </fieldset>
  );
}

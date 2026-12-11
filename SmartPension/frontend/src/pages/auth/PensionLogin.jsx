import { useEffect, useState } from "react";
import { useLocation, useNavigate } from "react-router-dom";
import { ArrowLeft, KeyRound, LogIn, MessageSquareText, RotateCw, SearchCheck } from "lucide-react";
import { Alert, Button, Input } from "../../components/ui";
import { useAuth } from "../../context/AuthContext";
import { useI18n } from "../../context/PreferencesContext";
import { authApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";

const blank = { pensionId: "", nidNumber: "", dateOfBirth: "" };

/**
 * Pensioner sign-in: Pension ID + NID number + date of birth (as stored in the registry).
 * When they match the registry, a 6-digit code goes to the registry phone; the code signs the person in.
 * The first sign-in opens the customer account from the registry with identity already verified.
 */
export default function PensionLogin() {
  const { t } = useI18n();
  const { pensionLogin } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [form, setForm] = useState(blank);
  const [errors, setErrors] = useState({});
  const [formError, setFormError] = useState("");
  const [challenge, setChallenge] = useState(null);
  const [code, setCode] = useState("");
  const [loading, setLoading] = useState(false);
  const [secondsLeft, setSecondsLeft] = useState(0);

  useEffect(() => {
    if (!challenge) return undefined;
    const tick = () => setSecondsLeft(Math.max(0, Math.round((new Date(challenge.expiresAt) - Date.now()) / 1000)));
    tick();
    const id = setInterval(tick, 1000);
    return () => clearInterval(id);
  }, [challenge]);

  const set = (k) => (e) => { setForm((f) => ({ ...f, [k]: e.target.value })); setErrors((x) => ({ ...x, [k]: undefined })); };

  const start = async (e) => {
    e?.preventDefault();
    const v = {};
    if (!form.pensionId.trim()) v.pensionId = t("common.required");
    if (!/^(\d{10}|\d{13}|\d{17})$/.test(form.nidNumber.trim())) v.nidNumber = t("plog.nidInvalid");
    if (!form.dateOfBirth) v.dateOfBirth = t("common.required");
    setErrors(v);
    if (Object.keys(v).length) return;
    setLoading(true);
    setFormError("");
    try {
      const res = await authApi.pensionStart({ pensionId: form.pensionId.trim(), nidNumber: form.nidNumber.trim(), dateOfBirth: form.dateOfBirth });
      setChallenge(res);
      setCode("");
    } catch (err) {
      setErrors(getFieldErrors(err));
      setFormError(getErrorMessage(err));
    } finally {
      setLoading(false);
    }
  };

  const verify = async (e) => {
    e.preventDefault();
    if (!/^\d{6}$/.test(code.trim())) { setErrors({ code: t("plog.codeInvalid") }); return; }
    setLoading(true);
    setFormError("");
    try {
      await pensionLogin(challenge.requestId, code.trim());
      const from = location.state?.from;
      navigate(from && from.startsWith("/app") ? from : "/app/dashboard", { replace: true });
    } catch (err) {
      setFormError(getErrorMessage(err));
      if (/start again|expired/i.test(getErrorMessage(err))) setChallenge(null);
    } finally {
      setLoading(false);
    }
  };

  if (challenge) {
    const mm = String(Math.floor(secondsLeft / 60)).padStart(1, "0");
    const ss = String(secondsLeft % 60).padStart(2, "0");
    return (
      <form className="stack" onSubmit={verify} noValidate>
        <Alert tone="success" icon={SearchCheck} title={t("plog.found", { name: challenge.firstName })}>
          {challenge.maskedPhone ? t("plog.codeSent", { phone: challenge.maskedPhone }) : t("plog.noPhone")}
        </Alert>
        {challenge.demoCode && (
          <Alert tone="warning" icon={MessageSquareText} title={t("plog.demoTitle")}
            action={<Button size="sm" variant="outline" onClick={() => { setCode(challenge.demoCode); setErrors({}); }}>{t("plog.useCode")}</Button>}>
            {t("plog.demoBody")} <strong className="mono" style={{ fontSize: "1.15em", letterSpacing: 2 }}>{challenge.demoCode}</strong>
          </Alert>
        )}
        {formError && <Alert tone="danger">{formError}</Alert>}
        <Input label={t("plog.code")} inputMode="numeric" autoComplete="one-time-code" maxLength={6} required autoFocus
          value={code} onChange={(e) => { setCode(e.target.value.replace(/\D/g, "").slice(0, 6)); setErrors({}); }}
          error={errors.code} hint={secondsLeft > 0 ? t("plog.expiresIn", { time: `${mm}:${ss}` }) : t("plog.expired")}
          style={{ letterSpacing: 6, fontSize: "1.3rem" }} />
        <Button type="submit" size="lg" block loading={loading} icon={LogIn} disabled={secondsLeft <= 0}>{t("plog.verify")}</Button>
        <div className="row-between">
          <Button variant="ghost" size="sm" icon={ArrowLeft} onClick={() => { setChallenge(null); setFormError(""); }}>{t("plog.changeDetails")}</Button>
          <Button variant="ghost" size="sm" icon={RotateCw} onClick={start} disabled={loading}>{t("plog.resend")}</Button>
        </div>
      </form>
    );
  }

  return (
    <form className="stack" onSubmit={start} noValidate>
      {formError && <Alert tone="danger">{formError}</Alert>}
      <Input label={t("plog.pensionId")} placeholder="DEMO-100001" autoComplete="username" required autoFocus
        value={form.pensionId} onChange={set("pensionId")} error={errors.pensionId} />
      <Input label={t("auth.nid")} hint={t("plog.nidHint")} required inputMode="numeric" maxLength={17}
        value={form.nidNumber} onChange={set("nidNumber")} error={errors.nidNumber} />
      <Input label={t("auth.dob")} type="date" required value={form.dateOfBirth} onChange={set("dateOfBirth")} error={errors.dateOfBirth} />
      <Button type="submit" size="lg" block loading={loading} icon={KeyRound}>{t("plog.sendCode")}</Button>
      <p className="text-xs text-muted">{t("plog.note")}</p>
    </form>
  );
}

import { useEffect, useRef, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { CheckCircle2, KeyRound, MailCheck, Send, XCircle } from "lucide-react";
import AuthLayout from "./AuthLayout";
import { Alert, Button, Input, PasswordInput, Spinner } from "../../components/ui";
import { authApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { patterns, validatePassword } from "../../lib/validators";

export function ForgotPasswordPage() {
  const { t } = useI18n();
  const [email, setEmail] = useState("");
  const [error, setError] = useState("");
  const [sent, setSent] = useState("");
  const [loading, setLoading] = useState(false);

  const submit = async (e) => {
    e.preventDefault();
    if (!patterns.email.test(email.trim())) { setError("Enter a valid email address."); return; }
    setLoading(true); setError("");
    try { setSent((await authApi.forgotPassword(email.trim())).message); }
    catch (err) { setError(getErrorMessage(err)); }
    finally { setLoading(false); }
  };

  return (
    <AuthLayout>
      <div className="stack-lg">
        <div>
          <h1>{t("auth.forgotTitle")}</h1>
          <p className="text-muted mt-2">{t("auth.forgotSub")}</p>
        </div>
        {sent ? (
          <>
            <Alert tone="success" icon={MailCheck} title={t("auth.checkEmail")}>{sent}</Alert>
            <Alert tone="info">{t("auth.devEmailNote")}</Alert>
          </>
        ) : (
          <form className="stack" onSubmit={submit} noValidate>
            <Input label={t("auth.email")} type="email" required value={email} onChange={(e) => { setEmail(e.target.value); setError(""); }} error={error} autoFocus />
            <Button type="submit" icon={Send} loading={loading} block>{t("auth.sendLink")}</Button>
          </form>
        )}
        <Link to="/login" className="text-sm">{t("auth.backToLogin")}</Link>
      </div>
    </AuthLayout>
  );
}

export function ResetPasswordPage() {
  const { t } = useI18n();
  const toast = useToast();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const email = params.get("email") || "";
  const token = params.get("token") || "";
  const welcome = params.get("welcome") === "1";
  const [form, setForm] = useState({ newPassword: "", confirmPassword: "" });
  const [errors, setErrors] = useState({});
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(false);

  const submit = async (e) => {
    e.preventDefault();
    const v = {};
    const pw = validatePassword(form.newPassword);
    if (pw) v.newPassword = pw;
    if (form.confirmPassword !== form.newPassword) v.confirmPassword = "Passwords do not match.";
    setErrors(v);
    if (Object.keys(v).length) return;
    setLoading(true); setError("");
    try {
      const res = await authApi.resetPassword({ email, token, ...form });
      toast.success(res.message);
      navigate("/login", { replace: true });
    } catch (err) { setErrors(getFieldErrors(err)); setError(getErrorMessage(err)); }
    finally { setLoading(false); }
  };

  return (
    <AuthLayout>
      <div className="stack-lg">
        <div>
          <h1>{welcome ? t("auth.welcomeTitle") : t("auth.resetTitle")}</h1>
          <p className="text-muted mt-2">{welcome ? t("auth.welcomeSub") : email}</p>
        </div>
        {!email || !token ? <Alert tone="danger">{t("auth.resetInvalid")}</Alert> : (
          <form className="stack" onSubmit={submit} noValidate>
            {error && <Alert tone="danger">{error}</Alert>}
            <Input label={t("auth.email")} value={email} disabled />
            <PasswordInput label={t("prof.new")} required autoComplete="new-password" value={form.newPassword}
              onChange={(e) => setForm((f) => ({ ...f, newPassword: e.target.value }))} error={errors.newPassword} hint={t("auth.passwordHint")} autoFocus />
            <PasswordInput label={t("auth.confirmPassword")} required autoComplete="new-password" value={form.confirmPassword}
              onChange={(e) => setForm((f) => ({ ...f, confirmPassword: e.target.value }))} error={errors.confirmPassword} />
            <Button type="submit" icon={KeyRound} loading={loading} block>{t("auth.resetBtn")}</Button>
          </form>
        )}
        <Link to="/forgot-password" className="text-sm">{t("auth.sendLink")}</Link>
      </div>
    </AuthLayout>
  );
}

export function VerifyEmailPage() {
  const { t } = useI18n();
  const [params] = useSearchParams();
  const [state, setState] = useState({ loading: true, ok: false, message: "" });
  const started = useRef(false);

  useEffect(() => {
    if (started.current) return; // StrictMode runs effects twice in development; a token can be used once.
    started.current = true;
    const userId = params.get("userId");
    const token = params.get("token");
    if (!userId || !token) { setState({ loading: false, ok: false, message: t("auth.resetInvalid") }); return; }
    authApi.verifyEmail({ userId, token })
      .then((r) => setState({ loading: false, ok: true, message: r.message }))
      .catch((e) => setState({ loading: false, ok: false, message: getErrorMessage(e) }));
  }, [params, t]);

  return (
    <AuthLayout>
      <div className="stack-lg text-center" style={{ alignItems: "center" }}>
        <h1>{t("auth.verifyTitle")}</h1>
        {state.loading ? <Spinner label={t("auth.verifying")} /> : (
          <>
            {state.ok ? <CheckCircle2 size={48} color="var(--c-success)" aria-hidden /> : <XCircle size={48} color="var(--c-danger)" aria-hidden />}
            <p>{state.message}</p>
            <Button to="/">{t("nav.dashboard")}</Button>
          </>
        )}
      </div>
    </AuthLayout>
  );
}

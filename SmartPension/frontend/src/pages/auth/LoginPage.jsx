import { useState } from "react";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { BadgeCheck, Briefcase, Landmark, LogIn, Mail, ShieldCheck, ShieldPlus, UserRound } from "lucide-react";
import AuthLayout from "./AuthLayout";
import PensionLogin from "./PensionLogin";
import { Alert, Button, Input, PasswordInput } from "../../components/ui";
import { portalFor, useAuth } from "../../context/AuthContext";
import { useI18n } from "../../context/PreferencesContext";
import { authApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { patterns } from "../../lib/validators";

const PORTALS = [
  { key: "customer", to: "/login", icon: UserRound },
  { key: "agent", to: "/agent/login", icon: Briefcase },
  { key: "officer", to: "/officer/login", icon: BadgeCheck },
  { key: "admin", to: "/admin/login", icon: ShieldCheck },
];

/** One sign-in screen per portal (customer, agent, claim officer, admin). The API checks the account belongs to the portal. */
export default function LoginPage({ portal = "customer" }) {
  const { t } = useI18n();
  const { login } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [form, setForm] = useState({ email: "", password: "" });
  const [errors, setErrors] = useState({});
  const [formError, setFormError] = useState("");
  const [needsVerify, setNeedsVerify] = useState(false);
  const [resent, setResent] = useState(false);
  const [loading, setLoading] = useState(false);
  // Customers sign in with their pension details by default; email + password stays for other customer accounts.
  const [customerMethod, setMethod] = useState("pension");
  // Staff (agent, claim officer, admin) always sign in with the email + password stored in the database.
  const method = portal === "customer" ? customerMethod : "email";

  const set = (k) => (e) => { setForm((f) => ({ ...f, [k]: e.target.value })); setErrors((x) => ({ ...x, [k]: undefined })); };

  const submit = async (e) => {
    e.preventDefault();
    const next = {};
    if (!patterns.email.test(form.email.trim())) next.email = "Enter a valid email address.";
    if (!form.password) next.password = t("common.required");
    setErrors(next);
    if (Object.keys(next).length) return;

    setLoading(true);
    setFormError("");
    setNeedsVerify(false);
    try {
      const user = await login(form.email.trim(), form.password, portal);
      const base = portalFor(user);
      const from = location.state?.from;
      navigate(from && from.startsWith(base) ? from : `${base}/dashboard`, { replace: true });
    } catch (err) {
      setErrors(getFieldErrors(err));
      setFormError(getErrorMessage(err));
      setNeedsVerify(err?.response?.data?.code === "EMAIL_NOT_VERIFIED");
    } finally {
      setLoading(false);
    }
  };

  const resend = async () => {
    try { await authApi.resendVerification(form.email.trim()); setResent(true); } catch (e) { setFormError(getErrorMessage(e)); }
  };

  return (
    <AuthLayout>
      <div className="stack-lg">
        <div>
          <h1>{t("auth.welcomeBack")}</h1>
          <p className="text-muted mt-2">{portal === "customer" ? t("auth.loginSub") : t("auth.staffLoginSub", { portal: t(`portal.${portal}`) })}</p>
        </div>
        <nav className="segmented" aria-label={t("auth.loginAs")} style={{ flexWrap: "wrap" }}>
          {PORTALS.map((p) => {
            const Icon = p.icon;
            return (
              <button key={p.key} type="button" aria-pressed={portal === p.key} onClick={() => navigate(p.to)}>
                <Icon size={16} aria-hidden /> {t(`portal.${p.key}`)}
              </button>
            );
          })}
        </nav>
        {formError && method === "email" && (
          <Alert tone="danger" action={needsVerify && !resent ? <Button size="sm" variant="outline" onClick={resend}>{t("auth.resend")}</Button> : null}>
            {formError} {resent && t("auth.resendSent")}
          </Alert>
        )}
        {portal === "customer" && (
          <nav className="segmented" aria-label={t("plog.method")}>
            <button type="button" aria-pressed={method === "pension"} onClick={() => setMethod("pension")}>
              <Landmark size={16} aria-hidden /> {t("plog.tab")}
            </button>
            <button type="button" aria-pressed={method === "email"} onClick={() => setMethod("email")}>
              <Mail size={16} aria-hidden /> {t("plog.emailTab")}
            </button>
          </nav>
        )}
        {method === "pension" ? <PensionLogin /> : (
        <form className="stack" onSubmit={submit} noValidate>
          <Input label={t("auth.email")} type="email" autoComplete="username" required value={form.email} onChange={set("email")}
            error={errors.email} autoFocus />
          <PasswordInput label={t("auth.password")} autoComplete="current-password" required value={form.password}
            onChange={set("password")} error={errors.password} />
          <div className="row-between">
            <span />
            <Link to="/forgot-password" className="text-sm">{t("auth.forgot")}</Link>
          </div>
          <Button type="submit" size="lg" block loading={loading} icon={LogIn}>
            {loading ? t("auth.signingIn") : t("auth.login")}
          </Button>
        </form>
        )}
        {portal === "customer" && (
          <div className="card" style={{ padding: 16 }}>
            <div className="row-between">
              <span className="text-muted">{t("auth.noAccount")}</span>
              <Link to="/register" className="btn btn--outline btn--sm"><Mail size={16} aria-hidden /> {t("auth.createAccount")}</Link>
            </div>
            <div className="mt-2">
              <Link to="/plans" className="text-sm"><ShieldPlus size={14} aria-hidden /> {t("auth.browsePlans")}</Link>
            </div>
          </div>
        )}
      </div>
    </AuthLayout>
  );
}

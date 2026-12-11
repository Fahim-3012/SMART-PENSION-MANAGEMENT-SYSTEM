import { useEffect, useState } from "react";
import { KeyRound, MailCheck, Save } from "lucide-react";
import { authApi, customerApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi } from "../../hooks/useApi";
import { useAuth } from "../../context/AuthContext";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Alert, Badge, Button, Card, DataTable, ErrorState, Input, PageHeader, PasswordInput, Segmented, Skeleton, StatusBadge, Textarea } from "../../components/ui";
import { Facts } from "../../components/insurance/Widgets";
import PensionRecordCard from "../../components/insurance/PensionRecordCard";
import { patterns, validatePassword } from "../../lib/validators";

function CustomerDetails() {
  const { t, formatDate, formatMoney } = useI18n();
  const toast = useToast();
  const { data: p, error, reload, setData } = useApi(() => customerApi.profile(), []);
  const [form, setForm] = useState({ phone: "", address: "", occupation: "", monthlyIncome: "", fullNameBn: "" });
  const [errors, setErrors] = useState({});
  const [saving, setSaving] = useState(false);
  const [sent, setSent] = useState(false);

  useEffect(() => {
    if (p) setForm({ phone: p.phone, address: p.address, occupation: p.occupation, monthlyIncome: p.monthlyIncome ?? "", fullNameBn: p.fullNameBn || "" });
  }, [p]);
  const set = (k) => (e) => { setForm((f) => ({ ...f, [k]: e.target.value })); setErrors((x) => ({ ...x, [k]: undefined })); };

  const save = async (e) => {
    e.preventDefault();
    const v = {};
    if (!patterns.phone.test(form.phone.trim())) v.phone = "Enter a valid Bangladeshi mobile number.";
    if (form.address.trim().length < 5) v.address = t("common.required");
    if (form.occupation.trim().length < 2) v.occupation = t("common.required");
    setErrors(v);
    if (Object.keys(v).length) return;
    setSaving(true);
    try {
      setData(await customerApi.updateProfile({ ...form, monthlyIncome: form.monthlyIncome === "" ? null : Number(form.monthlyIncome) }));
      toast.success(t("prof.updated"));
    } catch (err) { setErrors(getFieldErrors(err)); toast.error(getErrorMessage(err)); }
    finally { setSaving(false); }
  };
  const resend = async () => {
    try { await authApi.resendVerification(p.email); setSent(true); toast.success(t("auth.resendSent")); } catch (e) { toast.error(getErrorMessage(e)); }
  };

  if (error) return <Card><ErrorState error={error} onRetry={reload} /></Card>;
  if (!p) return <Skeleton height={300} radius={18} />;

  return (
    <div className="grid grid-2">
      <Card title={t("prof.personal")} actions={<StatusBadge status={p.status} />}>
        <Facts items={[
          [t("common.code"), <span key="c" className="mono">{p.customerCode}</span>],
          [t("auth.fullName"), p.fullName],
          [t("auth.nid"), <span key="n" className="mono">{p.nidNumber}</span>],
          [t("auth.dob"), `${formatDate(p.dateOfBirth)} (${p.age})`],
          [t("auth.gender"), t(`gender.${p.gender}`)],
          [t("dash.kycStatus"), <StatusBadge key="k" status={p.kycStatus} />],
          p.agentName && [t("dash.yourAgent"), `${p.agentName} · ${p.agentPhone}`],
          p.monthlyIncome != null && [t("auth.income"), formatMoney(p.monthlyIncome)],
        ]} />
        <p className="text-sm text-muted mt-4">{t("prof.readOnlyNote")}</p>
      </Card>
      <Card title={t("prof.contact")}>
        <form className="stack" onSubmit={save} noValidate>
          <div className="row-between">
            <Input className="grow" label={t("common.email")} value={p.email} disabled />
          </div>
          {p.emailConfirmed ? <Badge tone="success">{t("prof.emailVerified")}</Badge> : (
            <Alert tone="warning" action={!sent && <Button size="sm" variant="outline" icon={MailCheck} onClick={resend}>{t("prof.resendVerify")}</Button>}>
              {t("prof.emailNotVerified")}
            </Alert>
          )}
          <Input label={t("auth.mobile")} type="tel" required value={form.phone} onChange={set("phone")} error={errors.phone} />
          <Input label={t("auth.fullNameBn")} value={form.fullNameBn} onChange={set("fullNameBn")} lang="bn" />
          <Input label={t("auth.occupation")} required value={form.occupation} onChange={set("occupation")} error={errors.occupation} />
          <Input label={t("auth.income")} type="number" min="0" value={form.monthlyIncome} onChange={set("monthlyIncome")} />
          <Textarea label={t("auth.address")} required rows={3} value={form.address} onChange={set("address")} error={errors.address} />
          <Button type="submit" icon={Save} loading={saving} style={{ alignSelf: "flex-start" }}>{t("common.save")}</Button>
        </form>
      </Card>
    </div>
  );
}

function StaffDetails() {
  const { t, formatDateTime } = useI18n();
  const { user, refresh } = useAuth();
  const toast = useToast();
  const [form, setForm] = useState({ fullName: user?.fullName || "", phone: "" });
  const [saving, setSaving] = useState(false);
  const save = async (e) => {
    e.preventDefault();
    setSaving(true);
    try { await authApi.updateStaffProfile({ fullName: form.fullName, phone: form.phone || null }); await refresh(); toast.success(t("prof.updated")); }
    catch (err) { toast.error(getErrorMessage(err)); }
    finally { setSaving(false); }
  };
  return (
    <div className="grid grid-2">
      <Card title={t("prof.personal")}>
        <Facts items={[
          [t("common.email"), user?.email],
          [t("adm.role"), user?.roles.map((r) => t(`role.${r}`)).join(", ")],
          (user?.agentCode || user?.officerCode) && [t("common.code"), <span key="c" className="mono">{user.agentCode || user.officerCode}</span>],
          [t("prof.lastLogin"), formatDateTime(user?.lastLoginAt)],
        ]} />
      </Card>
      <Card title={t("prof.contact")}>
        <form className="stack" onSubmit={save} noValidate>
          <Input label={t("common.name")} value={form.fullName} onChange={(e) => setForm((f) => ({ ...f, fullName: e.target.value }))} />
          <Input label={t("auth.mobile")} type="tel" value={form.phone} placeholder="01XXXXXXXXX" onChange={(e) => setForm((f) => ({ ...f, phone: e.target.value }))} />
          <Button type="submit" icon={Save} loading={saving} style={{ alignSelf: "flex-start" }}>{t("common.save")}</Button>
        </form>
      </Card>
    </div>
  );
}

function ChangePassword() {
  const { t } = useI18n();
  const toast = useToast();
  const { user, refresh } = useAuth();
  // Accounts opened from the pensioner registry sign in with OTP and have no password until they set one here.
  const hasPassword = user?.hasPassword !== false;
  const blank = { currentPassword: "", newPassword: "", confirmPassword: "" };
  const [form, setForm] = useState(blank);
  const [errors, setErrors] = useState({});
  const [saving, setSaving] = useState(false);
  const set = (k) => (e) => { setForm((f) => ({ ...f, [k]: e.target.value })); setErrors((x) => ({ ...x, [k]: undefined })); };

  const submit = async (e) => {
    e.preventDefault();
    const v = {};
    if (hasPassword && !form.currentPassword) v.currentPassword = t("common.required");
    const pw = validatePassword(form.newPassword);
    if (pw) v.newPassword = pw;
    if (form.confirmPassword !== form.newPassword) v.confirmPassword = "Passwords do not match.";
    setErrors(v);
    if (Object.keys(v).length) return;
    setSaving(true);
    try { await authApi.changePassword(form); toast.success(t("prof.pwChanged")); setForm(blank); if (!hasPassword) refresh(); }
    catch (err) { setErrors(getFieldErrors(err)); toast.error(getErrorMessage(err)); }
    finally { setSaving(false); }
  };

  return (
    <Card title={t("prof.security")}>
      <form className="stack" onSubmit={submit} noValidate style={{ maxWidth: 460 }}>
        {hasPassword
          ? <PasswordInput label={t("prof.current")} required autoComplete="current-password" value={form.currentPassword} onChange={set("currentPassword")} error={errors.currentPassword} />
          : <Alert tone="info">{t("plog.setPassword")}</Alert>}
        <PasswordInput label={t("prof.new")} required autoComplete="new-password" value={form.newPassword} onChange={set("newPassword")} error={errors.newPassword} hint={t("auth.passwordHint")} />
        <PasswordInput label={t("auth.confirmPassword")} required autoComplete="new-password" value={form.confirmPassword} onChange={set("confirmPassword")} error={errors.confirmPassword} />
        <Button type="submit" icon={KeyRound} loading={saving} style={{ alignSelf: "flex-start" }}>{t("prof.security")}</Button>
      </form>
    </Card>
  );
}

export function LoginHistoryTable({ rows, loading }) {
  const { t, formatDateTime } = useI18n();
  const label = (a) => (t(`prof.event.${a}`) === `prof.event.${a}` ? a : t(`prof.event.${a}`));
  return (
    <DataTable loading={loading} rows={(rows || []).map((r, i) => ({ ...r, id: i }))} columns={[
      { key: "action", header: t("prof.event"), render: (r) => <Badge tone={r.action === "Auth.Login" ? "success" : r.action.includes("Fail") || r.action.includes("Lock") ? "danger" : "neutral"}>{label(r.action)}</Badge> },
      { key: "createdAt", header: t("common.date"), render: (r) => formatDateTime(r.createdAt) },
      { key: "ipAddress", header: t("adm.ip"), render: (r) => <span className="mono text-sm">{r.ipAddress || "—"}</span> },
      { key: "userAgent", header: t("prof.device"), render: (r) => <span className="text-xs text-muted">{(r.userAgent || "—").slice(0, 70)}</span> },
    ]} />
  );
}

export default function ProfilePage() {
  const { t, lang, update, fontSize } = useI18n();
  const { user, isCustomer } = useAuth();
  const toast = useToast();
  const history = useApi(() => authApi.loginHistory(), []);

  const setLang = async (v) => {
    update({ lang: v });
    try { await authApi.setLanguage(v); } catch (e) { toast.error(getErrorMessage(e)); }
  };

  return (
    <div className="stack-lg">
      <PageHeader title={t("prof.title")} subtitle={user?.email} />
      {isCustomer && <PensionRecordCard />}
      {isCustomer ? <CustomerDetails /> : <StaffDetails />}
      <div className="grid grid-2">
        <ChangePassword />
        <Card title={t("prof.preferences")}>
          <div className="stack">
            <div className="stack-sm">
              <span className="field__label">{t("prof.language")}</span>
              <Segmented label={t("prof.language")} value={lang} onChange={setLang} options={[{ value: "en", label: "English" }, { value: "bn", label: "বাংলা" }]} />
            </div>
            <div className="stack-sm">
              <span className="field__label">{t("top.fontSize")}</span>
              <Segmented label={t("top.fontSize")} value={fontSize} onChange={(v) => update({ fontSize: v })}
                options={[{ value: "normal", label: "A" }, { value: "large", label: "A+" }, { value: "xlarge", label: "A++" }]} />
            </div>
            <Alert tone="info">{t("auth.secure")}</Alert>
          </div>
        </Card>
      </div>
      <Card flush title={t("prof.loginHistory")}>
        <LoginHistoryTable rows={history.data} loading={history.loading} />
      </Card>
    </div>
  );
}

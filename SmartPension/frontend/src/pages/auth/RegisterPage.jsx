import { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { ArrowLeft, ArrowRight, MailCheck, UserPlus } from "lucide-react";
import AuthLayout from "./AuthLayout";
import { Alert, Button, Checkbox, Input, PasswordInput, Select, Stepper, Textarea } from "../../components/ui";
import { homeFor, useAuth } from "../../context/AuthContext";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { matches, minLen, patterns, required, validate, validatePassword } from "../../lib/validators";
import { GENDERS } from "../../lib/format";
import { Facts } from "../../components/insurance/Widgets";

const STEP_FIELDS = [
  ["fullName", "fullNameBn", "nidNumber", "dateOfBirth", "gender", "occupation", "monthlyIncome"],
  ["phone", "address"],
  ["email", "password", "confirmPassword", "acceptedTerms"],
];

function ageOf(dob) {
  const d = new Date(dob);
  const n = new Date();
  let a = n.getFullYear() - d.getFullYear();
  if (n < new Date(n.getFullYear(), d.getMonth(), d.getDate())) a--;
  return a;
}

/** Customer self-registration in three short steps. */
export default function RegisterPage() {
  const { t, lang, formatDate, formatMoney } = useI18n();
  const { register } = useAuth();
  const toast = useToast();
  const navigate = useNavigate();
  const [step, setStep] = useState(0);
  const [form, setForm] = useState({
    fullName: "", fullNameBn: "", nidNumber: "", dateOfBirth: "", gender: "", occupation: "", monthlyIncome: "",
    phone: "", address: "", email: "", password: "", confirmPassword: "", acceptedTerms: false,
  });
  const [errors, setErrors] = useState({});
  const [formError, setFormError] = useState("");
  const [loading, setLoading] = useState(false);
  const [pending, setPending] = useState("");

  const set = (k) => (e) => { const v = e?.target ? e.target.value : e; setForm((f) => ({ ...f, [k]: v })); setErrors((x) => ({ ...x, [k]: undefined })); };

  const rules = [
    {
      fullName: [required(t("common.required")), minLen(3, t("common.required"))],
      nidNumber: [required(t("common.required")), matches(patterns.nid, t("auth.nidHint"))],
      dateOfBirth: [required(t("common.required")), [(v) => !v || ageOf(v) >= 18, t("auth.age18")]],
      gender: [required(t("common.required"))],
      occupation: [required(t("common.required"))],
    },
    {
      phone: [required(t("common.required")), matches(patterns.phone, "Enter a valid Bangladeshi mobile number.")],
      address: [required(t("common.required")), minLen(5, t("common.required"))],
    },
    {
      email: [required(t("common.required")), matches(patterns.email, "Enter a valid email address.")],
      password: [[(v) => !validatePassword(v), validatePassword(form.password) || ""]],
      confirmPassword: [[(v, all) => v === all.password, "Passwords do not match."]],
      acceptedTerms: [[(v) => v === true, t("common.required")]],
    },
  ];

  const next = () => {
    const v = validate(form, rules[step]);
    setErrors(v);
    if (!Object.keys(v).length) setStep((s) => s + 1);
  };

  const submit = async (e) => {
    e.preventDefault();
    const v = validate(form, rules[2]);
    setErrors(v);
    if (Object.keys(v).length) return;
    setLoading(true);
    setFormError("");
    try {
      const res = await register({
        ...form, email: form.email.trim(), fullName: form.fullName.trim(),
        monthlyIncome: form.monthlyIncome === "" ? null : Number(form.monthlyIncome), preferredLanguage: lang,
      });
      if (res?.pendingVerification) { setPending(res.message); return; }
      toast.success(t("auth.registered"));
      navigate(homeFor(res), { replace: true });
    } catch (err) {
      const fe = getFieldErrors(err);
      setErrors(fe);
      setFormError(getErrorMessage(err));
      const bad = STEP_FIELDS.findIndex((fields) => fields.some((f) => fe[f]));
      if (bad >= 0 && bad < step) setStep(bad);
    } finally {
      setLoading(false);
    }
  };

  if (pending) {
    return (
      <AuthLayout>
        <div className="stack-lg text-center" style={{ alignItems: "center" }}>
          <MailCheck size={48} color="var(--c-secondary)" aria-hidden />
          <h1>{t("auth.checkEmail")}</h1>
          <p className="text-muted">{pending}</p>
          <Alert tone="info">{t("auth.devEmailNote")}</Alert>
          <Button to="/login">{t("auth.backToLogin")}</Button>
        </div>
      </AuthLayout>
    );
  }

  return (
    <AuthLayout wide>
      <div className="stack-lg">
        <div>
          <h1>{t("auth.registerTitle")}</h1>
          <p className="text-muted mt-2">{t("auth.registerSub")}</p>
        </div>
        <Stepper steps={[t("auth.step1"), t("auth.step2"), t("auth.step3")]} current={step} />
        {formError && <Alert tone="danger">{formError}</Alert>}

        <form className="stack" onSubmit={submit} noValidate>
          {step === 0 && (
            <>
              <div className="form-grid">
                <Input label={t("auth.fullName")} required value={form.fullName} onChange={set("fullName")} error={errors.fullName} autoComplete="name" autoFocus />
                <Input label={t("auth.fullNameBn")} value={form.fullNameBn} onChange={set("fullNameBn")} lang="bn" hint={t("common.optional")} />
                <Input label={t("auth.nid")} required inputMode="numeric" value={form.nidNumber} onChange={set("nidNumber")} error={errors.nidNumber} hint={t("auth.nidHint")} />
                <Input label={t("auth.dob")} type="date" required value={form.dateOfBirth} onChange={set("dateOfBirth")} error={errors.dateOfBirth} />
                <Select label={t("auth.gender")} required value={form.gender} onChange={set("gender")} error={errors.gender} placeholder={t("auth.select")}
                  options={GENDERS.map((g) => ({ value: g, label: t(`gender.${g}`) }))} />
                <Input label={t("auth.occupation")} required value={form.occupation} onChange={set("occupation")} error={errors.occupation} />
                <Input label={t("auth.income")} type="number" min="0" value={form.monthlyIncome} onChange={set("monthlyIncome")} hint={t("common.optional")} />
              </div>
              <Alert tone="info">{t("auth.nidNotice")}</Alert>
            </>
          )}

          {step === 1 && (
            <div className="form-grid">
              <Input label={t("auth.mobile")} type="tel" required value={form.phone} onChange={set("phone")} error={errors.phone} placeholder="01XXXXXXXXX" autoComplete="tel" autoFocus />
              <Textarea label={t("auth.address")} required rows={3} value={form.address} onChange={set("address")} error={errors.address} />
            </div>
          )}

          {step === 2 && (
            <>
              <div className="form-grid">
                <Input label={t("auth.email")} type="email" required value={form.email} onChange={set("email")} error={errors.email} autoComplete="email" autoFocus />
                <span />
                <PasswordInput label={t("auth.password")} required value={form.password} onChange={set("password")} error={errors.password}
                  hint={t("auth.passwordHint")} autoComplete="new-password" />
                <PasswordInput label={t("auth.confirmPassword")} required value={form.confirmPassword} onChange={set("confirmPassword")}
                  error={errors.confirmPassword} autoComplete="new-password" />
              </div>
              <div className="card" style={{ padding: 16 }}>
                <h3 className="card__title">{t("auth.review")}</h3>
                <Facts items={[
                  [t("auth.fullName"), form.fullName], [t("auth.nid"), form.nidNumber], [t("auth.dob"), form.dateOfBirth && formatDate(form.dateOfBirth)],
                  [t("auth.gender"), form.gender && t(`gender.${form.gender}`)], [t("auth.occupation"), form.occupation],
                  form.monthlyIncome !== "" && [t("auth.income"), formatMoney(form.monthlyIncome)], [t("auth.mobile"), form.phone], [t("auth.address"), form.address],
                ]} />
              </div>
              <Checkbox label={t("auth.agree")} checked={form.acceptedTerms} onChange={set("acceptedTerms")} error={errors.acceptedTerms} />
            </>
          )}

          <div className="row-between">
            {step > 0 ? <Button variant="outline" icon={ArrowLeft} onClick={() => setStep((s) => s - 1)}>{t("common.back")}</Button>
              : <Link to="/login" className="text-sm">{t("auth.haveAccount")} {t("auth.login")}</Link>}
            {step < 2 ? <Button iconRight={ArrowRight} onClick={next}>{t("common.next")}</Button>
              : <Button type="submit" icon={UserPlus} loading={loading}>{loading ? t("auth.registering") : t("auth.register")}</Button>}
          </div>
        </form>
      </div>
    </AuthLayout>
  );
}

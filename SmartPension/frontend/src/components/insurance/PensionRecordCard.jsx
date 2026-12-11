import { BadgeCheck, Landmark } from "lucide-react";
import { customerApi } from "../../api/services";
import { useApi } from "../../hooks/useApi";
import { useI18n } from "../../context/PreferencesContext";
import { Badge, Card } from "../ui";
import { Facts } from "./Widgets";

/** The pensioner registry record a customer account was opened from. Renders nothing for accounts not linked to the registry. */
export default function PensionRecordCard({ compact = false }) {
  const { t, lang, formatDate, formatMoney } = useI18n();
  const { data: r } = useApi(() => customerApi.pensionRecord().catch(() => null), []);
  if (!r) return null;
  const items = compact
    ? [
        [t("plog.pensionId"), <span key="p" className="mono fw-600">{r.pensionId}</span>],
        [t("reg.type"), t(`pensionType.${r.pensionType}`)],
        [t("reg.organization"), r.formerOrganization],
        [t("reg.monthly"), formatMoney(r.monthlyPensionAmount)],
      ]
    : [
        [t("plog.pensionId"), <span key="p" className="mono fw-600">{r.pensionId}</span>],
        [t("auth.fullName"), lang === "bn" && r.fullNameBn ? `${r.fullNameBn} (${r.fullName})` : r.fullName],
        [t("auth.nid"), <span key="n" className="mono">{r.nidNumber}</span>],
        r.employeeId && [t("reg.employeeId"), <span key="e" className="mono">{r.employeeId}</span>],
        [t("auth.dob"), formatDate(r.dateOfBirth)],
        [t("auth.gender"), t(`gender.${r.gender}`)],
        [t("reg.type"), t(`pensionType.${r.pensionType}`)],
        [t("reg.organization"), r.formerOrganization],
        [t("reg.designation"), r.designation],
        [t("reg.retirement"), formatDate(r.retirementDate)],
        [t("reg.monthly"), formatMoney(r.monthlyPensionAmount)],
        r.lastBasicSalary > 0 && [t("reg.basic"), formatMoney(r.lastBasicSalary)],
        [t("common.phone"), r.phone || "—"],
      ];
  return (
    <Card title={t("plog.recordTitle")} subtitle={compact ? undefined : t("plog.recordSub")}
      actions={<Badge tone="success"><BadgeCheck size={14} aria-hidden /> {t("plog.verifiedBadge")}</Badge>}>
      <div className="row" style={{ alignItems: "flex-start", gap: 16 }}>
        {!compact && <Landmark size={28} aria-hidden style={{ color: "var(--c-secondary)", flexShrink: 0 }} />}
        <div className="grow"><Facts items={items} /></div>
      </div>
    </Card>
  );
}

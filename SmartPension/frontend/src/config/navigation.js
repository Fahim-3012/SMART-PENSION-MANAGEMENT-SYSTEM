import {
  BadgeCheck, Banknote, BarChart3, Bell, Bot, Building2, ClipboardCheck, ClipboardList, Coins, FileStack, FileText, FolderKanban,
  HandCoins, HeartHandshake, Landmark, LayoutDashboard, LayoutGrid, LifeBuoy, MessageSquareWarning, Receipt, ScanFace,
  ScrollText, Settings, ShieldCheck, ShieldPlus, UserCog, UserRound, Users, UsersRound, Wallet, Briefcase, PiggyBank,
} from "lucide-react";

/** Sidebar sections per portal. `key` = i18n key; `superOnly` items are hidden for normal admins. */
export const customerNav = [
  {
    section: "nav.main",
    items: [
      { to: "/app/dashboard", key: "nav.dashboard", icon: LayoutDashboard },
      { to: "/app/pension", key: "nav.pension", icon: PiggyBank },
      { to: "/app/plans", key: "nav.plans", icon: ShieldPlus },
      { to: "/app/policies", key: "nav.myPolicies", icon: FileStack },
      { to: "/app/premiums", key: "nav.premiums", icon: Wallet },
      { to: "/app/claims", key: "nav.claims", icon: ClipboardCheck },
    ],
  },
  {
    section: "nav.services",
    items: [
      { to: "/app/identity", key: "nav.identity", icon: ScanFace },
      { to: "/app/bank-accounts", key: "nav.bank", icon: Landmark },
      { to: "/app/nominees", key: "nav.nominees", icon: HeartHandshake },
      { to: "/app/statements", key: "nav.statements", icon: FileText },
      { to: "/app/assistant", key: "nav.assistant", icon: Bot },
    ],
  },
  {
    section: "nav.account",
    items: [
      { to: "/app/notifications", key: "nav.notifications", icon: Bell, badge: "notifications" },
      { to: "/app/support", key: "nav.support", icon: LifeBuoy },
      { to: "/app/profile", key: "nav.profile", icon: UserRound },
    ],
  },
];

export const agentNav = [
  {
    section: "nav.main",
    items: [
      { to: "/agent/dashboard", key: "nav.dashboard", icon: LayoutDashboard },
      { to: "/agent/customers", key: "nav.myCustomers", icon: UsersRound },
      { to: "/agent/policies", key: "nav.agentPolicies", icon: FileStack },
      { to: "/agent/premiums", key: "nav.collections", icon: Wallet },
      { to: "/agent/commissions", key: "nav.commissions", icon: HandCoins },
    ],
  },
  {
    section: "nav.monitoring",
    items: [
      { to: "/agent/plans", key: "nav.plans", icon: ShieldPlus },
      { to: "/agent/reports", key: "nav.reports", icon: BarChart3 },
    ],
  },
  {
    section: "nav.account",
    items: [
      { to: "/agent/notifications", key: "nav.notifications", icon: Bell, badge: "notifications" },
      { to: "/agent/profile", key: "nav.profile", icon: UserRound },
    ],
  },
];

export const officerNav = [
  {
    section: "nav.main",
    items: [
      { to: "/officer/dashboard", key: "nav.dashboard", icon: LayoutDashboard },
      { to: "/officer/claims", key: "nav.claimQueue", icon: ClipboardList },
      { to: "/officer/reports", key: "nav.reports", icon: BarChart3 },
    ],
  },
  {
    section: "nav.account",
    items: [
      { to: "/officer/notifications", key: "nav.notifications", icon: Bell, badge: "notifications" },
      { to: "/officer/profile", key: "nav.profile", icon: UserRound },
    ],
  },
];

export const adminNav = [
  {
    section: "nav.main",
    items: [
      { to: "/admin/dashboard", key: "nav.dashboard", icon: LayoutDashboard },
      { to: "/admin/customers", key: "nav.customers", icon: Users },
      { to: "/admin/registry", key: "nav.registry", icon: Landmark },
      { to: "/admin/applications", key: "nav.applications", icon: FolderKanban },
      { to: "/admin/policies", key: "nav.policies", icon: FileStack },
      { to: "/admin/premiums", key: "nav.adminPremiums", icon: Banknote },
      { to: "/admin/claims", key: "nav.adminClaims", icon: ClipboardCheck },
      { to: "/admin/claim-payments", key: "nav.claimPayments", icon: Receipt },
      { to: "/admin/withdrawals", key: "nav.withdrawals", icon: PiggyBank },
    ],
  },
  {
    section: "nav.products",
    items: [
      { to: "/admin/insurance-types", key: "nav.insuranceTypes", icon: LayoutGrid },
      { to: "/admin/plans", key: "nav.adminPlans", icon: ShieldPlus },
    ],
  },
  {
    section: "nav.verification",
    items: [
      { to: "/admin/identity", key: "nav.identityReview", icon: ScanFace },
      { to: "/admin/bank-verifications", key: "nav.bankVerification", icon: Building2 },
      { to: "/admin/nominees", key: "nav.nominees", icon: HeartHandshake },
      { to: "/admin/complaints", key: "nav.complaints", icon: MessageSquareWarning },
    ],
  },
  {
    section: "nav.staff",
    items: [
      { to: "/admin/agents", key: "nav.agents", icon: Briefcase },
      { to: "/admin/commissions", key: "nav.commissions", icon: Coins },
      { to: "/admin/claim-officers", key: "nav.officers", icon: BadgeCheck },
    ],
  },
  {
    section: "nav.monitoring",
    items: [
      { to: "/admin/reports", key: "nav.reports", icon: BarChart3 },
      { to: "/admin/audit-logs", key: "nav.audit", icon: ScrollText },
    ],
  },
  {
    section: "nav.system",
    items: [
      { to: "/admin/notifications", key: "nav.notifications", icon: Bell, badge: "notifications" },
      { to: "/admin/settings", key: "nav.settings", icon: Settings },
      { to: "/admin/users", key: "nav.users", icon: UserCog, superOnly: true },
      { to: "/admin/profile", key: "nav.profile", icon: ShieldCheck },
    ],
  },
];

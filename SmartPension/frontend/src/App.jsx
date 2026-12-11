import { Navigate, Route, Routes } from "react-router-dom";
import AppShell from "./components/layout/AppShell";
import ProtectedRoute, { GuestRoute } from "./components/layout/ProtectedRoute";
import { adminNav, agentNav, customerNav, officerNav } from "./config/navigation";
import { homeFor, useAuth } from "./context/AuthContext";
import { useI18n } from "./context/PreferencesContext";
import { Spinner } from "./components/ui";

import LoginPage from "./pages/auth/LoginPage";
import RegisterPage from "./pages/auth/RegisterPage";
import { ForgotPasswordPage, ResetPasswordPage, VerifyEmailPage } from "./pages/auth/AccountRecoveryPages";
import PublicPlansPage from "./pages/public/PublicPlansPage";
import NotFoundPage from "./pages/NotFoundPage";

import NotificationsPage from "./pages/shared/NotificationsPage";
import ProfilePage from "./pages/shared/ProfilePage";
import PlansCatalog from "./pages/shared/PlansCatalog";
import ApplyPage from "./pages/shared/ApplyPage";
import PolicyDetailPage from "./pages/shared/PolicyDetailPage";
import ClaimReviewPage from "./pages/shared/ClaimReviewPage";

import DashboardPage from "./pages/customer/DashboardPage";
import PoliciesPage from "./pages/customer/PoliciesPage";
import PremiumsPage from "./pages/customer/PremiumsPage";
import { ClaimsPage, NewClaimPage, ClaimDetailPage } from "./pages/customer/ClaimsPages";
import BankAccountsPage from "./pages/customer/BankAccountsPage";
import NomineesPage from "./pages/customer/NomineesPage";
import IdentityPage from "./pages/customer/IdentityPage";
import { StatementsPage, AssistantPage, SupportPage } from "./pages/customer/ServicePages";
import PensionPage from "./pages/customer/PensionPage";

import { AgentDashboardPage, AgentCommissionsPage, AgentPremiumsPage, AgentReportsPage } from "./pages/agent/AgentPages";
import { AgentCustomersPage, AgentCustomerDetailPage, AgentPoliciesPage } from "./pages/agent/AgentCustomerPages";

import { OfficerDashboardPage, OfficerClaimsPage, OfficerReportsPage } from "./pages/officer/OfficerPages";

import AdminDashboardPage from "./pages/admin/AdminDashboardPage";
import RegistryPage from "./pages/admin/RegistryPage";
import WithdrawalsPage from "./pages/admin/WithdrawalsPage";
import { CustomersPage, CustomerDetailPage } from "./pages/admin/CustomerPages";
import { AdminPoliciesPage, AdminPremiumsPage } from "./pages/admin/PolicyAdminPages";
import { AdminClaimsPage, ClaimPaymentsPage } from "./pages/admin/ClaimAdminPages";
import { InsuranceTypesPage, AdminPlansPage } from "./pages/admin/ProductPages";
import { IdentityReviewPage, BankVerificationsPage, AdminNomineesPage, ComplaintsPage } from "./pages/admin/VerificationPages";
import { AgentsPage, CommissionsPage, OfficersPage } from "./pages/admin/StaffPages";
import { ReportsPage, AuditLogsPage, SettingsPage, AdminUsersPage } from "./pages/admin/SystemPages";

function RootRedirect() {
  const { user, initializing } = useAuth();
  if (initializing) return <div style={{ paddingTop: "30vh" }}><Spinner /></div>;
  return <Navigate to={user ? homeFor(user) : "/login"} replace />;
}

export default function App() {
  const { t } = useI18n();
  return (
    <Routes>
      <Route path="/" element={<RootRedirect />} />
      <Route path="/login" element={<GuestRoute><LoginPage key="customer" portal="customer" /></GuestRoute>} />
      <Route path="/agent/login" element={<GuestRoute><LoginPage key="agent" portal="agent" /></GuestRoute>} />
      <Route path="/officer/login" element={<GuestRoute><LoginPage key="officer" portal="officer" /></GuestRoute>} />
      <Route path="/admin/login" element={<GuestRoute><LoginPage key="admin" portal="admin" /></GuestRoute>} />
      <Route path="/register" element={<GuestRoute><RegisterPage /></GuestRoute>} />
      <Route path="/forgot-password" element={<ForgotPasswordPage />} />
      <Route path="/reset-password" element={<ResetPasswordPage />} />
      <Route path="/verify-email" element={<VerifyEmailPage />} />
      <Route path="/plans" element={<PublicPlansPage />} />

      {/* Customer portal */}
      <Route path="/app" element={
        <ProtectedRoute roles={["Customer"]}>
          <AppShell sections={customerNav} basePath="/app" portalLabel={t("role.Customer")} showAssistant />
        </ProtectedRoute>
      }>
        <Route index element={<Navigate to="dashboard" replace />} />
        <Route path="dashboard" element={<DashboardPage />} />
        <Route path="plans" element={<PlansCatalog mode="customer" />} />
        <Route path="plans/:planId/apply" element={<ApplyPage mode="customer" />} />
        <Route path="policies" element={<PoliciesPage />} />
        <Route path="policies/:id" element={<PolicyDetailPage mode="customer" />} />
        <Route path="premiums" element={<PremiumsPage />} />
        <Route path="pension" element={<PensionPage />} />
        <Route path="claims" element={<ClaimsPage />} />
        <Route path="claims/new" element={<NewClaimPage />} />
        <Route path="claims/:id" element={<ClaimDetailPage />} />
        <Route path="identity" element={<IdentityPage />} />
        <Route path="bank-accounts" element={<BankAccountsPage />} />
        <Route path="nominees" element={<NomineesPage />} />
        <Route path="statements" element={<StatementsPage />} />
        <Route path="assistant" element={<AssistantPage />} />
        <Route path="support" element={<SupportPage />} />
        <Route path="notifications" element={<NotificationsPage />} />
        <Route path="profile" element={<ProfilePage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>

      {/* Agent portal */}
      <Route path="/agent" element={
        <ProtectedRoute roles={["Agent"]}>
          <AppShell sections={agentNav} basePath="/agent" portalLabel={t("role.Agent")} showAssistant />
        </ProtectedRoute>
      }>
        <Route index element={<Navigate to="dashboard" replace />} />
        <Route path="dashboard" element={<AgentDashboardPage />} />
        <Route path="customers" element={<AgentCustomersPage />} />
        <Route path="customers/:id" element={<AgentCustomerDetailPage />} />
        <Route path="policies" element={<AgentPoliciesPage />} />
        <Route path="policies/:id" element={<PolicyDetailPage mode="agent" />} />
        <Route path="plans" element={<PlansCatalog mode="agent" />} />
        <Route path="plans/:planId/apply" element={<ApplyPage mode="agent" />} />
        <Route path="premiums" element={<AgentPremiumsPage />} />
        <Route path="commissions" element={<AgentCommissionsPage />} />
        <Route path="reports" element={<AgentReportsPage />} />
        <Route path="notifications" element={<NotificationsPage />} />
        <Route path="profile" element={<ProfilePage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>

      {/* Claim officer portal */}
      <Route path="/officer" element={
        <ProtectedRoute roles={["ClaimOfficer"]}>
          <AppShell sections={officerNav} basePath="/officer" portalLabel={t("role.ClaimOfficer")} showAssistant />
        </ProtectedRoute>
      }>
        <Route index element={<Navigate to="dashboard" replace />} />
        <Route path="dashboard" element={<OfficerDashboardPage />} />
        <Route path="claims" element={<OfficerClaimsPage />} />
        <Route path="claims/:id" element={<ClaimReviewPage mode="officer" />} />
        <Route path="policies/:id" element={<PolicyDetailPage mode="officer" />} />
        <Route path="reports" element={<OfficerReportsPage />} />
        <Route path="notifications" element={<NotificationsPage />} />
        <Route path="profile" element={<ProfilePage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>

      {/* Admin portal */}
      <Route path="/admin" element={
        <ProtectedRoute roles={["Admin", "SuperAdmin"]}>
          <AppShell sections={adminNav} basePath="/admin" portalLabel={t("role.Admin")} showAssistant />
        </ProtectedRoute>
      }>
        <Route index element={<Navigate to="dashboard" replace />} />
        <Route path="dashboard" element={<AdminDashboardPage />} />
        <Route path="customers" element={<CustomersPage />} />
        <Route path="customers/:id" element={<CustomerDetailPage />} />
        <Route path="registry" element={<RegistryPage />} />
        <Route path="applications" element={<AdminPoliciesPage applications />} />
        <Route path="policies" element={<AdminPoliciesPage />} />
        <Route path="policies/:id" element={<PolicyDetailPage mode="admin" />} />
        <Route path="premiums" element={<AdminPremiumsPage />} />
        <Route path="claims" element={<AdminClaimsPage />} />
        <Route path="claims/:id" element={<ClaimReviewPage mode="admin" />} />
        <Route path="claim-payments" element={<ClaimPaymentsPage />} />
        <Route path="withdrawals" element={<WithdrawalsPage />} />
        <Route path="insurance-types" element={<InsuranceTypesPage />} />
        <Route path="plans" element={<AdminPlansPage />} />
        <Route path="identity" element={<IdentityReviewPage />} />
        <Route path="bank-verifications" element={<BankVerificationsPage />} />
        <Route path="nominees" element={<AdminNomineesPage />} />
        <Route path="complaints" element={<ComplaintsPage />} />
        <Route path="agents" element={<AgentsPage />} />
        <Route path="commissions" element={<CommissionsPage />} />
        <Route path="claim-officers" element={<OfficersPage />} />
        <Route path="reports" element={<ReportsPage />} />
        <Route path="audit-logs" element={<AuditLogsPage />} />
        <Route path="settings" element={<SettingsPage />} />
        <Route path="users" element={<ProtectedRoute roles={["SuperAdmin"]}><AdminUsersPage /></ProtectedRoute>} />
        <Route path="notifications" element={<NotificationsPage />} />
        <Route path="profile" element={<ProfilePage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>

      <Route path="*" element={<NotFoundPage />} />
    </Routes>
  );
}

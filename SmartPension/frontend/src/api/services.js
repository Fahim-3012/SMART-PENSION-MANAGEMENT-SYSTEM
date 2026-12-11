import api, { downloadFile, fetchImageUrl } from "./client";

const data = (p) => p.then((r) => r.data);
/** Removes empty values so query strings stay clean. */
const clean = (params = {}) =>
  Object.fromEntries(Object.entries(params).filter(([, v]) => v !== "" && v !== null && v !== undefined));

/** multipart helper: { files: [File, ...], documentType } → FormData */
function filesForm(files, extra = {}) {
  const form = new FormData();
  for (const f of files) form.append("files", f, f.name);
  for (const [k, v] of Object.entries(extra)) if (v !== undefined && v !== null && v !== "") form.append(k, v);
  return form;
}
const multipart = { headers: { "Content-Type": "multipart/form-data" }, timeout: 120000 };

// ---------- Auth ----------
export const authApi = {
  login: (body) => data(api.post("/auth/login", body, { skipAuthRedirect: true })),
  /** Pensioner sign-in: { pensionId, accountId, dateOfBirth } → OTP challenge, then { requestId, code } → token. */
  pensionStart: (body) => data(api.post("/auth/pension/start", body, { skipAuthRedirect: true })),
  pensionVerify: (body) => data(api.post("/auth/pension/verify", body, { skipAuthRedirect: true })),
  register: (body) => api.post("/auth/register", body, { skipAuthRedirect: true }).then((r) => ({ status: r.status, ...r.data })),
  me: () => data(api.get("/auth/me")),
  loginHistory: () => data(api.get("/auth/login-history")),
  changePassword: (body) => data(api.post("/auth/change-password", body)),
  setLanguage: (language) => data(api.put("/auth/preferences", { language })),
  updateStaffProfile: (body) => data(api.put("/auth/profile", body)),
  forgotPassword: (email) => data(api.post("/auth/forgot-password", { email }, { skipAuthRedirect: true })),
  resetPassword: (body) => data(api.post("/auth/reset-password", body, { skipAuthRedirect: true })),
  verifyEmail: (body) => data(api.post("/auth/verify-email", body, { skipAuthRedirect: true })),
  resendVerification: (email) => data(api.post("/auth/resend-verification", { email }, { skipAuthRedirect: true })),
};

// ---------- Public catalogue ----------
export const catalogApi = {
  types: () => data(api.get("/catalog/types")),
  plans: (params) => data(api.get("/catalog/plans", { params: clean(params) })),
  plan: (id) => data(api.get(`/catalog/plans/${id}`)),
  quote: (body) => data(api.post("/catalog/quote", body)),
  support: () => data(api.get("/catalog/support")),
};

// ---------- Customer ----------
export const customerApi = {
  dashboard: () => data(api.get("/customer/dashboard")),
  profile: () => data(api.get("/customer/profile")),
  updateProfile: (body) => data(api.put("/customer/profile", body)),
  pensionRecord: () => data(api.get("/customer/pension-record")),
};

export const policyApi = {
  list: (status) => data(api.get("/customer/policies", { params: clean({ status }) })),
  get: (id) => data(api.get(`/customer/policies/${id}`)),
  apply: (body) => data(api.post("/customer/policies", body)),
  upload: (id, files, documentType) => data(api.post(`/customer/policies/${id}/documents`, filesForm(files, { documentType }), multipart)),
  documentUrl: (id, docId) => fetchImageUrl(`/customer/policies/${id}/documents/${docId}`),
  certificate: (id) => downloadFile(`/customer/policies/${id}/certificate`, {}, "policy.pdf"),
  renew: (id) => data(api.post(`/customer/policies/${id}/renew`)),
  cancel: (id, reason) => data(api.post(`/customer/policies/${id}/cancel`, { reason })),
};

export const premiumApi = {
  list: (params) => data(api.get("/customer/premiums", { params: clean(params) })),
  pay: (id, body) => data(api.post(`/customer/premiums/${id}/pay`, body)),
  invoice: (id) => downloadFile(`/customer/premiums/${id}/invoice`, {}, "invoice.pdf"),
  receipt: (id) => downloadFile(`/customer/premiums/${id}/receipt`, {}, "receipt.pdf"),
};

export const claimApi = {
  list: (status) => data(api.get("/customer/claims", { params: clean({ status }) })),
  options: () => data(api.get("/customer/claims/options")),
  get: (id) => data(api.get(`/customer/claims/${id}`)),
  submit: (body) => data(api.post("/customer/claims", body)),
  upload: (id, files, documentType) => data(api.post(`/customer/claims/${id}/documents`, filesForm(files, { documentType }), multipart)),
  documentUrl: (id, docId) => fetchImageUrl(`/customer/claims/${id}/documents/${docId}`),
  withdraw: (id) => data(api.post(`/customer/claims/${id}/withdraw`)),
};

export const bankApi = {
  list: () => data(api.get("/customer/bank-accounts")),
  history: (id) => data(api.get(`/customer/bank-accounts/${id}/history`)),
  create: (body) => data(api.post("/customer/bank-accounts", body)),
  update: (id, body) => data(api.put(`/customer/bank-accounts/${id}`, body)),
  setPrimary: (id) => data(api.put(`/customer/bank-accounts/${id}/primary`)),
  remove: (id) => data(api.delete(`/customer/bank-accounts/${id}`)),
};

// ---------- Pension account: balance, history, withdrawals ----------
export const pensionApi = {
  account: () => data(api.get("/customer/pension")),
  transactions: (params) => data(api.get("/customer/pension/transactions", { params: clean(params) })),
  withdrawals: (params) => data(api.get("/customer/pension/withdrawals", { params: clean(params) })),
  requestWithdrawal: (body) => data(api.post("/customer/pension/withdrawals", body)),
  cancelWithdrawal: (id) => data(api.post(`/customer/pension/withdrawals/${id}/cancel`)),
};

export const nomineeApi = {
  list: (includeHistory = false) => data(api.get("/customer/nominees", { params: { includeHistory } })),
  create: (body) => data(api.post("/customer/nominees", body)),
  update: (id, body) => data(api.put(`/customer/nominees/${id}`, body)),
  remove: (id) => data(api.delete(`/customer/nominees/${id}`)),
  uploadDocument: (id, file) => {
    const form = new FormData();
    form.append("file", file, file.name);
    return data(api.post(`/customer/nominees/${id}/document`, form, multipart));
  },
  documentUrl: (id) => fetchImageUrl(`/customer/nominees/${id}/document`),
};

export const identityApi = {
  status: () => data(api.get("/customer/identity")),
  uploadDocuments: (nidFront, nidBack) => {
    const form = new FormData();
    if (nidFront) form.append("nidFront", nidFront, nidFront.name);
    if (nidBack) form.append("nidBack", nidBack, nidBack.name);
    return data(api.post("/customer/identity/documents", form, multipart));
  },
  nidUrl: (side) => fetchImageUrl(`/customer/identity/nid/${side}`),
  facePhotoUrl: (id) => fetchImageUrl(`/customer/identity/face/${id}/photo`),
  /** AI check: live photo + face-api.js descriptor; the server compares it with the enrolled face. */
  submitFace: (blob, { descriptor, challenge, livenessPassed }) => {
    const form = new FormData();
    form.append("photo", blob, "face.jpg");
    form.append("descriptor", JSON.stringify(descriptor));
    form.append("challenge", challenge);
    form.append("livenessPassed", livenessPassed ? "true" : "false");
    return data(api.post("/customer/identity/face", form, { headers: { "Content-Type": "multipart/form-data" }, timeout: 60000 }));
  },
};

export const statementApi = {
  get: (params) => data(api.get("/customer/statements", { params: clean(params) })),
  downloadPdf: (params) => downloadFile("/customer/statements/pdf", clean(params), "statement.pdf"),
};

export const complaintApi = {
  list: () => data(api.get("/customer/complaints")),
  create: (body) => data(api.post("/customer/complaints", body)),
};

export const assistantApi = {
  chat: (message, language) => data(api.post("/assistant/chat", { message, language })),
};

export const notificationApi = {
  list: (params) => data(api.get("/notifications", { params: clean(params) })),
  unreadCount: () => data(api.get("/notifications/unread-count")),
  markRead: (id) => data(api.post(`/notifications/${id}/read`)),
  markAllRead: () => data(api.post("/notifications/read-all")),
  remove: (id) => data(api.delete(`/notifications/${id}`)),
};

// ---------- Agent ----------
export const agentApi = {
  dashboard: () => data(api.get("/agent/dashboard")),
  customers: (params) => data(api.get("/agent/customers", { params: clean(params) })),
  customer: (id) => data(api.get(`/agent/customers/${id}`)),
  createCustomer: (body) => data(api.post("/agent/customers", body)),
  updateCustomer: (id, body) => data(api.put(`/agent/customers/${id}`, body)),
  policies: (params) => data(api.get("/agent/policies", { params: clean(params) })),
  policy: (id) => data(api.get(`/agent/policies/${id}`)),
  apply: (body) => data(api.post("/agent/policies", body)),
  premiums: (params) => data(api.get("/agent/premiums", { params: clean(params) })),
  commissions: (params) => data(api.get("/agent/commissions", { params: clean(params) })),
  report: (type, params) => data(api.get(`/agent/reports/${type}`, { params: clean(params) })),
  reportPdf: (type, params) => downloadFile(`/agent/reports/${type}/pdf`, clean(params), `${type}.pdf`),
  reportCsv: (type, params) => downloadFile(`/agent/reports/${type}/csv`, clean(params), `${type}.csv`),
};

// ---------- Claim officer ----------
export const officerApi = {
  dashboard: () => data(api.get("/officer/dashboard")),
  claims: (params) => data(api.get("/officer/claims", { params: clean(params) })),
  claim: (id) => data(api.get(`/officer/claims/${id}`)),
  documentUrl: (id, docId) => fetchImageUrl(`/officer/claims/${id}/documents/${docId}`),
  policy: (id) => data(api.get(`/officer/policies/${id}`)),
  take: (id) => data(api.post(`/officer/claims/${id}/take`)),
  review: (id, body) => data(api.post(`/officer/claims/${id}/review`, body)),
  recommend: (id, body) => data(api.post(`/officer/claims/${id}/recommend`, body)),
  decide: (id, body) => data(api.post(`/officer/claims/${id}/decide`, body)),
  report: (type, params) => data(api.get(`/officer/reports/${type}`, { params: clean(params) })),
  reportPdf: (type, params) => downloadFile(`/officer/reports/${type}/pdf`, clean(params), `${type}.pdf`),
  reportCsv: (type, params) => downloadFile(`/officer/reports/${type}/csv`, clean(params), `${type}.csv`),
};

// ---------- Admin ----------
export const adminApi = {
  dashboard: () => data(api.get("/admin/dashboard")),

  registryStats: () => data(api.get("/admin/registry/stats")),
  registry: (params) => data(api.get("/admin/registry", { params: clean(params) })),
  registryTemplate: () => downloadFile("/admin/registry/template", {}, "pensioner-registry-template.csv"),
  importRegistry: (file, dryRun) => {
    const form = new FormData();
    form.append("file", file, file.name);
    return data(api.post("/admin/registry/import", form, { params: { dryRun }, ...multipart }));
  },
  toggleRecord: (id) => data(api.post(`/admin/registry/${id}/toggle-active`)),

  customers: (params) => data(api.get("/admin/customers", { params: clean(params) })),
  customer: (id) => data(api.get(`/admin/customers/${id}`)),
  createCustomer: (body, agentId) => data(api.post("/admin/customers", body, { params: clean({ agentId }) })),
  updateCustomer: (id, body) => data(api.put(`/admin/customers/${id}`, body)),
  suspendCustomer: (id, reason) => data(api.post(`/admin/customers/${id}/suspend`, { reason })),
  deactivateCustomer: (id, reason) => data(api.post(`/admin/customers/${id}/deactivate`, { reason })),
  activateCustomer: (id) => data(api.post(`/admin/customers/${id}/activate`)),
  assignCustomerAgent: (id, agentId) => data(api.post(`/admin/customers/${id}/assign-agent`, { agentId })),
  customerNidUrl: (id, side) => fetchImageUrl(`/admin/customers/${id}/nid/${side}`),
  customerNidNumber: (id) => data(api.get(`/admin/customers/${id}/nid-number`)),
  verifyKyc: (id) => data(api.post(`/admin/customers/${id}/kyc/verify`)),
  rejectKyc: (id, reason) => data(api.post(`/admin/customers/${id}/kyc/reject`, { reason })),
  resetFace: (id) => data(api.post(`/admin/customers/${id}/reset-face`)),

  kyc: (params) => data(api.get("/admin/identity/kyc", { params: clean(params) })),
  faces: (params) => data(api.get("/admin/identity/faces", { params: clean(params) })),
  facePhotoUrl: (id) => fetchImageUrl(`/admin/identity/faces/${id}/photo`),
  approveFace: (id) => data(api.post(`/admin/identity/faces/${id}/approve`)),
  rejectFace: (id, reason) => data(api.post(`/admin/identity/faces/${id}/reject`, { reason })),

  agents: (params) => data(api.get("/admin/agents", { params: clean(params) })),
  createAgent: (body) => data(api.post("/admin/agents", body)),
  updateAgent: (id, body) => data(api.put(`/admin/agents/${id}`, body)),
  toggleAgent: (id) => data(api.post(`/admin/agents/${id}/toggle-active`)),

  officers: () => data(api.get("/admin/claim-officers")),
  createOfficer: (body) => data(api.post("/admin/claim-officers", body)),
  updateOfficer: (id, body) => data(api.put(`/admin/claim-officers/${id}`, body)),
  toggleOfficer: (id) => data(api.post(`/admin/claim-officers/${id}/toggle-active`)),

  types: () => data(api.get("/admin/insurance-types")),
  createType: (body) => data(api.post("/admin/insurance-types", body)),
  updateType: (id, body) => data(api.put(`/admin/insurance-types/${id}`, body)),
  toggleType: (id) => data(api.post(`/admin/insurance-types/${id}/toggle-active`)),
  deleteType: (id) => data(api.delete(`/admin/insurance-types/${id}`)),

  plans: (params) => data(api.get("/admin/plans", { params: clean(params) })),
  createPlan: (body) => data(api.post("/admin/plans", body)),
  updatePlan: (id, body) => data(api.put(`/admin/plans/${id}`, body)),
  togglePlan: (id) => data(api.post(`/admin/plans/${id}/toggle-active`)),
  deletePlan: (id) => data(api.delete(`/admin/plans/${id}`)),

  policies: (params) => data(api.get("/admin/policies", { params: clean(params) })),
  policy: (id) => data(api.get(`/admin/policies/${id}`)),
  approvePolicy: (id, body) => data(api.post(`/admin/policies/${id}/approve`, body)),
  rejectPolicy: (id, reason) => data(api.post(`/admin/policies/${id}/reject`, { reason })),
  cancelPolicy: (id, reason) => data(api.post(`/admin/policies/${id}/cancel`, { reason })),
  assignPolicyAgent: (id, agentId) => data(api.post(`/admin/policies/${id}/assign-agent`, { agentId })),
  policyDocumentUrl: (id, docId) => fetchImageUrl(`/admin/policies/${id}/documents/${docId}`),
  policyCertificate: (id) => downloadFile(`/admin/policies/${id}/certificate`, {}, "policy.pdf"),

  premiums: (params) => data(api.get("/admin/premiums", { params: clean(params) })),
  recordPayment: (id, body) => data(api.post(`/admin/premiums/${id}/record-payment`, body)),
  waiveLateFee: (id, reason) => data(api.post(`/admin/premiums/${id}/waive-late-fee`, { reason })),
  premiumInvoice: (id) => downloadFile(`/admin/premiums/${id}/invoice`, {}, "invoice.pdf"),
  premiumReceipt: (id) => downloadFile(`/admin/premiums/${id}/receipt`, {}, "receipt.pdf"),
  runMaintenance: () => data(api.post("/admin/premiums/run-maintenance")),

  commissions: (params) => data(api.get("/admin/commissions", { params: clean(params) })),
  payAgentCommission: (agentId, reference) => data(api.post(`/admin/commissions/pay-agent/${agentId}`, { reference })),

  claims: (params) => data(api.get("/admin/claims", { params: clean(params) })),
  claim: (id) => data(api.get(`/admin/claims/${id}`)),
  assignClaim: (id, officerId) => data(api.post(`/admin/claims/${id}/assign`, { officerId })),
  decideClaim: (id, body) => data(api.post(`/admin/claims/${id}/decide`, body)),
  claimDocumentUrl: (id, docId) => fetchImageUrl(`/admin/claims/${id}/documents/${docId}`),

  claimPayments: (params) => data(api.get("/admin/claim-payments", { params: clean(params) })),
  markClaimPaid: (id, reference) => data(api.post(`/admin/claim-payments/${id}/mark-paid`, { reference })),
  failClaimPayment: (id, reason) => data(api.post(`/admin/claim-payments/${id}/fail`, { reason })),
  retryClaimPayment: (id) => data(api.post(`/admin/claim-payments/${id}/retry`)),

  pensionStats: () => data(api.get("/admin/pension/stats")),
  withdrawals: (params) => data(api.get("/admin/pension/withdrawals", { params: clean(params) })),
  approveWithdrawal: (id) => data(api.post(`/admin/pension/withdrawals/${id}/approve`)),
  rejectWithdrawal: (id, reason) => data(api.post(`/admin/pension/withdrawals/${id}/reject`, { reason })),
  markWithdrawalPaid: (id, reference) => data(api.post(`/admin/pension/withdrawals/${id}/mark-paid`, { reference })),
  creditPensionMonth: (year, month) => data(api.post("/admin/pension/credit-month", { year, month })),
  customerPensionLedger: (customerId, params) => data(api.get(`/admin/pension/customers/${customerId}/transactions`, { params: clean(params) })),

  bankAccounts: (params) => data(api.get("/admin/bank-accounts", { params: clean(params) })),
  revealBank: (id) => data(api.get(`/admin/bank-accounts/${id}/reveal`)),
  bankHistory: (id) => data(api.get(`/admin/bank-accounts/${id}/history`)),
  verifyBank: (id) => data(api.post(`/admin/bank-accounts/${id}/verify`)),
  rejectBank: (id, reason) => data(api.post(`/admin/bank-accounts/${id}/reject`, { reason })),

  nominees: (params) => data(api.get("/admin/nominees", { params: clean(params) })),
  nomineeDocumentUrl: (id) => fetchImageUrl(`/admin/nominees/${id}/document`),
  verifyNominee: (id) => data(api.post(`/admin/nominees/${id}/verify`)),
  rejectNominee: (id, reason) => data(api.post(`/admin/nominees/${id}/reject`, { reason })),

  complaints: (params) => data(api.get("/admin/complaints", { params: clean(params) })),
  respondComplaint: (id, body) => data(api.post(`/admin/complaints/${id}/respond`, body)),

  reportTypes: () => data(api.get("/admin/reports/types")),
  report: (type, params) => data(api.get(`/admin/reports/${type}`, { params: clean(params) })),
  reportPdf: (type, params) => downloadFile(`/admin/reports/${type}/pdf`, clean(params), `${type}.pdf`),
  reportCsv: (type, params) => downloadFile(`/admin/reports/${type}/csv`, clean(params), `${type}.csv`),

  auditLogs: (params) => data(api.get("/admin/audit-logs", { params: clean(params) })),
  auditActions: () => data(api.get("/admin/audit-logs/actions")),

  settings: () => data(api.get("/admin/settings")),
  updateSettings: (values) => data(api.put("/admin/settings", { values })),

  users: () => data(api.get("/admin/users")),
  createUser: (body) => data(api.post("/admin/users", body)),
  toggleUser: (id) => data(api.post(`/admin/users/${id}/toggle-active`)),
  changeRole: (id, role) => data(api.post(`/admin/users/${id}/role`, { role })),
  sendPasswordReset: (userId) => data(api.post(`/admin/accounts/${userId}/send-password-reset`)),
  unlockAccount: (userId) => data(api.post(`/admin/accounts/${userId}/unlock`)),
};

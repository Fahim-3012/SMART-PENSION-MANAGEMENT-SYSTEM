# Smart Pension Management System

A full-stack insurance platform for **customers, insurance agents, claim officers and administrators** (plus a super admin).
Built on the architecture of the Smart Pension project: ASP.NET Core 8 Web API + React (Vite) + MySQL 8.

| Layer | Technology |
|---|---|
| Frontend | React 18 + Vite, JavaScript, React Router, Axios, Recharts, Lucide icons, Motion |
| Backend | ASP.NET Core 8 Web API (C#), REST |
| Database | MySQL 8 via Entity Framework Core 8 (Pomelo provider) |
| Auth | ASP.NET Core Identity (password hashing, lockout) + JWT bearer tokens, role-based authorization |
| PDF | QuestPDF (Community licence) — policy document, invoice, receipt, statement, every report |
| AI | Rule-based bilingual assistant, optionally answered by Gemini / Groq / OpenAI |
| Face check | face-api.js in the browser (detection, liveness, descriptor); the server compares descriptors |

See **VS_CODE_SETUP.md** to run it locally, **DEPLOY.md** to put it online for free, **TESTING.md** for a test checklist.

---

## 1. Users and portals

| Portal | URL | Sign-in page | Who |
|---|---|---|---|
| Customer | `/app/...` | `/login` | Pensioners: **Pension ID + NID + date of birth + OTP** (account opened from the registry on first sign-in) |
| Agent | `/agent/...` | `/agent/login` | Insurance agents (created by an admin) |
| Claim officer | `/officer/...` | `/officer/login` | Claim officers (created by an admin) |
| Admin | `/admin/...` | `/admin/login` | Admins and the super admin |
| Public | `/plans` | — | Anyone: plan catalogue, compare, premium calculator, guest assistant |

Each login page sends its portal to the API; an account can only sign in on its own portal (separate admin login).

### Pensioner sign-in (registry + OTP)

The **pensioner registry** (`PensionRecords`, 200 records from `database/DEMO_pensioner_registry_200.csv`) is the master list.
1. The customer enters Pension ID, NID number and date of birth (as stored in the registry). Agents, claim officers and admins sign in with email + password only.
2. If they match an active record, a 6-digit OTP (valid 5 minutes, 5 tries) is sent to the registry phone. In the demo there is no SMS gateway: the code is shown on screen and saved to `App_Data/outbox/sms-*.txt` (`Otp:ShowCodeOnScreen`).
3. On the first sign-in the customer account is created from the record (names, NID, date of birth, gender, phone, occupation, monthly pension), identity is marked **Verified**, and the record is linked to the account. Later sign-ins open the same account with all its insurance data.

Admins manage the list at **Admin → Pensioner registry** (CSV check/import, template, activate/deactivate, see who has an account).

### Roles & permissions (as implemented)

| Feature | Customer | Agent | Claim officer | Admin |
|---|---|---|---|---|
| View policies | own | assigned customers | any (read-only, from claims) | all |
| Apply for a policy | ✓ | for own customers | — | (approves) |
| Manage customers | own profile | register + update own customers | — | ✓ (suspend, KYC, assign agent, edit) |
| Manage policies | renew / cancel own | apply only | — | approve, reject, cancel, assign agent |
| Pay premiums | ✓ (sandbox gateway) | follow up overdue | — | record office / bank payments, waive late fee |
| Submit claims | ✓ | — | — | — |
| Review claims | — | — | ✓ (verify, notes) | ✓ (assign officer) |
| Approve claims | — | — | up to their approval limit, otherwise recommend | ✓ |
| Bank details | ✓ | — | — | verify / reject |
| Pension withdrawals | request, cancel, see history | — | — | credit monthly pension, approve, reject, mark paid |
| Manage agents / officers | — | — | — | ✓ |
| Reports | own statement | own policies, premiums, commissions | claim reports | all 10 reports |
| System settings, admin users | — | — | — | super admin |

---

## 2. Modules (SRS → where it is)

| SRS module | Backend | Frontend |
|---|---|---|
| 1.1 Authentication & users | `AuthController` (register, portal login, lockout after 5 failures, rate limit, email verification, password reset, login history) | `pages/auth/*`, Profile page |
| 1.2 Customer management | `CustomerController`, `AdminCustomersController` | Customer profile, Admin → Customers |
| 1.3 Insurance types | `AdminInsuranceTypesController`, `CatalogController` | Admin → Insurance types / plans |
| 1.4 Policies | `PolicyService` (apply → approve → schedule → pay → active, renew, cancel, lapse, expire) | Browse plans, Apply, My policies, Admin → Applications / Policies |
| 1.5 Premiums & payments | `PremiumCalculator`, `PolicyService.RecordPaymentAsync`, `PaymentGatewaySandbox` | Premiums page (pay, invoice, receipt), Admin → Premiums |
| 1.6 Claims | `ClaimService` (eligibility rules, payable calculation, decisions), officer + admin controllers | Claims pages, Officer workspace, Admin → Claims / Claim payouts |
| 1.7 Bank accounts | `BankAccountsController` + `BankVerifications` history | Bank accounts, Admin → Bank verification |
| 1.8 Verification & security | `IdentityController` (NID upload, AI face enrolment / match / liveness), admin KYC review | Identity verification, Admin → Identity (KYC) |
| 1.9 Nominees | `NomineesController` (soft delete keeps history, document upload, admin review) | Nominees, Admin → Nominees |
| 1.10 Agents | `AgentController`, `AdminAgentsController`, `Commissions` | Agent portal, Admin → Agents / Commissions |
| 1.11 / 1.12 Dashboards | customer, agent, officer and admin dashboard endpoints | 4 dashboards with charts |
| 1.13 AI assistant | `AssistantService` + `AppGuide` (every feature of every portal, Bangla + English; rule-based, optional Gemini / Groq / OpenAI; live "what is pending" for staff) | Chat panel in all 4 portals (also for visitors on `/plans`) |
| 1.14 Notifications | `NotificationService` (in-app, bilingual; email copy for important events) | Bell, Notifications page |
| 1.15 Reports | `ReportService` + `PdfService` + CSV export | Reports page (admin / agent / officer) |
| 1.16 Complaints | `ComplaintsController`, `AdminComplaintsController` | Help & support, Admin → Complaints |
| 1.17 Settings & audit | `SettingsController`, `AuditService` (who, role, IP, device) | Admin → Settings / Audit logs |
| 1.18 Pension withdrawals | `PensionAccountService`, `CustomerPensionController`, `AdminPensionController` (monthly credit, request → approve → paid / reject / cancel, ledger) | Pension & withdrawals (customer), Admin → Pension withdrawals |

---

## 3. Database (24 application tables + Identity)

`Users` (AspNetUsers) · `Customers` · `Agents` · `ClaimOfficers` · `InsuranceTypes` · `InsurancePlans` · `Policies` ·
`PolicyDocuments` · `PremiumPayments` · `Claims` · `ClaimDocuments` · `ClaimPayments` · `BankAccounts` · `BankVerifications` ·
`Nominees` · `Notifications` · `Complaints` · `Commissions` · `FaceVerifications` · `AuditLogs` · `SystemSettings` · `PensionRecords` (pensioner registry) ·
`PensionTransactions` (pension ledger: monthly credits and withdrawals) · `PensionWithdrawals` (withdrawal requests)

On first start the database and tables are created automatically, and the **6 insurance types with 14 plans** (including two senior plans for pensioners) are seeded
(Life, Health, Vehicle, Property, Travel, Business).

---

## 4. Business rules

**Premium** (all values configurable per plan and in System settings):

```
base yearly premium = max(coverage × plan rate %, plan minimum yearly premium)
age loading         = (age − 30) × 2 % per year          (age-rated plans only: life, health)
discount            = quarterly 2 % / yearly 5 %  (+ 3 % loyalty on renewals)
yearly premium      = base × (1 + age loading) × (1 − discount)
instalment          = yearly premium × months per instalment ÷ 12
```

**Policy life cycle:** Pending application → admin approves (start date) → premium schedule + invoices are created → first
premium paid → **Active** → Expired at the end date (renewable 60 days before/after). Unpaid past the grace period →
**Lapsed**; paying the overdue premium reinstates it. A late fee (% of the instalment) applies after the due date.
A background job runs every 6 hours (and on demand from Admin → Premiums) to mark overdue premiums, lapse and expire
policies, and send premium-due and expiry reminders.

**Claims are accepted only when:** the policy is active, the incident is inside the policy period and after the waiting
period, no premium is overdue, identity (KYC) is verified (setting), the amount fits the remaining coverage, and the payout
account is a verified bank account of the customer.

**Payable amount** = min(claimed, remaining coverage) × plan claim-coverage % − deductible.
Officers approve claims up to their approval limit; above it they verify and recommend to an admin. Approved claims create a
payout that an admin marks as paid with the bank reference.

**Agent commission** = agent rate % of every premium paid on the agent's policies; admins pay pending commission in one batch.

**Pension withdrawals:** an admin credits each month's pension (the registry's monthly amount) to every linked pensioner; a month
is credited once per pensioner. Balance = credits − approved withdrawals. A pensioner can request between the minimum (500) and
maximum (200,000) set in System settings, up to the balance minus requests still pending, to a verified bank account, with
identity verified. Life cycle: Pending → Approved (balance debited in the same database transaction) → Paid (bank reference
recorded); Pending can be Rejected by an admin (reason) or Cancelled by the pensioner. Every request and ledger line is kept as history.

---

## 5. Run the backend

```bash
cd backend/SmartPension.Api
# MySQL connection (or edit appsettings.json)
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost;Port=3306;Database=smart_pension;User=root;Password=YOUR_PASSWORD;"
dotnet restore
dotnet run
```

- API `http://localhost:5080` · Swagger `http://localhost:5080/swagger` · health `/api/health`
- `appsettings.Development.json` seeds the super admin and **demo data** (`Seed:DemoData = true`).
- If you ran an older version, drop the `smart_pension` database once so the new tables are created
  (or switch to migrations: `dotnet ef migrations add InitialCreate`, startup then calls `Migrate()`).

### Ready-made database (pensioner registry)

`database/smart_pension.sql` contains the full schema, the catalogue, 20 staff accounts (`database/staff_accounts.csv`) and
the **pensioner registry with 200 records**. Customers are created when pensioners sign in. Import it in phpMyAdmin
(**Import** → the file) or with `mysql -u root -p < database/smart_pension.sql`, then start the API. See `database/README.md`
for sample Pension IDs to sign in with.

### Demo accounts (Development only)

| Portal | Email | Password |
|---|---|---|
| Admin (super admin) | `admin@smartpension.local` | `Admin@12345` |
| Agent | `agent@smartpension.local` | `Agent@12345` |
| Claim officer | `officer@smartpension.local` | `Officer@12345` |
| Customer | `customer@smartpension.local` | `Customer@12345` |

The `customer@` account and its sample policy/claim are created only when the API builds an empty database itself
(not when `smart_pension.sql` is imported). Pensioners sign in with the Pension ID tab, e.g. `DEMO-100001` + NID `1911417075364` + `1965-07-26`.

## 6. Run the frontend

```bash
cd frontend
npm install        # also copies the face-api.js models to public/models
npm run dev        # http://localhost:5173
```

`VITE_API_URL` (see `.env.example`) defaults to `http://localhost:5080/api`.

## 7. Configuration

| Setting | Where | Notes |
|---|---|---|
| Email (verification, reset, notification copies) | `Email:Host`, `Port`, `User`, `Password`, `From`, `FrontendUrl` | Without SMTP every email is saved to `App_Data/outbox/*.txt` and logged, so links can be tested locally |
| AI assistant | `Ai:Provider` = Gemini / Groq / OpenAI + its `ApiKey` | Keep keys in `appsettings.Local.json` (git-ignored) or environment variables |
| JWT | `Jwt:Key` (≥ 32 characters) | Development key is in `appsettings.Development.json` — change it before deploying |
| Business rules | Admin → System settings | Discounts, age loading, reminders, renewal window, KYC requirements, face threshold, support contacts |

## 8. Security

Password hashing and lockout (ASP.NET Core Identity), JWT with role claims, policy-based authorization on every endpoint,
per-portal login check, rate limiting on auth and assistant endpoints, file uploads checked by magic bytes and stored outside
the web root, masked NID and account numbers (full values only on audited admin "reveal"), security headers, CSV formula
injection protection, and an audit log of every important action with user, role, IP and device.

## 9. Demo limitations (be clear in the presentation)

- **Payments** use a sandbox gateway: no money moves. Test card `4242 4242 4242 4242` succeeds, `4000 0000 0000 0002` is declined.
- **NID** is checked manually by an admin from uploaded photos; there is no connection to the national NID database.
- **Face verification** runs liveness in the browser; production needs a certified server-side liveness service.
- **Claim payouts and commission payouts** are recorded with a bank reference; no bank API is called.

# Test checklist

Run backend + frontend with the Development demo data (see README). Tick each line during the final test.

### Pensioner sign-in (registry + OTP)
- [ ] `/login` → Pension ID tab: `DEMO-100001` + `1911417075364` + `1965-07-26` → "Record found", code sent to `015•••••884`, demo code shown
- [ ] Employee ID (`EMP-47696`) in the NID field → "NID must be 10, 13 or 17 digits"
- [ ] Agent / officer / admin login pages ask only for email + password
- [ ] Wrong date of birth / wrong NID / unknown Pension ID → the same general "could not find" message
- [ ] Wrong OTP → "N attempt(s) left"; 5 wrong → "start again"; after 5 minutes → "expired"
- [ ] First sign-in creates the account: dashboard shows the **Pension record** card; Profile shows name, NID, DOB, phone, pension details; KYC **Verified**
- [ ] Sign out and sign in again with the same details → the same account (same customer number) opens
- [ ] Admin → Pensioner registry: record shows **Has account** with the customer number; **View** opens the customer
- [ ] Admin → deactivate a record → sign-in with it fails; activate again → works
- [ ] Admin → registry import: **Check file** with the CSV → 200 unchanged; edit a monthly amount in the CSV and import → customer profile income updated
- [ ] Profile → set a password (no current password asked) → afterwards the current password is required
- [ ] Pensioner aged 70+ can apply for **Senior Health Care (55+)**; Health Shield Basic refuses ages above 65

### Authentication & accounts
- [ ] `/register`: under-18 date of birth, bad NID, duplicate email / NID / phone → clear field errors
- [ ] Register → lands on the customer dashboard; a verification email appears in `App_Data/outbox`; the link verifies the email
- [ ] Setting `RequireEmailVerification = true` → new customers must verify before signing in ("Send a new verification link" works)
- [ ] Customer account on `/admin/login` → "cannot sign in on the admin login"; admin on `/login` → same message
- [ ] 5 wrong passwords → locked for 15 minutes (423) + security notification; Admin → customer → Unlock works
- [ ] Forgot password → email link → new password works; old reset link fails afterwards
- [ ] Profile shows sign-in history (sign-ins, failures, lockouts, password changes)
- [ ] Customer opening `/admin/dashboard` → redirected to `/app/dashboard`

### Customer portal
- [ ] Browse plans: filter by type, search, compare 2–3 plans, premium calculator (frequency discounts, age loading)
- [ ] Apply for Health Shield Basic → application number POL-HEALTH-…; upload documents; admin notified
- [ ] Life plan without a nominee → apply blocked with "requires a nominee"
- [ ] After admin approval: schedule with invoices; pay first premium via sandbox (bKash / card) → policy **Active**, receipt PDF
- [ ] Declined test card / wallet 01700000000 → clear error, nothing recorded as paid
- [ ] Pay instalment 3 before 2 → "Please pay the earlier instalments first"
- [ ] Policy document PDF downloads; renew appears 60 days before end; cancel needs a reason and is blocked while a claim is open
- [ ] Claim: incident in the waiting period / future date / above remaining coverage / unverified bank → each rejected with a reason
- [ ] Valid claim → CLM number, upload documents, timeline updates as officer/admin act; withdraw only while under review
- [ ] Bank account: holder name must match profile; editing sends it back to Pending; history shows every action
- [ ] Nominees: total share cannot exceed 100 %; removed nominees stay in history; document upload
- [ ] Identity: upload NID front/back → Pending; AI face enrol then verify (match distance shown)
- [ ] Statements: period filter, PDF download; Support: complaint → number, admin response visible
- [ ] Assistant in Bangla and English: "আমার পরবর্তী প্রিমিয়াম কবে?", "how do I submit a claim?", "claim eligibility"
- [ ] Visitor on `/plans` can use the guest assistant ("How do I register?")

### Agent portal
- [ ] Dashboard: customers, active policies, premium & commission this month, 12-month chart, renewals, overdue list
- [ ] Register a customer → customer gets a "set your password" email; appears in My customers
- [ ] Apply for a policy for that customer (customer chosen automatically from the customer page)
- [ ] When the customer pays a premium → commission line appears (Pending); admin pays it → Paid with reference
- [ ] Reports: policies / premiums / commissions with PDF + CSV, only the agent's own data

### Claim officer portal
- [ ] Queue shows the demo claim → Take for review → tick the three checks → approve within limit (≤ BDT 50,000)
- [ ] Claim above the limit → only "Send to admin" (recommend approve / reject with notes)
- [ ] Approve amount above the payable amount → rejected by the server
- [ ] Reports: claim report and approved/rejected claims with PDF + CSV

### Admin portal
- [ ] Dashboard: all SRS counters, charts, "waiting for you" list links to each queue
- [ ] Applications: approve with a start date (not in the past), reject with a reason → customer notified (in-app + email)
- [ ] Policies: filter by status / type / renewal due, assign agent, cancel
- [ ] Premiums: record an office payment, waive a late fee with a reason, "Run daily check now" marks overdue / lapsed / expired
- [ ] Claims: assign officer, decide recommended claims; Claim payouts: mark paid with reference → claim Paid, customer notified; fail → retry
- [ ] Customers: search, KYC filter, detail with NID reveal (audited), verify / reject identity, suspend / deactivate / reactivate, assign agent
- [ ] Identity (KYC): document viewer, face checks with manual approve / reject
- [ ] Bank verification: reveal full number (audited), verify / reject, history
- [ ] Insurance types and plans: create, edit, deactivate (hidden from customers), delete only when unused
- [ ] Agents and claim officers: create, edit rate / limit, suspend (cannot sign in), send password reset
- [ ] Reports: all 10 types with chart, totals, table, PDF and CSV
- [ ] Audit logs: filter by action / date; every action above is listed with user, role and IP
- [ ] Settings: only the super admin can save; invalid numbers rejected; Admin users: add, change role, deactivate (not yourself)

### Pension withdrawals
1. [ ] Sign in as a pensioner (e.g. `DEMO-100001`) once, so the account exists; add a bank account
2. [ ] Admin → Bank verification: verify that account
3. [ ] Admin → Pension withdrawals → **Credit monthly pension** for this month → message shows how many were credited; running it again for the same month credits nobody
4. [ ] Pensioner → Pension & withdrawals: balance = monthly pension; Account history shows the credit
5. [ ] Withdraw money: below the minimum (500), above the available amount and an unverified account are refused with a message
6. [ ] Withdraw a valid amount → request is Pending; "You can withdraw now" goes down by that amount; admins get a notification
7. [ ] Cancel a pending request → Cancelled, available amount comes back
8. [ ] Request again → Admin approves → status Approved, balance goes down, a Withdrawal line appears in Account history
9. [ ] Admin → Mark as paid with a bank reference → Paid, the pensioner sees the paid date and reference in Withdrawal history
10. [ ] Another request → Admin rejects with a reason → Rejected, reason shown to the pensioner, balance unchanged
11. [ ] Audit logs list Withdrawal.Requested / Cancelled / Approved / Paid / Rejected and Pension.MonthCredited

### General
- [ ] Bangla / English switch everywhere, large text options, mobile layout (sidebar menu, stacked tables)
- [ ] Swagger lists all endpoints; `/api/health` returns ok

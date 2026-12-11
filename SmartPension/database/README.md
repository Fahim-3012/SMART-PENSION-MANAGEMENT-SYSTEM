# Smart Pension database (pensioner registry)

| File | What it is |
|---|---|
| `smart_pension.sql` | Full MySQL database: all 24 tables (including the empty pension ledger and withdrawal tables) (same structure the API creates), the insurance catalogue, 20 staff accounts and the **pensioner registry with 200 records** |
| `DEMO_pensioner_registry_200.csv` | The 200 pensioners (Pension ID, name, NID, date of birth, Employee ID, pension details, phone) |
| `staff_accounts.csv` | Admin / agent / claim officer logins (email + password) |
| `generate_database.py` | Script that produced the SQL (`python generate_database.py ..` rebuilds it) |

---

## How customers sign in

Customers sign in with their pension details (no email or password). Agents, claim officers and admins sign in with **email + password** only. On `/login`, the **Pension ID** tab asks for:

1. **Pension ID**, e.g. `DEMO-100001`
2. **NID number** stored in the registry, e.g. `1911417075364`
3. **Date of birth**, e.g. `1965-07-26`

If all three match an active registry record, a **6-digit OTP** is sent to the registry phone number.
There is no SMS gateway in the demo, so the code is shown on screen and saved in `backend/SmartPension.Api/App_Data/outbox/sms-*.txt`.
Set `Otp:ShowCodeOnScreen` to `false` once a real SMS service is connected.

After the OTP:

- **First sign-in:** the customer account is **created automatically** from the registry record.
  - Name (English + Bangla), NID, date of birth, gender, phone, occupation (retired designation and organization) and monthly pension are filled in.
  - Identity (KYC) is marked **Verified**, and the record is linked to the account.
- **Later sign-ins:** the same account opens, with all of its insurance data (policies, premiums, claims, bank accounts, nominees) stored in the database.
- **Pension record card:** customers see their full registry record on the dashboard and on the Profile page.
- **Optional password:** customers can set one on the Profile page.

Wrong details give one general message, so nobody can find out which part was wrong. A record that an admin deactivates can no longer be used to sign in.

### Try these

| Pension ID | NID | Date of birth | Phone in registry |
|---|---|---|---|
| `DEMO-100001` | `1911417075364` | `1965-07-26` | 01568151884 |
| `DEMO-100002` | `19598716897684697` | `1959-06-15` | 01909320819 |
| `DEMO-100004` | `5571784726` | `1962-09-25` | none (code shown on screen only) |
| `DEMO-100019` | `19656085651788365` | `1965-02-09` | 01362048425 |
| `DEMO-100181` | `19534365899143461` | `1953-06-12` | 01396362770 |

All 200 are in `DEMO_pensioner_registry_200.csv`. All names, NID numbers and phone numbers are made up.

---

## Import (XAMPP / phpMyAdmin)

1. XAMPP → **MySQL → Start**.
2. http://localhost/phpmyadmin → **Import** → `database/smart_pension.sql` → **Import**.
   This **deletes and re-creates** the `smart_pension` database.
3. Start the backend (`dotnet run`).

Command line: `mysql -u root -p < database/smart_pension.sql`

**Without importing:** the API creates the database itself. In Development it also imports `DEMO_pensioner_registry_200.csv`
(`Seed:RegistryCsv`), creates the admin and 3 demo accounts (`agent@`, `officer@`, `customer@smartpension.local`).

## What is inside

| Data | Rows |
|---|---|
| Pensioner registry (`PensionRecords`) | 200: 180 with an Employee ID, 20 old-age allowance; 151 with a phone number |
| Staff | 20: 1 super admin + 2 admins (`Admin@12345`), 12 agents (`Agent@12345`, agent12 is suspended), 5 claim officers (`Officer@12345`) |
| Customers, policies, premiums, claims | 0 at the start: created as pensioners sign in and use the system |
| Insurance types / plans | 6 / 14, including **Senior Health Care (55+)** and **Senior Life Protect (5 years)** for pensioners up to 85 / 80 |

## Admin

**Admin → Pensioner registry** shows the 200 records. From there an admin can:
- filter by **has account** or **no account yet**;
- import an updated CSV: **Check file** first (nothing saved), then **Import**. Existing Pension IDs are updated and new ones added;
- download the template;
- deactivate or activate a record.

Once a record has an account, its name, NID and date of birth cannot be changed by import. A changed monthly pension amount
is copied to the customer's profile.

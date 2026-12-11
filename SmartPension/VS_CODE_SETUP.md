# VS Code e Smart Pension cholano (step by step)

Ei guide follow korle backend (ASP.NET Core 8), frontend (React + Vite) ar MySQL database VS Code theke cholbe, ar demo account (admin, agent, claim officer, customer) nije theke toiri hobe.

---

## 1. Ekbar install korte hobe

| Software | Kothay pabe | Check command |
|---|---|---|
| .NET 8 SDK | https://dotnet.microsoft.com/download/dotnet/8.0 | `dotnet --version` → `8.x.x` |
| Node.js 20 LTS (ba 22) | https://nodejs.org | `node -v` |
| XAMPP (MySQL er jonno) | https://www.apachefriends.org | XAMPP Control Panel e MySQL **Start** |
| Visual Studio Code | https://code.visualstudio.com | — |
| VS Code extension: **C# Dev Kit** | VS Code → Extensions → "C# Dev Kit" | — |

> Project folder khulle VS Code nije theke C# Dev Kit install korte bolbe (`.vscode/extensions.json`). **Install** chapo.

---

## 2. Project kholo

1. `SmartPension.zip` unzip koro, jemon `D:\Projects\SmartPension`.
2. VS Code → **File → Open Folder** → `SmartPension` folder (jei folder e `backend` ar `frontend` ache) select koro.

---

## 3. MySQL chalu koro

1. XAMPP Control Panel → **MySQL → Start** (port 3306 sobuj hobe).
2. Database nije banate hobe na — API prothombar chalu hole `smart_pension` database ar sob table nije banabe.
3. Connection string thik koro: `backend/SmartPension.Api/appsettings.json`

   ```json
   "DefaultConnection": "Server=localhost;Port=3306;Database=smart_pension;User=root;Password=;"
   ```

   XAMPP e root er password na thakle `Password=;` (fanka) rakho. Password thakle seta likho.

### Database import (recommended)

`database/smart_pension.sql` e pura database ache: sob table, 14 ta plan, 20 ta staff account ar **200 jon pensioner er registry** (`database/DEMO_pensioner_registry_200.csv` theke).

1. http://localhost/phpmyadmin → **Import** → `database/smart_pension.sql` select → **Import**.
2. Eta `smart_pension` database muche notun kore banay. Tarpor backend chalao.
3. Staff der email/password: `database/staff_accounts.csv`. Pensioner login er details: `database/README.md`.

Import na korle o cholbe: API nije database banabe, CSV theke 200 registry record import korbe, ar 4 ta demo account banabe.

> Ager kono version cholie thakle phpMyAdmin (http://localhost/phpmyadmin) theke `smart_pension` database ta **Drop** kore dao, jate notun table toiri hoy.

---

## 4. Ek click e sob chalao

VS Code e **Ctrl + Shift + B** chapo → **"Run Smart Pension (backend + frontend)"** select koro.

Duita terminal khulbe:

| Terminal | Ki dekhbe | Mane |
|---|---|---|
| backend: run | `Seeded 6 insurance types and their plans.`, `Seeded demo data: ...` ar `Now listening on: http://localhost:5080` | API + database ready, demo data loaded |
| frontend: dev | `Local: http://localhost:5173/` | Website ready |

> `npm install` AI face model gulo o `frontend/public/models` e copy kore dey.
> **Prothombar** frontend chalanor age ekbar `npm install` lagbe: **Terminal → Run Task… → frontend: install** (ba terminal e `cd frontend` → `npm install`). Eta 1–3 minute lagte pare.

### Manually chalate chaile (duita terminal)

```bash
# Terminal 1 – backend
cd backend/SmartPension.Api
dotnet run

# Terminal 2 – frontend
cd frontend
npm install      # shudhu prothombar
npm run dev
```

### Debug korte chaile

**Run and Debug** (Ctrl + Shift + D) → **"Backend: debug API"** → F5. C# code e breakpoint dile oikhane theme jabe.

---

## 5. Check koro sob cholche kina

1. Browser e http://localhost:5080/api/health → `{"status":"ok",...}`
2. http://localhost:5080/swagger → sob API er list
3. http://localhost:5173 → login page

---

## 6. Login ar test

### Demo account (Development e nije toiri hoy)

| Portal | Login page | Email | Password |
|---|---|---|---|
| Admin (super admin) | http://localhost:5173/admin/login | `admin@smartpension.local` | `Admin@12345` |
| Agent | http://localhost:5173/agent/login | `agent@smartpension.local` | `Agent@12345` |
| Claim officer | http://localhost:5173/officer/login | `officer@smartpension.local` | `Officer@12345` |

### Customer (pensioner) login: Pension ID + NID + jonmo tarikh + OTP

http://localhost:5173/login → **Pension ID** tab:

| Pension ID | NID | Date of birth |
|---|---|---|
| `DEMO-100001` | `1911417075364` | `1965-07-26` |
| `DEMO-100002` | `19598716897684697` ba `EMP-66283` | `1959-06-15` |
| `DEMO-100181` | `19534365899143461` | `1953-06-12` |

1. 3 ta tottho dao → **Verify & send code**.
2. Registry er phone e 6-digit OTP jay. Demo te SMS gateway nai, tai code screen e dekhabe (**Use this code**). Code `backend/SmartPension.Api/App_Data/outbox/sms-*.txt` e o save hoy.
3. **Verify code & sign in** → prothom bar hole account nije toiri hoy: nam, NID, jonmo tarikh, phone, pension er details auto-fill, identity **Verified**.
4. Dashboard ar Profile e **Pension record** card e registry er sob tottho dekhabe. Policy, premium, claim sob database e oi account e thake.
5. Admin → **Pensioner registry** e oi record "Has account" dekhabe.

Bhul tottho dile "We could not find a pensioner record..." dekhabe. Sob 200 jon: `database/DEMO_pensioner_registry_200.csv`.

(Database import na kore chalale `customer@smartpension.local` / `Customer@12345` diye **Email & password** tab e o login kora jay.)

### Pura flow test

1. **Customer** (pensioner) → Browse plans → plan compare / premium calculator → **Apply** (pensioner der jonno **Senior Health Care (55+)**)
2. **Admin** → Policy applications → **Approve** (start date dao) → premium schedule toiri hoy
3. **Customer** → Premiums → **Pay** → sandbox gateway:
   - Card `4242 4242 4242 4242` → success, policy **Active**, receipt PDF
   - Card `4000 0000 0000 0002` ba bKash `01700000000` → declined (test)
4. **Customer** → Claims → **New claim** → document upload
5. **Claim officer** → Claim queue → **Take for review** → check gulo tick → approve (limit er moddhe) ba admin ke pathao
6. **Admin** → Claim payouts → **Mark as paid** (bank reference) → customer notification pay
7. **Agent** → notun customer register → tar jonno policy apply → premium paid hole commission dekhabe
8. **Customer** → Identity verification → **AI face verification**:
   - **Start camera** → Allow → **Enrol my face** → challenge (chokh er palok / matha ghorano) koro
   - Abar **Verify me** → "Face distance 0.3xx (limit 0.50)" dekhabe
9. Email (verification, password reset) SMTP chara `backend/SmartPension.Api/App_Data/outbox` folder e `.txt` file hisebe save hoy — link oikhan theke copy koro.

Aro detail checklist: `TESTING.md`.

---

## 6.5 Internet e share kora

Laptop theke onnoder link dite chaile `CLOUDFLARE.md` dekho: Cloudflare quick tunnel (`npm run share` + `cloudflared`) ba VS Code Ports tab (`npm run dev:share` → 5173 forward → Public).

## 7. Somossa hole

| Error | Karon | Solution |
|---|---|---|
| Website e "Cannot reach the server" | Backend chole na | backend terminal er red error dekho; http://localhost:5080/api/health check koro |
| `Unable to connect to any of the specified MySQL hosts` | MySQL off / port bhul | XAMPP e MySQL Start; port 3306 |
| `Access denied for user 'root'` | Password bhul | `appsettings.json` e `Password=` thik koro |
| `Unknown column` / `Table doesn't exist` | Purono database | phpMyAdmin theke `smart_pension` drop kore API abar chalao |
| `dotnet` command pawa jay na | .NET SDK nei / VS Code restart lagbe | .NET 8 SDK install → VS Code bondho kore abar kholo |
| `npm` pawa jay na | Node.js nei | Node.js install → VS Code restart |
| Port 5173 busy | Vite onno port e chole (5174) | Terminal e je URL dekhay oita kholo — development e CORS sob localhost port allow kore |
| Camera khule na | Browser permission | Address bar er camera icon → Allow; `localhost` e kaj kore |
| "AI models could not be loaded" | `public/models` nei ar internet o nei | `cd frontend` → `npm install` abar chalao (model copy hoy), ba internet on rakho |
| Box ashe kintu challenge pass hoy na | Alo kom / mukh choto | Alo te bosho, camera theke 40–60 cm dure, sojasoji takao |
| Demo account diye login hoy na | Purono database / `Seed:DemoData` off | `smart_pension` drop kore API abar chalao; `appsettings.Development.json` e `"DemoData": true` ache kina dekho |

---

## 8. Ashol (production) mode

1. `appsettings.Development.json` e `"DemoData": false` koro (demo agent / officer / customer toiri hobe na).
2. Admin → **Insurance types / Plans** e nijer plan, rate, coverage bosao; **System settings** e discount, grace period, KYC rule thik koro.
3. Agent ar claim officer Admin → **Agents / Claim officers** theke toiri koro — tara email e password set korar link pabe.
4. Email pathate `appsettings.json` er `Email` section e SMTP (jemon Gmail app password) dao.

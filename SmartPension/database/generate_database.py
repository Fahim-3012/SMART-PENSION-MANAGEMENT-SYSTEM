#!/usr/bin/env python3
"""Generates database/smart_pension.sql: the full Smart Pension schema (as EF Core + Pomelo creates it)
plus a realistic data set with 200 user accounts. Deterministic (fixed seed, fixed 'now')."""
import base64, csv, hashlib, math, os, random, struct, sys, uuid
from datetime import datetime, timedelta, date

OUT = sys.argv[1]  # project root
R = random.Random(20261125)
NOW = datetime(2026, 11, 25, 6, 0, 0)  # UTC (= 12:00 noon Dhaka)

# ------------------------------------------------------------------------------------------------ helpers
def gid():
    return str(uuid.UUID(int=R.getrandbits(128), version=4))

def stamp():
    return uuid.UUID(int=R.getrandbits(128), version=4).hex.upper()

_hash_cache = {}
def pw_hash(pw):
    salt = bytes(R.getrandbits(8) for _ in range(16))
    sub = hashlib.pbkdf2_hmac("sha512", pw.encode(), salt, 100000, 32)
    return base64.b64encode(b"\x01" + struct.pack(">III", 2, 100000, 16) + salt + sub).decode()

def q(v):
    if v is None: return "NULL"
    if isinstance(v, bool): return "1" if v else "0"
    if isinstance(v, int): return str(v)
    if isinstance(v, float): return repr(round(v, 6))
    if isinstance(v, Dec): return v.s
    if isinstance(v, datetime): return "'" + v.strftime("%Y-%m-%d %H:%M:%S.") + f"{v.microsecond:06d}'"
    if isinstance(v, date): return "'" + v.strftime("%Y-%m-%d 00:00:00.000000") + "'"
    s = str(v).replace("\\", "\\\\").replace("'", "\\'").replace("\n", "\\n").replace("\r", "")
    return "'" + s + "'"

class Dec:
    def __init__(self, x, places=2): self.v = round(float(x), places); self.s = f"{self.v:.{places}f}"
def D(x, places=2): return Dec(x, places)
def r2(x): return round(x + 1e-9, 2)

def add_months(d, n):
    m = d.month - 1 + n
    y = d.year + m // 12; m = m % 12 + 1
    import calendar
    day = min(d.day, calendar.monthrange(y, m)[1])
    return d.replace(year=y, month=m, day=day)

def rand_dt(a, b):
    if b <= a: return a
    return a + timedelta(seconds=R.randint(0, int((b - a).total_seconds())))

def office_time(d):  # a plausible daytime (UTC 3–12 = Dhaka 9am–6pm)
    return datetime(d.year, d.month, d.day, R.randint(3, 11), R.randint(0, 59), R.randint(0, 59))

def code(prefix, i, at): return f"{prefix}-{at.year}-{i:06d}"

TABLES = {}
UPLOADS = os.path.join(OUT, "backend", "SmartPension.Api", "App_Data", "uploads")
def fsize(rel):
    p = os.path.join(UPLOADS, rel)
    return os.path.getsize(p) if os.path.exists(p) else 0
def row(table, **kw):
    TABLES.setdefault(table, []).append(kw)
    return kw

# ------------------------------------------------------------------------------------------------ reference data
MALE = [("Rahim","রহিম"),("Karim","করিম"),("Abdul","আব্দুল"),("Mahmud","মাহমুদ"),("Tanvir","তানভীর"),("Sajid","সাজিদ"),("Imran","ইমরান"),
        ("Rakib","রাকিব"),("Shakil","শাকিল"),("Arif","আরিফ"),("Nazmul","নাজমুল"),("Habib","হাবিব"),("Jahid","জাহিদ"),("Mizanur","মিজানুর"),
        ("Rafiq","রফিক"),("Sohel","সোহেল"),("Kamrul","কামরুল"),("Mamun","মামুন"),("Fahim","ফাহিম"),("Ashraf","আশরাফ"),("Monir","মনির"),
        ("Shahin","শাহীন"),("Faruk","ফারুক"),("Nayeem","নাঈম"),("Rubel","রুবেল"),("Saiful","সাইফুল"),("Tariq","তারিক"),("Zahid","জাহিদ"),
        ("Belal","বেলাল"),("Anwar","আনোয়ার"),("Hasan","হাসান"),("Riyad","রিয়াদ")]
FEMALE = [("Fatema","ফাতেমা"),("Nasrin","নাসরিন"),("Ayesha","আয়েশা"),("Sumaiya","সুমাইয়া"),("Farhana","ফারহানা"),("Taslima","তাসলিমা"),
          ("Rokeya","রোকেয়া"),("Sharmin","শারমিন"),("Nusrat","নুসরাত"),("Jannatul","জান্নাতুল"),("Mitu","মিতু"),("Shirin","শিরিন"),
          ("Laila","লাইলা"),("Sabina","সাবিনা"),("Rumana","রুমানা"),("Moushumi","মৌসুমী"),("Tahmina","তাহমিনা"),("Afroza","আফরোজা"),
          ("Sadia","সাদিয়া"),("Nadia","নাদিয়া"),("Rehana","রেহানা"),("Kulsum","কুলসুম"),("Shapla","শাপলা"),("Lipi","লিপি"),
          ("Popy","পপি"),("Salma","সালমা"),("Anika","অনিকা"),("Tania","তানিয়া")]
LAST = [("Uddin","উদ্দিন"),("Hossain","হোসেন"),("Rahman","রহমান"),("Akter","আক্তার"),("Islam","ইসলাম"),("Ahmed","আহমেদ"),("Chowdhury","চৌধুরী"),
        ("Sarker","সরকার"),("Mia","মিয়া"),("Khan","খান"),("Begum","বেগম"),("Talukder","তালুকদার"),("Bhuiyan","ভূঁইয়া"),("Sheikh","শেখ"),
        ("Molla","মোল্লা"),("Haque","হক"),("Alam","আলম"),("Karim","করিম"),("Siddique","সিদ্দিকী"),("Mondal","মণ্ডল"),("Biswas","বিশ্বাস"),
        ("Das","দাস"),("Roy","রায়"),("Kabir","কবির")]
FEMALE_LAST_ONLY = {"Akter", "Begum"}
AREAS = [("Mirpur 10","Dhaka"),("Dhanmondi","Dhaka"),("Uttara Sector 7","Dhaka"),("Mohammadpur","Dhaka"),("Badda","Dhaka"),("Bashundhara R/A","Dhaka"),
         ("Motijheel","Dhaka"),("Jatrabari","Dhaka"),("Tongi","Gazipur"),("Board Bazar","Gazipur"),("Fatullah","Narayanganj"),("Agrabad","Chattogram"),
         ("Nasirabad","Chattogram"),("Halishahar","Chattogram"),("Zindabazar","Sylhet"),("Shahjalal Upashahar","Sylhet"),("Shaheb Bazar","Rajshahi"),
         ("Boyra","Khulna"),("Sonadanga","Khulna"),("Band Road","Barishal"),("Jahaj Company More","Rangpur"),("Ganginarpar","Mymensingh"),
         ("Kandirpar","Cumilla"),("Satmatha","Bogura"),("Chowhatta","Sylhet")]
OCCUPATIONS = [("Software engineer",(60000,180000)),("Teacher",(25000,60000)),("Businessman",(50000,250000)),("Doctor",(80000,220000)),
               ("Banker",(55000,150000)),("Government employee",(30000,90000)),("Shop owner",(30000,120000)),("Garments merchandiser",(35000,90000)),
               ("Nurse",(25000,55000)),("Driver",(18000,35000)),("Engineer",(60000,160000)),("Accountant",(35000,90000)),("Pharmacist",(30000,70000)),
               ("Homemaker",(0,0)),("Student",(0,0)),("Farmer",(15000,40000)),("Freelancer",(30000,150000)),("Lawyer",(50000,200000)),
               ("Sales executive",(25000,60000)),("Retired",(15000,50000))]
BANKS = [("Dutch-Bangla Bank","090"),("BRAC Bank","060"),("Islami Bank Bangladesh","125"),("Sonali Bank","200"),("Eastern Bank","095"),
         ("City Bank","225"),("Pubali Bank","175"),("Prime Bank","170"),("Janata Bank","135"),("Mutual Trust Bank","145"),("Agrani Bank","010")]
COUNTRIES = ["India","Thailand","Malaysia","Singapore","Nepal","Saudi Arabia","United Arab Emirates","United Kingdom","United States","Canada","Japan","Australia"]
ASIA = ["India","Thailand","Malaysia","Singapore","Nepal","Japan","Saudi Arabia","United Arab Emirates"]
HOSPITALS = ["Square Hospital","Evercare Hospital Dhaka","United Hospital","Labaid Specialized Hospital","Ibn Sina Hospital","Popular Medical College Hospital",
             "Chattogram Medical College Hospital","Imperial Hospital Chattogram","Mount Adora Hospital Sylhet","Rajshahi Medical College Hospital",
             "Khulna City Medical College Hospital","Bangabandhu Sheikh Mujib Medical University"]
ADMIN_UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36"
UAS = [ADMIN_UA,
       "Mozilla/5.0 (Linux; Android 14; SM-A546E) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36",
       "Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1",
       "Mozilla/5.0 (Macintosh; Intel Mac OS X 14_6) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15",
       "Mozilla/5.0 (Linux; Android 13; Redmi Note 12) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Mobile Safari/537.36"]
def ip(): return R.choice(["103.", "202.", "180.", "114.", "37."]) + f"{R.randint(10,250)}.{R.randint(0,255)}.{R.randint(1,254)}"

# Insurance catalogue — must mirror DbInitializer.SeedCatalog (ids 1..6 / 1..12)
TYPES = [
 dict(Code="LIFE",Name="Life Insurance",NameBn="জীবন বিমা",Icon="HeartHandshake",SortOrder=1,InsuredItemLabel=None,
      Description="Financial protection for your family if something happens to you, with term and savings options.",
      DescriptionBn="আপনার কিছু হলে পরিবারের আর্থিক সুরক্ষা — মেয়াদি ও সঞ্চয়ী বিকল্পসহ।",
      ClaimCategories="Death,Terminal illness,Permanent disability,Maturity"),
 dict(Code="HEALTH",Name="Health Insurance",NameBn="স্বাস্থ্য বিমা",Icon="HeartPulse",SortOrder=2,InsuredItemLabel=None,
      Description="Hospital, surgery and treatment costs for you and your family.",
      DescriptionBn="আপনার ও পরিবারের হাসপাতাল, অস্ত্রোপচার ও চিকিৎসার খরচ।",
      ClaimCategories="Hospitalization,Surgery,Outpatient,Critical illness,Maternity"),
 dict(Code="VEHICLE",Name="Vehicle Insurance",NameBn="যানবাহন বিমা",Icon="Car",SortOrder=3,InsuredItemLabel="Vehicle registration number",
      Description="Cover for cars and motorbikes against accidents, theft, fire and third-party liability.",
      DescriptionBn="গাড়ি ও মোটরসাইকেলের দুর্ঘটনা, চুরি, আগুন ও তৃতীয় পক্ষের দায় কভার।",
      ClaimCategories="Accident damage,Theft,Fire,Third-party liability,Natural disaster"),
 dict(Code="PROPERTY",Name="Property Insurance",NameBn="সম্পত্তি বিমা",Icon="Home",SortOrder=4,InsuredItemLabel="Property address",
      Description="Protects your home or building and its contents against fire, flood, storm and burglary.",
      DescriptionBn="আগুন, বন্যা, ঝড় ও চুরি থেকে আপনার বাড়ি ও মালামালের সুরক্ষা।",
      ClaimCategories="Fire,Flood,Storm,Burglary,Earthquake"),
 dict(Code="TRAVEL",Name="Travel Insurance",NameBn="ভ্রমণ বিমা",Icon="Plane",SortOrder=5,InsuredItemLabel="Destination country",
      Description="Medical emergencies, trip cancellation and lost baggage while travelling abroad.",
      DescriptionBn="বিদেশ ভ্রমণে জরুরি চিকিৎসা, ভ্রমণ বাতিল ও হারানো লাগেজ।",
      ClaimCategories="Medical emergency,Trip cancellation,Lost baggage,Flight delay,Passport loss"),
 dict(Code="BUSINESS",Name="Business Insurance",NameBn="ব্যবসা বিমা",Icon="Building2",SortOrder=6,InsuredItemLabel="Business name and address",
      Description="Keeps small and medium businesses running after property damage, liability claims or interruption.",
      DescriptionBn="সম্পত্তির ক্ষতি, দায় বা ব্যবসা বন্ধ থাকলে ক্ষুদ্র ও মাঝারি ব্যবসার সুরক্ষা।",
      ClaimCategories="Property damage,Business interruption,Public liability,Employee injury,Theft"),
]
TERMS = ("Premiums must be paid by the due date; a late fee applies after it.\n"
         "The policy lapses if a premium stays unpaid for more than 30 days after its due date and is reinstated when it is paid.\n"
         "Claims must be submitted with supporting documents and are subject to verification.\n"
         "The insurer pays the eligible loss up to the coverage amount, after the deductible and co-payment shown in this plan.\n"
         "False or misleading information makes the policy void.")
def P(t, code_, name, nameBn, desc, mn, mx, rate, minp, months, mina, maxa, age, wait, ded, cov, freq, nom, covered, excl, elig):
    return dict(type=t, Code=code_, Name=name, NameBn=nameBn, Description=desc, MinCoverage=mn, MaxCoverage=mx, BaseRatePercent=rate,
                MinAnnualPremium=minp, DurationMonths=months, MinAge=mina, MaxAge=maxa, AgeRated=age, WaitingPeriodDays=wait, Deductible=ded,
                ClaimCoveragePercent=cov, AllowedFrequencies=freq, RequiresNominee=nom, CoverageDetails=covered, Exclusions=excl, Eligibility=elig)
PLANS = [
 P(1,"LIFE-TERM-10","Term Life Protect (10 years)","টার্ম লাইফ প্রটেক্ট (১০ বছর)","Pure protection: a lump sum for your nominees if you die during the term. Low premium, high cover.",
   500000,10000000,0.6,3000,120,18,60,True,90,0,100,"Monthly,Quarterly,Yearly",True,
   "Death from any cause after the waiting period\nAccidental death from day one\nTerminal illness benefit (50% advance)",
   "Suicide in the first year\nDeath caused by war or riot\nUndisclosed pre-existing conditions","Age 18–60 at entry. Nominee required."),
 P(1,"LIFE-SAVINGS-5","Family Savings Life (5 years)","ফ্যামিলি সেভিংস লাইফ (৫ বছর)","Life cover plus a maturity benefit paid at the end of the term.",
   200000,5000000,1.5,5000,60,18,55,True,180,0,100,"Monthly,Quarterly,Yearly",True,
   "Death benefit equal to the coverage amount\nMaturity benefit at the end of the term\nPermanent disability benefit",
   "Self-inflicted injury\nDangerous sports without disclosure\nWar and terrorism","Age 18–55 at entry. Nominee required."),
 P(2,"HEALTH-BASIC","Health Shield Basic","হেলথ শিল্ড বেসিক","Hospitalisation and surgery cover for one person in network hospitals across Bangladesh.",
   100000,1000000,3.5,3500,12,18,65,True,30,2000,80,"Monthly,Quarterly,Yearly",False,
   "Hospital room and board\nSurgery and ICU\nDiagnostic tests during admission\nAmbulance up to BDT 3,000",
   "Cosmetic treatment\nDental and eye care unless due to an accident\nPre-existing conditions in the first year","Age 18–65. 30-day waiting period except accidents."),
 P(2,"HEALTH-FAMILY","Family Health Plus","ফ্যামিলি হেলথ প্লাস","One policy for the family: hospitalisation, surgery, maternity and outpatient care.",
   300000,3000000,4,8000,12,18,60,True,30,5000,90,"Monthly,Quarterly,Yearly",False,
   "Hospitalisation and surgery for the family\nMaternity up to BDT 50,000\nOutpatient visits up to BDT 10,000\nCritical illness lump sum",
   "Infertility treatment\nCosmetic surgery\nSelf-inflicted injury","Policyholder age 18–60; spouse and up to 3 children covered."),
 P(2,"HEALTH-SENIOR","Senior Health Care (55+)","সিনিয়র হেলথ কেয়ার (৫৫+)","Hospital and surgery cover designed for pensioners and senior citizens, with a fixed premium (no age loading).",
   100000,1000000,5,6000,12,55,85,False,60,3000,80,"Monthly,Quarterly,Yearly",False,
   "Hospital room and board\nSurgery and ICU\nDiagnostic tests during admission\nCataract and joint replacement after 1 year\nAmbulance up to BDT 3,000",
   "Cosmetic treatment\nPre-existing conditions in the first year\nLong-term nursing care","Age 55–85 at entry. 60-day waiting period except accidents."),
 P(1,"LIFE-SENIOR-5","Senior Life Protect (5 years)","সিনিয়র লাইফ প্রটেক্ট (৫ বছর)","Life cover for pensioners: a lump sum for the nominee to meet funeral and family costs.",
   100000,1000000,4,4000,60,55,80,False,180,0,100,"Monthly,Quarterly,Yearly",True,
   "Death from any cause after the waiting period\nAccidental death from day one",
   "Death from a pre-existing illness in the first year\nSuicide in the first year\nWar and riot","Age 55–80 at entry. Nominee required."),
 P(3,"VEHICLE-COMP","Car Comprehensive","কার কমপ্রিহেনসিভ","Own damage, theft, fire and third-party liability for private cars.",
   300000,10000000,2.5,6000,12,18,75,False,0,5000,100,"Quarterly,Yearly",False,
   "Accident damage to your car\nTheft and fire\nThird-party injury and property damage\nFlood and storm damage",
   "Driving without a valid licence\nDriving under the influence\nNormal wear and tear\nRacing","Private cars registered in Bangladesh. Owner age 18–75."),
 P(3,"VEHICLE-BIKE","Motorbike Cover","মোটরবাইক কভার","Affordable cover for motorbikes: accident damage, theft and third-party liability.",
   50000,500000,3,1500,12,18,70,False,0,1000,100,"Monthly,Yearly",False,
   "Accident damage\nTheft\nThird-party liability","Riding without a helmet or licence\nRacing\nMechanical breakdown","Registered motorbikes. Rider age 18–70."),
 P(4,"PROPERTY-HOME","Home Protect","হোম প্রটেক্ট","Protects your home and household contents.",
   500000,20000000,0.3,2000,12,18,80,False,15,5000,100,"Monthly,Quarterly,Yearly",False,
   "Fire and lightning\nFlood and storm\nBurglary of household contents\nTemporary accommodation after damage",
   "Gradual deterioration\nDamage while the home is empty for over 60 days\nWar and nuclear risks","Owner or tenant of a residential property in Bangladesh."),
 P(4,"PROPERTY-FIRE","Fire & Allied Perils","ফায়ার অ্যান্ড অ্যালাইড পেরিলস","Fire, explosion, earthquake and riot cover for buildings and stock.",
   1000000,50000000,0.2,3000,12,18,80,False,0,10000,100,"Quarterly,Yearly",False,
   "Fire and explosion\nEarthquake\nRiot and strike damage\nAircraft damage","Theft without forced entry\nElectrical breakdown without fire\nWar",
   "Commercial or residential buildings."),
 P(5,"TRAVEL-ASIA","Travel Asia (30 days)","ট্রাভেল এশিয়া (৩০ দিন)","Medical and travel cover for trips in Asia up to 30 days.",
   100000,2000000,1.2,500,1,18,75,False,0,1000,100,"Yearly",False,
   "Emergency medical treatment abroad\nTrip cancellation\nLost baggage up to BDT 30,000\nFlight delay over 12 hours",
   "Travel against medical advice\nPre-existing conditions\nAdventure sports","Travellers age 18–75. Pay once for the trip."),
 P(5,"TRAVEL-WORLD","Worldwide Travel (30 days)","ওয়ার্ল্ডওয়াইড ট্রাভেল (৩০ দিন)","Worldwide medical and travel cover for trips up to 30 days, including the USA and Europe.",
   500000,5000000,1.8,1000,1,18,75,False,0,2000,100,"Yearly",False,
   "Emergency medical treatment\nMedical evacuation\nTrip cancellation\nPassport loss assistance",
   "Pre-existing conditions\nTravel to sanctioned countries\nAdventure sports","Travellers age 18–75. Pay once for the trip."),
 P(6,"BUSINESS-SME","SME Business Shield","এসএমই বিজনেস শিল্ড","Package cover for small businesses: property, stock, business interruption and theft.",
   1000000,50000000,0.8,10000,12,18,75,False,0,20000,100,"Quarterly,Yearly",False,
   "Fire, flood and storm damage to premises and stock\nLoss of income during repairs (up to 3 months)\nBurglary and theft\nMoney in transit",
   "Losses from employee dishonesty\nCyber attacks\nGradual pollution","Registered small and medium enterprises."),
 P(6,"BUSINESS-LIAB","Public Liability","পাবলিক লায়াবিলিটি","Covers legal liability for injury or damage to customers and the public at your business premises.",
   500000,20000000,0.5,5000,12,18,75,False,0,10000,100,"Quarterly,Yearly",False,
   "Injury to visitors and customers\nDamage to third-party property\nLegal defence costs","Injury to your own employees\nProduct recall\nDeliberate acts",
   "Businesses with premises open to the public."),
]
SETTINGS = [
 ("RequireEmailVerification","false","Customers must confirm their email before signing in (true/false)","Security"),
 ("RequireKycForPolicy","false","Identity (KYC) must be verified before applying for a policy (true/false)","Rules"),
 ("RequireKycForClaims","true","Identity (KYC) must be verified before submitting a claim (true/false)","Rules"),
 ("FaceMatchThreshold","0.5","AI face match: maximum face distance accepted (0.3 strict – 0.7 loose)","Security"),
 ("QuarterlyDiscountPercent","2","Discount (%) for paying quarterly","Premium"),
 ("YearlyDiscountPercent","5","Discount (%) for paying yearly","Premium"),
 ("RenewalDiscountPercent","3","Loyalty discount (%) on renewals","Premium"),
 ("AgeLoadingPercentPerYear","2","Age-rated plans: premium increase (%) per year above the start age","Premium"),
 ("AgeLoadingStartAge","30","Age-rated plans: age from which loading applies","Premium"),
 ("DefaultAgentCommissionPercent","5","Default commission (%) for new agents","Premium"),
 ("PremiumReminderDays","7","Send premium due reminders this many days before the due date","Notifications"),
 ("ExpiryReminderDays","30","Send policy expiry reminders this many days before the end date","Notifications"),
 ("RenewalWindowDays","60","Customers can renew this many days before expiry (and after)","Rules"),
 ("EmailNotificationsEnabled","true","Send important notifications by email too (true/false)","Notifications"),
 ("SupportPhone","16xxx","Customer care phone (leave empty to hide)","Support"),
 ("SupportEmail","support@smartpension.local","Customer care email (leave empty to hide)","Support"),
 ("SupportHours","Sun–Thu, 9:00 AM – 5:00 PM","Customer care hours","Support"),
]

# ------------------------------------------------------------------------------------------------ catalogue rows
CAT_TIME = datetime(2024, 1, 1, 4, 0, 0)
for i, t in enumerate(TYPES, 1):
    row("InsuranceTypes", Id=i, Code=t["Code"], Name=t["Name"], NameBn=t["NameBn"], Description=t["Description"], DescriptionBn=t["DescriptionBn"],
        Icon=t["Icon"], InsuredItemLabel=t["InsuredItemLabel"], ClaimCategories=t["ClaimCategories"], IsActive=True, SortOrder=t["SortOrder"],
        CreatedAt=CAT_TIME, UpdatedAt=CAT_TIME)
for i, p in enumerate(PLANS, 1):
    p["Id"] = i
    row("InsurancePlans", Id=i, InsuranceTypeId=p["type"], Code=p["Code"], Name=p["Name"], NameBn=p["NameBn"], Description=p["Description"],
        CoverageDetails=p["CoverageDetails"], Exclusions=p["Exclusions"], Terms=TERMS, Eligibility=p["Eligibility"], MinCoverage=D(p["MinCoverage"]),
        MaxCoverage=D(p["MaxCoverage"]), BaseRatePercent=D(p["BaseRatePercent"], 3), MinAnnualPremium=D(p["MinAnnualPremium"]),
        DurationMonths=p["DurationMonths"], MinAge=p["MinAge"], MaxAge=p["MaxAge"], AgeRated=p["AgeRated"], WaitingPeriodDays=p["WaitingPeriodDays"],
        GracePeriodDays=30, LateFeePercent=D(2), Deductible=D(p["Deductible"]), ClaimCoveragePercent=D(p["ClaimCoveragePercent"]),
        AllowedFrequencies=p["AllowedFrequencies"], RequiresNominee=p["RequiresNominee"], IsActive=True, CreatedAt=CAT_TIME, UpdatedAt=CAT_TIME)

for k, v, d, g in SETTINGS:
    row("SystemSettings", Key=k, Value=v, Description=d, Group=g, UpdatedAt=CAT_TIME)

ROLE_IDS = {}
for name in ["Customer", "Agent", "ClaimOfficer", "Admin", "SuperAdmin"]:
    ROLE_IDS[name] = gid()
    row("AspNetRoles", Id=ROLE_IDS[name], Name=name, NormalizedName=name.upper(), ConcurrencyStamp=gid())

# ------------------------------------------------------------------------------------------------ users
USERS = []          # for the CSV
NOTIF = []
def user(email, name, password, roles, phone, created, active=True, confirmed=True, lang="en"):
    u = dict(Id=gid(), FullName=name, PreferredLanguage=lang, IsActive=active, CreatedAt=created, LastLoginAt=None,
             UserName=email, NormalizedUserName=email.upper(), Email=email, NormalizedEmail=email.upper(), EmailConfirmed=confirmed,
             PasswordHash=pw_hash(password), SecurityStamp=stamp(), ConcurrencyStamp=gid(), PhoneNumber=phone, PhoneNumberConfirmed=False,
             TwoFactorEnabled=False, LockoutEnd=None, LockoutEnabled=True, AccessFailedCount=0)
    row("AspNetUsers", **u)
    for r_ in roles: row("AspNetUserRoles", UserId=u["Id"], RoleId=ROLE_IDS[r_])
    u["_role"] = roles[-1] if roles[-1] != "Admin" or len(roles) == 1 else "Admin"
    u["_password"] = password
    USERS.append(u)
    return u

AUDIT = []
def audit(at, action, etype, eid, details, u, role=None):
    AUDIT.append(dict(UserId=u["Id"] if u else None, UserEmail=u["Email"] if u else None,
                      UserRole=role or (u["_role"] if u else None), Action=action, EntityType=etype,
                      EntityId=None if eid is None else str(eid), Details=details,
                      IpAddress=ip() if u else None, UserAgent=R.choice(UAS) if u else None, CreatedAt=at))

def notify(u, title, msg, title_bn, msg_bn, typ, link, at):
    NOTIF.append(dict(UserId=u["Id"], Title=title, Message=msg, TitleBn=title_bn, MessageBn=msg_bn, Type=typ, Link=link,
                      IsRead=at < NOW - timedelta(days=R.randint(2, 10)), CreatedAt=at))

used_phones = set()
def phone():
    while True:
        p = R.choice(["013", "014", "015", "016", "017", "018", "019"]) + f"{R.randint(0, 99999999):08d}"
        if p not in used_phones: used_phones.add(p); return p

def person(gender=None):
    g = gender or R.choice(["Male", "Female"])
    fn = R.choice(MALE if g == "Male" else FEMALE)
    while True:
        ln = R.choice(LAST)
        if g == "Male" and ln[0] in FEMALE_LAST_ONLY: continue
        return g, fn[0] + " " + ln[0], fn[1] + " " + ln[1]

# --- admins (3)
superadmin = user("admin@smartpension.local", "System Administrator", "Admin@12345", ["SuperAdmin", "Admin"], None, datetime(2024, 1, 1, 4, 0))
superadmin["_role"] = "SuperAdmin"
admin2 = user("admin2@smartpension.local", "Farhana Rahman", "Admin@12345", ["Admin"], phone(), datetime(2024, 1, 15, 5, 0))
admin3 = user("admin3@smartpension.local", "Tanvir Ahmed", "Admin@12345", ["Admin"], phone(), datetime(2024, 3, 2, 5, 0))
ADMINS = [superadmin, admin2, admin3]
audit(admin2["CreatedAt"], "AdminUser.Created", "User", admin2["Id"], "admin2@smartpension.local as Admin", superadmin)
audit(admin3["CreatedAt"], "AdminUser.Created", "User", admin3["Id"], "admin3@smartpension.local as Admin", superadmin)

# --- agents (12)
REGIONS = ["Dhaka North", "Dhaka South", "Chattogram", "Sylhet", "Rajshahi", "Khulna", "Barishal", "Rangpur", "Mymensingh", "Cumilla", "Gazipur", "Narayanganj"]
AGENTS = []
for i in range(12):
    if i == 0: g, name = "Male", "Karim Hossain"; email = "agent@smartpension.local"; ph = "01711000010"; used_phones.add(ph)
    else:
        g, name, _ = person(); email = f"agent{i + 1:02d}@smartpension.local"; ph = phone()
    joined = datetime(2024, 1, 20, 5, 0) + timedelta(days=i * 23 + R.randint(0, 15))
    suspended = i == 11
    u = user(email, name, "Agent@12345", ["Agent"], ph, joined, active=not suspended)
    a = row("Agents", Id=i + 1, UserId=u["Id"], AgentCode=code("AGT", i + 1, joined), FullName=name, Phone=ph, Region=REGIONS[i],
            LicenseNumber=f"IDRA-AG-{R.randint(1000, 9999)}", CommissionRatePercent=D(R.choice([4, 4.5, 5, 5, 5, 5.5, 6, 7])),
            Status="Suspended" if suspended else "Active", JoinedAt=joined)
    if i == 0: a["CommissionRatePercent"] = D(5); a["LicenseNumber"] = "IDRA-AG-2291"
    a["_user"] = u; AGENTS.append(a)
    audit(joined, "Agent.Created", "Agent", i + 1, f"{a['AgentCode']} {name}", R.choice(ADMINS[:2]))
    if suspended:
        audit(NOW - timedelta(days=20), "Agent.Updated", "Agent", i + 1, "Status: Suspended (licence renewal pending)", superadmin)

# --- claim officers (5)
OFFICERS = []
DEPTS = [("Health & Motor Claims", 50000), ("Health Claims", 50000), ("Life & Property Claims", 200000), ("Motor & Travel Claims", 100000), ("Business Claims", 30000)]
for i in range(5):
    if i == 0: name = "Nasrin Akter"; email = "officer@smartpension.local"; ph = "01711000020"; used_phones.add(ph)
    else:
        _, name, _ = person(); email = f"officer{i + 1:02d}@smartpension.local"; ph = phone()
    joined = datetime(2024, 2, 1, 5, 0) + timedelta(days=i * 40)
    u = user(email, name, "Officer@12345", ["ClaimOfficer"], ph, joined)
    o = row("ClaimOfficers", Id=i + 1, UserId=u["Id"], OfficerCode=code("CO", i + 1, joined), FullName=name, Phone=ph, Department=DEPTS[i][0],
            ApprovalLimit=D(DEPTS[i][1]), Status="Active", JoinedAt=joined)
    o["_user"] = u; OFFICERS.append(o)
    audit(joined, "ClaimOfficer.Created", "ClaimOfficer", i + 1, f"{o['OfficerCode']} {name}", superadmin)

# ------------------------------------------------------------------------------------------------ customers
used_nids = set()
def nid(dob):
    while True:
        kind = R.random()
        if kind < 0.35: n = f"{dob.year}{R.randint(0, 10**13 - 1):013d}"
        elif kind < 0.7: n = f"{R.randint(10**12, 10**13 - 1)}"
        else: n = f"{R.randint(10**9, 10**10 - 1)}"
        if n not in used_nids: used_nids.add(n); return n

def age_on(dob, on):
    a = on.year - dob.year
    if (on.month, on.day) < (dob.month, dob.day): a -= 1
    return a

CUSTOMERS = []
BANK_ID = [0]; BV = []
def bank_account(c, created, status, primary, reviewer=None, removed=False):
    BANK_ID[0] += 1
    bank, routing = R.choice(BANKS)
    acc = row("BankAccounts", Id=BANK_ID[0], CustomerId=c["Id"], BankName=bank, BranchName=c["_area"][0].split(" Sector")[0],
              AccountHolderName=c["FullName"], AccountNumber=f"{R.randint(10**12, 10**13 - 1)}", RoutingNumber=f"{routing}{R.randint(100000, 999999)}",
              IsPrimary=primary, Status=status, RejectionReason=None, VerifiedAt=None, VerifiedById=None, IsDeleted=removed,
              CreatedAt=created, UpdatedAt=created)
    row("BankVerifications", BankAccountId=acc["Id"], Action="Submitted", StatusAfter="Pending", Note=None, ActorId=c["UserId"],
        ActorName=c["FullName"], CreatedAt=created)
    audit(created, "BankAccount.Added", "BankAccount", acc["Id"], f"{bank} ****{acc['AccountNumber'][-4:]}", c["_user"])
    if status in ("Verified", "Rejected"):
        rv = reviewer or R.choice(ADMINS)
        at = min(created + timedelta(hours=R.randint(4, 72)), NOW - timedelta(hours=1))
        acc["UpdatedAt"] = at
        if status == "Verified":
            acc["VerifiedAt"] = at; acc["VerifiedById"] = rv["Id"]
            row("BankVerifications", BankAccountId=acc["Id"], Action="Verified", StatusAfter="Verified", Note=None, ActorId=rv["Id"],
                ActorName=rv["FullName"], CreatedAt=at)
            notify(c["_user"], "Bank account verified", f"Your {bank} account ending {acc['AccountNumber'][-4:]} was verified.",
                   "ব্যাংক অ্যাকাউন্ট যাচাই হয়েছে", f"আপনার {bank} অ্যাকাউন্ট (শেষ {acc['AccountNumber'][-4:]}) যাচাই করা হয়েছে।", "success", "/app/bank", at)
            audit(at, "BankAccount.Verified", "BankAccount", acc["Id"], None, rv)
        else:
            reason = R.choice(["Account holder name does not match the bank records.", "Routing number does not match the branch.",
                               "Account number could not be confirmed with the bank."])
            acc["RejectionReason"] = reason
            row("BankVerifications", BankAccountId=acc["Id"], Action="Rejected", StatusAfter="Rejected", Note=reason, ActorId=rv["Id"],
                ActorName=rv["FullName"], CreatedAt=at)
            notify(c["_user"], "Bank account rejected", f"Your bank account could not be verified: {reason}",
                   "ব্যাংক অ্যাকাউন্ট বাতিল", f"আপনার ব্যাংক অ্যাকাউন্ট যাচাই করা যায়নি: {reason}", "danger", "/app/bank", at)
            audit(at, "BankAccount.Rejected", "BankAccount", acc["Id"], reason, rv)
    if removed:
        at = min(acc["UpdatedAt"] + timedelta(days=R.randint(5, 60)), NOW - timedelta(hours=2))
        acc["UpdatedAt"] = at; acc["IsPrimary"] = False
        row("BankVerifications", BankAccountId=acc["Id"], Action="Removed", StatusAfter=status, Note="Removed by the customer",
            ActorId=c["UserId"], ActorName=c["FullName"], CreatedAt=at)
        audit(at, "BankAccount.Removed", "BankAccount", acc["Id"], None, c["_user"])
    return acc

account_status = {}
for k in R.sample(range(2, 181), 7): account_status[k] = "Suspended" if len([v for v in account_status.values() if v == "Suspended"]) < 4 else "Deactivated"

for n in range(1, 181):
    if n == 1:
        g, name, name_bn = "Male", "Rahim Uddin", "রহিম উদ্দিন"; email = "customer@smartpension.local"; ph = "01711000001"; used_phones.add(ph)
        dob = datetime(1990, 5, 10); created = NOW - timedelta(days=245); area = ("Mirpur 10", "Dhaka"); address = "House 12, Road 5, Mirpur 10, Dhaka"
        occ, income = "Software engineer", 85000; nid_ = "1990123456789"; used_nids.add(nid_); agent = AGENTS[0]
    else:
        g, name, name_bn = person(); email = f"cust{n:03d}@smartpension.local"; ph = phone()
        dob = datetime(R.randint(1962, 2004), R.randint(1, 12), R.randint(1, 28))
        created = rand_dt(datetime(2024, 3, 1, 3, 0), NOW - timedelta(days=2))
        area = R.choice(AREAS); address = f"House {R.randint(1, 120)}, Road {R.randint(1, 30)}, {area[0]}, {area[1]}"
        occ, rng = R.choice(OCCUPATIONS)
        if age_on(dob, NOW) < 24 and R.random() < 0.6: occ, rng = "Student", (0, 0)
        income = None if rng == (0, 0) else R.randrange(rng[0], rng[1] + 1, 500)
        nid_ = nid(dob)
        agent = R.choice(AGENTS) if R.random() < 0.65 else None
        if agent is AGENTS[11] and created > datetime(2025, 6, 1): agent = AGENTS[R.randint(0, 10)]
    st = account_status.get(n, "Active")
    by_agent = agent is not None and n != 1 and R.random() < 0.45
    u = user(email, name, "Customer@12345", ["Customer"], ph, created, active=(st == "Active"),
             confirmed=(R.random() < 0.93 or by_agent or n == 1), lang=("bn" if R.random() < 0.3 else "en"))
    c = row("Customers", Id=n, UserId=u["Id"], CustomerCode=code("CUS", n, created), FullName=name, FullNameBn=name_bn, NidNumber=nid_,
            DateOfBirth=dob, Gender=g, Phone=ph, Address=address, Occupation=occ, MonthlyIncome=None if income is None else D(income),
            Status=st, StatusReason=None, KycStatus="NotSubmitted", KycNote=None, KycSubmittedAt=None, KycReviewedAt=None, KycReviewedById=None,
            NidFrontPath=None, NidFrontContentType=None, NidBackPath=None, NidBackContentType=None, FaceDescriptor=None, FaceEnrolledAt=None,
            FacePhotoPath=None, AgentId=agent["Id"] if agent else None, CreatedAt=created, UpdatedAt=created)
    c["_user"] = u; c["_area"] = area; c["_agent"] = agent; c["_dob"] = dob
    CUSTOMERS.append(c)
    if by_agent:
        audit(created, "Customer.Registered", "Customer", n, f"{c['CustomerCode']} registered by agent {agent['AgentCode']}", agent["_user"])
        notify(agent["_user"], "Customer registered", f"{name} was registered and received a link to set a password.",
               "গ্রাহক নিবন্ধিত", f"{name} নিবন্ধিত হয়েছেন এবং পাসওয়ার্ড সেট করার লিংক পেয়েছেন।", "success", "/agent/customers", created)
    else:
        audit(created, "Customer.Registered", "Customer", n, c["CustomerCode"], u)
    notify(u, "Welcome to Smart Pension", "Your account is ready. Complete identity verification and add a bank account to submit claims.",
           "স্মার্ট পেনশনে স্বাগতম", "আপনার অ্যাকাউন্ট প্রস্তুত। দাবি জমা দিতে পরিচয় যাচাই সম্পন্ন করুন ও ব্যাংক অ্যাকাউন্ট যোগ করুন।",
           "info", "/app/dashboard", created)

    # KYC
    roll = R.random()
    kyc = "Verified" if n == 1 or roll < 0.72 else "Pending" if roll < 0.84 else "NotSubmitted" if roll < 0.95 else "Rejected"
    if kyc != "NotSubmitted":
        sub = min(created + timedelta(hours=R.randint(1, 96)), NOW - timedelta(hours=3))
        c.update(KycStatus=kyc, KycSubmittedAt=sub, NidFrontPath="demo/nid_front.jpg", NidFrontContentType="image/jpeg",
                 NidBackPath="demo/nid_back.jpg", NidBackContentType="image/jpeg", UpdatedAt=sub)
        audit(sub, "Kyc.Submitted", "Customer", n, None, u)
        if kyc in ("Verified", "Rejected"):
            rv = R.choice(ADMINS); at = min(sub + timedelta(hours=R.randint(2, 60)), NOW - timedelta(hours=1))
            c.update(KycReviewedAt=at, KycReviewedById=rv["Id"], UpdatedAt=at)
            if kyc == "Verified":
                notify(u, "Identity verified", "Your identity (KYC) has been verified.", "পরিচয় যাচাই সম্পন্ন",
                       "আপনার পরিচয় (KYC) যাচাই করা হয়েছে।", "success", "/app/identity", at)
                audit(at, "Kyc.Verified", "Customer", n, None, rv)
            else:
                c["KycNote"] = R.choice(["NID photo is blurred; please upload a clearer copy.", "Name on the NID does not match the profile.",
                                         "Back side of the NID is missing."])
                notify(u, "Identity verification rejected", c["KycNote"], "পরিচয় যাচাই বাতিল", c["KycNote"], "danger", "/app/identity", at)
                audit(at, "Kyc.Rejected", "Customer", n, c["KycNote"], rv)
        # face photo check history (manual review); live AI enrolment happens on first use
        if R.random() < 0.45:
            fsub = min(sub + timedelta(minutes=R.randint(5, 120)), NOW - timedelta(hours=2))
            fst = "Verified" if kyc == "Verified" else "Pending" if kyc == "Pending" else R.choice(["Rejected", "Pending"])
            fv = row("FaceVerifications", CustomerId=n, Purpose="Verification", PhotoPath="demo/face.jpg", PhotoContentType="image/jpeg",
                     Status=fst, Method="Manual", MatchDistance=None, LivenessPassed=None, LivenessChallenge=None, RejectionReason=None,
                     SubmittedAt=fsub, ReviewedAt=None, ReviewedById=None)
            c["FacePhotoPath"] = "demo/face.jpg"
            if fst != "Pending":
                rv = R.choice(ADMINS); fv["ReviewedAt"] = min(fsub + timedelta(hours=R.randint(2, 48)), NOW - timedelta(hours=1)); fv["ReviewedById"] = rv["Id"]
                if fst == "Rejected": fv["RejectionReason"] = "Face is not clearly visible in the photo."
                audit(fv["ReviewedAt"], "Face.ManualApproved" if fst == "Verified" else "Face.ManualRejected", "FaceVerification", None, None, rv)

    # bank accounts
    if st != "Deactivated":
        if kyc == "Verified" and (n == 1 or R.random() < 0.94):
            b_at = min(created + timedelta(hours=R.randint(2, 120)), NOW - timedelta(hours=5))
            primary = bank_account(c, b_at, "Verified" if (n == 1 or R.random() < 0.93) else "Pending", True)
            if n == 1: primary.update(BankName="Dutch-Bangla Bank", BranchName="Mirpur", AccountNumber="1234567890123", RoutingNumber="090261234")
            if R.random() < 0.12:
                b2 = min(b_at + timedelta(days=R.randint(10, 200)), NOW - timedelta(hours=4))
                bank_account(c, b2, R.choice(["Verified", "Pending", "Rejected"]), False, removed=R.random() < 0.25)
        elif kyc != "Verified" and R.random() < 0.5:
            b_at = min(created + timedelta(hours=R.randint(2, 120)), NOW - timedelta(hours=5))
            bank_account(c, b_at, R.choice(["Pending", "Pending", "Rejected"]), True)

    if st != "Active":
        c["StatusReason"] = R.choice(["Requested by the customer", "Duplicate account", "Fraud check in progress"]) if st == "Deactivated" \
            else R.choice(["Unpaid premiums and unreachable by phone", "Documents under investigation"])
        at = min(rand_dt(created + timedelta(days=3), NOW - timedelta(days=1)), NOW - timedelta(hours=1)); c["UpdatedAt"] = at
        audit(at, "Customer.UpdatedByAdmin", "Customer", n, f"Status: {st} ({c['StatusReason']})", R.choice(ADMINS))

# ------------------------------------------------------------------------------------------------ policies, premiums, commissions
POLICIES = []; PREMIUMS = []; COMMISSIONS = []
MONTHS_PER = {"Monthly": 1, "Quarterly": 3, "Yearly": 12}
TYPE_CODE = {t_i + 1: t["Code"] for t_i, t in enumerate(TYPES)}
NICE = [50000, 100000, 150000, 200000, 250000, 300000, 400000, 500000, 750000, 1000000, 1500000, 2000000, 2500000, 3000000, 4000000,
        5000000, 7500000, 10000000, 15000000, 20000000, 30000000, 50000000]

def quote(plan, coverage, freq, dob, at, renewal=False):
    base = max(r2(coverage * plan["BaseRatePercent"] / 100), plan["MinAnnualPremium"])
    loading = max(0, age_on(dob, at) - 30) * 2 if plan["AgeRated"] else 0
    disc = {"Monthly": 0, "Quarterly": 2, "Yearly": 5}[freq] + (3 if renewal else 0)
    annual = r2(base * (1 + loading / 100) * (1 - disc / 100))
    mp = MONTHS_PER[freq]; dur = max(1, plan["DurationMonths"])
    inst = r2(annual * min(mp, dur) / 12)
    return annual, inst, disc

def insured_item(plan):
    t = plan["type"]
    if t == 3:
        city = R.choice(["DHAKA METRO", "CHATTA METRO", "SYLHET METRO", "DHAKA", "GAZIPUR"])
        cls = "GA" if plan["Code"] == "VEHICLE-COMP" else "LA"
        return f"{city}-{cls} {R.randint(11, 39)}-{R.randint(1000, 9999)}"
    if t == 4: return f"House {R.randint(1, 99)}, Road {R.randint(1, 30)}, {R.choice(AREAS)[0]}"
    if t == 5: return R.choice(ASIA) if plan["Code"] == "TRAVEL-ASIA" else R.choice(COUNTRIES)
    if t == 6:
        return R.choice(["Rahman Traders", "Bismillah Store", "Green Leaf Pharmacy", "Shapla Garments", "City Electronics", "Mayer Doa Hotel",
                         "Nirob Computer Point", "Sonar Bangla Rice Mill"]) + ", " + R.choice(AREAS)[0]
    return None

def pick_plan(c, at, want=None):
    age = age_on(c["_dob"], at)
    ok = [p for p in PLANS if p["MinAge"] <= age <= p["MaxAge"] and (want is None or want(p))]
    weights = {1: 18, 2: 30, 3: 22, 4: 12, 5: 8, 6: 10}
    return R.choices(ok, weights=[weights[p["type"]] / sum(1 for q_ in ok if q_["type"] == p["type"]) for p in ok])[0]

def pick_cov(plan, c):
    opts = [v for v in NICE if plan["MinCoverage"] <= v <= plan["MaxCoverage"]]
    return R.choice(opts[: max(2, len(opts) * 2 // 3)])

PAY_METHODS = ["BKash"] * 35 + ["Nagad"] * 18 + ["Rocket"] * 7 + ["Card"] * 15 + ["BankTransfer"] * 12 + ["Cash"] * 13

def pay(prem, policy, c, at, late=False):
    method = R.choice(PAY_METHODS)
    prem["Status"] = "Paid"; prem["PaidAt"] = at; prem["Method"] = method
    prem["LateFee"] = D(r2(prem["_amt"] * 0.02)) if late else D(0)
    prem["AmountPaid"] = D(prem["_amt"] + (prem["LateFee"].v if late else 0))
    prem["ReceiptNumber"] = f"RCPT-{at:%Y%m%d}-{prem['Id']:06d}"
    if method in ("BankTransfer", "Cash"):
        rv = R.choice(ADMINS); prem["RecordedById"] = rv["Id"]
        prem["TransactionId"] = f"TXN-{at:%Y%m%d}-{uuid.UUID(int=R.getrandbits(128)).hex[:8].upper()}" if method == "Cash" else f"BEFTN{R.randint(10**9, 10**10 - 1)}"
        prem["Note"] = "Paid at the branch office" if method == "Cash" else "Bank deposit slip checked"
    else:
        prem["RecordedById"] = c["UserId"]
        prem["TransactionId"] = f"SBX-{method.upper()}-{at:%y%m%d%H%M%S}-{R.randint(1000, 9999)}"
    prem["UpdatedAt"] = at
    if len(PAID_LOG) < 10**9: PAID_LOG.append((prem, policy, c))
    if policy["AgentId"]:
        ag = AGENTS[policy["AgentId"] - 1]; rate = ag["CommissionRatePercent"].v
        cm = dict(AgentId=ag["Id"], PolicyId=policy["Id"], PremiumPaymentId=prem["Id"], PremiumAmount=D(prem["_amt"]), RatePercent=D(rate),
                  Amount=D(r2(prem["_amt"] * rate / 100)), Status="Pending", PayoutReference=None, CreatedAt=at, PaidAt=None, _ag=ag)
        COMMISSIONS.append(cm)
PAID_LOG = []

PREM_ID = [0]
def make_policy(c, plan, status, applied, freq=None, coverage=None, renewal_of=None, start=None, created_by=None):
    freqs = plan["AllowedFrequencies"].split(",")
    freq = freq or R.choices(freqs, weights=[{"Monthly": 45, "Quarterly": 25, "Yearly": 30}[f] for f in freqs])[0]
    coverage = coverage or pick_cov(plan, c)
    annual, inst, disc = quote(plan, coverage, freq, c["_dob"], applied, renewal=renewal_of is not None)
    pid = len(POLICIES) + 1
    agent = c["_agent"] if c["_agent"] and (R.random() < 0.9 or created_by == "agent") else None
    creator = agent["_user"] if created_by == "agent" and agent else c["_user"]
    pol = dict(Id=pid, PolicyNumber=f"POL-{TYPE_CODE[plan['type']]}-{applied.year}-{pid:06d}", CustomerId=c["Id"], InsurancePlanId=plan["Id"],
               AgentId=agent["Id"] if agent else None, CoverageAmount=D(coverage), PaymentFrequency=freq, AnnualPremium=D(annual),
               InstallmentAmount=D(inst), DiscountPercent=D(disc), DurationMonths=plan["DurationMonths"], InsuredItem=insured_item(plan),
               ApplicationNote=(f"Applied through agent {agent['FullName']}." if creator is not c["_user"] else
                                (R.choice([None, None, "Please call me before approval.", "Existing customer of another insurer.", None]))),
               Status=status, StatusReason=None, AppliedAt=applied, ReviewedAt=None, ReviewedById=None, StartDate=None, EndDate=None,
               ActivatedAt=None, CancelledAt=None, ExpiryReminderSentAt=None, RenewedFromPolicyId=renewal_of["Id"] if renewal_of else None,
               IsRenewed=False, CreatedByUserId=creator["Id"], UpdatedAt=applied, _plan=plan, _c=c, _prems=[], _inst=inst)
    POLICIES.append(pol)
    audit(applied, "Policy.Applied" if not renewal_of else "Policy.Renewed", "Policy", pid, f"{pol['PolicyNumber']} {plan['Name']} BDT {coverage:,.0f}", creator)
    for adm in ADMINS[:1] if not renewal_of else []:
        notify(adm, "New policy application", f"{c['FullName']} applied for {plan['Name']} ({pol['PolicyNumber']}).", "নতুন পলিসি আবেদন",
               f"{c['FullName']} {plan['NameBn']} এর জন্য আবেদন করেছেন ({pol['PolicyNumber']})।", "info", f"/admin/policies/{pid}", applied)
    if status in ("Pending",): return pol
    reviewer = R.choice(ADMINS)
    if status == "Rejected":
        rv_at = min(applied + timedelta(hours=R.randint(6, 72)), NOW - timedelta(hours=1))
        pol.update(ReviewedAt=rv_at, ReviewedById=reviewer["Id"], UpdatedAt=rv_at, StatusReason=R.choice([
            "Coverage amount is too high for the declared income.", "Medical history needs further documents; please apply again with reports.",
            "Insured item details could not be verified.", "Age is outside the plan limits for the selected term."]))
        audit(rv_at, "Policy.Rejected", "Policy", pid, pol["StatusReason"], reviewer)
        notify(c["_user"], "Application rejected", f"Your application {pol['PolicyNumber']} was rejected: {pol['StatusReason']}", "আবেদন বাতিল",
               f"আপনার আবেদন {pol['PolicyNumber']} বাতিল হয়েছে: {pol['StatusReason']}", "danger", f"/app/policies/{pid}", rv_at)
        return pol
    # approved / active / lapsed / expired / cancelled: schedule
    rv_at = start - timedelta(hours=R.randint(2, 40)) if start else None
    rv_at = min(max(rv_at, applied + timedelta(hours=2)), NOW - timedelta(minutes=R.randint(60, 900)))
    pol.update(ReviewedAt=rv_at, ReviewedById=reviewer["Id"], StartDate=start)
    end = add_months(start, max(1, plan["DurationMonths"])) - timedelta(days=1)
    pol["EndDate"] = end
    audit(rv_at, "Policy.Approved", "Policy", pid, f"Start {start:%Y-%m-%d}", reviewer)
    notify(c["_user"], "Policy approved", f"Your policy {pol['PolicyNumber']} was approved. Pay the first premium to activate it.", "পলিসি অনুমোদিত",
           f"আপনার পলিসি {pol['PolicyNumber']} অনুমোদিত হয়েছে। সক্রিয় করতে প্রথম প্রিমিয়াম পরিশোধ করুন।", "success", f"/app/policies/{pid}", rv_at)
    mp = MONTHS_PER[freq]; count = max(1, math.ceil(max(1, plan["DurationMonths"]) / mp))
    for i in range(count):
        PREM_ID[0] += 1
        pr = dict(Id=PREM_ID[0], PolicyId=pid, InstallmentNumber=i + 1, DueDate=add_months(start, i * mp), Amount=D(inst), LateFee=D(0),
                  AmountPaid=D(0), Status="Pending", InvoiceNumber=f"INV-{pid:06d}-{i + 1:03d}", ReceiptNumber=None, Method=None, TransactionId=None,
                  PaidAt=None, RecordedById=None, Note=None, ReminderSentAt=None, CreatedAt=rv_at, UpdatedAt=rv_at, _amt=inst)
        PREMIUMS.append(pr); pol["_prems"].append(pr)
    return pol

def settle(pol, status, lapse_from=None, cancel_at=None):
    """Pays the instalments that fall due before NOW according to the target status."""
    c = pol["_c"]; prems = pol["_prems"]; first_paid = None
    overdue_k = None
    if status == "Active" and len(prems) > 1 and R.random() < 0.14:
        due_past = [p for p in prems if p["InstallmentNumber"] > 1 and NOW - timedelta(days=29) <= p["DueDate"] <= NOW - timedelta(days=1)]
        if due_past: overdue_k = due_past[-1]["InstallmentNumber"]
    for p in prems:
        k = p["InstallmentNumber"]
        if cancel_at and p["DueDate"] > cancel_at:
            p["Status"] = "Cancelled"; p["UpdatedAt"] = cancel_at; continue
        if p["DueDate"] > NOW:
            if p["DueDate"] <= NOW + timedelta(days=7) and status == "Active":
                p["ReminderSentAt"] = p["DueDate"] - timedelta(days=7) if p["DueDate"] - timedelta(days=7) <= NOW else NOW - timedelta(hours=3)
                notify(c["_user"], "Premium due soon", f"Instalment {k} of {pol['PolicyNumber']} (BDT {p['_amt']:,.2f}) is due on {p['DueDate']:%d %b %Y}.",
                       "প্রিমিয়াম পরিশোধের সময় ঘনিয়ে এসেছে", f"{pol['PolicyNumber']} এর কিস্তি {k} (৳{p['_amt']:,.2f}) {p['DueDate']:%d-%m-%Y} তারিখে দেয়।",
                       "warning", "/app/premiums", p["ReminderSentAt"])
            continue
        if (lapse_from and k >= lapse_from) or (overdue_k and k >= overdue_k):
            p["Status"] = "Overdue"; p["UpdatedAt"] = p["DueDate"] + timedelta(days=1)
            p["ReminderSentAt"] = p["DueDate"] - timedelta(days=7)
            continue
        late = k > 1 and R.random() < 0.09
        at = office_time(p["DueDate"] + timedelta(days=R.randint(2, 20))) if late else office_time(p["DueDate"] - timedelta(days=R.randint(0, 6)))
        if k == 1: at = max(at, pol["ReviewedAt"] + timedelta(hours=1)); late = False
        at = min(at, NOW - timedelta(hours=1))
        if at.date() <= p["DueDate"].date(): late = False
        pay(p, pol, c, at, late)
        if first_paid is None: first_paid = at
    if first_paid:
        pol["ActivatedAt"] = first_paid
        audit(first_paid, "Policy.Activated", "Policy", pol["Id"], None, c["_user"])
        notify(c["_user"], "Policy active", f"Your policy {pol['PolicyNumber']} is now active.", "পলিসি সক্রিয়",
               f"আপনার পলিসি {pol['PolicyNumber']} এখন সক্রিয়।", "success", f"/app/policies/{pol['Id']}", first_paid)
    pol["UpdatedAt"] = max([pol["UpdatedAt"]] + [p["UpdatedAt"] for p in prems])

def start_for(c, plan, lo, hi):
    lo = max(lo, c["CreatedAt"] + timedelta(days=3))
    if hi <= lo: return None
    d = rand_dt(lo, hi)
    return datetime(d.year, d.month, d.day)

def new_policy(c, status):
    today = datetime(NOW.year, NOW.month, NOW.day)
    if status == "Pending":
        applied = max(NOW - timedelta(hours=R.randint(6, 240)), c["CreatedAt"] + timedelta(hours=1))
        return make_policy(c, pick_plan(c, applied), "Pending", applied)
    if status == "Rejected":
        applied = rand_dt(c["CreatedAt"] + timedelta(hours=2), NOW - timedelta(days=2))
        return make_policy(c, pick_plan(c, applied), "Rejected", applied)
    if status == "Approved":
        start = today + timedelta(days=R.randint(1, 7))
        applied = max(NOW - timedelta(hours=R.randint(30, 200)), c["CreatedAt"] + timedelta(hours=1))
        return make_policy(c, pick_plan(c, applied), "Approved", applied, start=start)
    if status == "Expired":
        plan = pick_plan(c, NOW - timedelta(days=400), lambda p: p["DurationMonths"] <= 12)
        dur = plan["DurationMonths"]
        s = start_for(c, plan, add_months(NOW, -dur - 10), add_months(NOW, -dur) - timedelta(days=2))
        if not s: return None
        pol = make_policy(c, plan, "Expired", s - timedelta(days=R.randint(1, 5), hours=R.randint(0, 20)), start=s)
        settle(pol, "Expired"); pol["UpdatedAt"] = pol["EndDate"] + timedelta(days=1, hours=1)
        audit(pol["UpdatedAt"], "Policy.Expired", "Policy", pol["Id"], None, None)
        return pol
    if status == "Lapsed":
        plan = pick_plan(c, NOW - timedelta(days=200), lambda p: p["DurationMonths"] >= 12 and ("Monthly" in p["AllowedFrequencies"] or "Quarterly" in p["AllowedFrequencies"]))
        freq = "Monthly" if "Monthly" in plan["AllowedFrequencies"] else "Quarterly"
        mp = MONTHS_PER[freq]
        s = start_for(c, plan, add_months(NOW, -min(plan["DurationMonths"], 11) + 0), NOW - timedelta(days=95 if freq == "Monthly" else 130))
        if not s: return None
        pol = make_policy(c, plan, "Lapsed", s - timedelta(days=R.randint(1, 4), hours=R.randint(0, 20)), freq=freq, start=s)
        cands = [p for p in pol["_prems"] if p["InstallmentNumber"] > 1 and NOW - timedelta(days=100) <= p["DueDate"] <= NOW - timedelta(days=31)]
        if not cands: POLICIES.pop(); [PREMIUMS.pop() for _ in pol["_prems"]]; PREM_ID[0] -= len(pol["_prems"]); return None
        k = cands[0]["InstallmentNumber"]
        settle(pol, "Lapsed", lapse_from=k)
        lapsed_at = cands[0]["DueDate"] + timedelta(days=31, hours=2)
        pol.update(StatusReason=f"Premium instalment {k} unpaid for more than 30 days.", UpdatedAt=lapsed_at)
        audit(lapsed_at, "Policy.Lapsed", "Policy", pol["Id"], pol["StatusReason"], None)
        notify(c["_user"], "Policy lapsed", f"{pol['PolicyNumber']} lapsed because a premium is overdue. Pay the overdue premiums to reinstate it.",
               "পলিসি ল্যাপস হয়েছে", f"প্রিমিয়াম বকেয়া থাকায় {pol['PolicyNumber']} ল্যাপস হয়েছে। বকেয়া পরিশোধ করলে পুনরায় সক্রিয় হবে।",
               "danger", "/app/premiums", lapsed_at)
        return pol
    if status == "Cancelled":
        plan = pick_plan(c, NOW - timedelta(days=150), lambda p: p["DurationMonths"] >= 12)
        s = start_for(c, plan, add_months(NOW, -11), NOW - timedelta(days=40))
        if not s: return None
        cancel_at = office_time(rand_dt(s + timedelta(days=20), NOW - timedelta(days=2)))
        pol = make_policy(c, plan, "Cancelled", s - timedelta(days=R.randint(1, 4), hours=R.randint(0, 20)), start=s)
        settle(pol, "Cancelled", cancel_at=cancel_at)
        pol.update(CancelledAt=cancel_at, UpdatedAt=cancel_at, StatusReason=R.choice([
            "Customer request: moved abroad.", "Customer request: switched to an employer group policy.", "Vehicle sold.",
            "Customer request: premium no longer affordable.", "Business closed."]))
        audit(cancel_at, "Policy.Cancelled", "Policy", pol["Id"], pol["StatusReason"], c["_user"])
        return pol
    # Active
    plan = pick_plan(c, NOW - timedelta(days=60))
    dur = plan["DurationMonths"]
    lo = add_months(NOW, -min(dur, 30)) + timedelta(days=3) if dur > 1 else NOW - timedelta(days=26)
    s = start_for(c, plan, lo, NOW - timedelta(days=1))
    if not s: return None
    pol = make_policy(c, plan, "Active", s - timedelta(days=R.randint(1, 4), hours=R.randint(0, 20)),
                      start=s, created_by="agent" if c["_agent"] and R.random() < 0.35 else None)
    settle(pol, "Active")
    if pol["EndDate"] <= NOW + timedelta(days=30):
        pol["ExpiryReminderSentAt"] = max(pol["EndDate"] - timedelta(days=30), pol["ActivatedAt"] or pol["StartDate"])
        notify(c["_user"], "Policy expiring soon", f"{pol['PolicyNumber']} ends on {pol['EndDate']:%d %b %Y}. Renew it to stay covered.",
               "পলিসির মেয়াদ শেষ হচ্ছে", f"{pol['PolicyNumber']} এর মেয়াদ {pol['EndDate']:%d-%m-%Y} তারিখে শেষ হবে। সুরক্ষিত থাকতে নবায়ন করুন।",
               "warning", f"/app/policies/{pol['Id']}", pol["ExpiryReminderSentAt"])
    return pol

def renew(old):
    c = old["_c"]; plan = old["_plan"]
    s = old["EndDate"] + timedelta(days=1)
    if add_months(s, plan["DurationMonths"]) <= NOW + timedelta(days=2) or s > NOW: return None
    applied = office_time(old["EndDate"] - timedelta(days=R.randint(3, 40)))
    pol = make_policy(c, plan, "Active", applied, freq=old["PaymentFrequency"], coverage=old["CoverageAmount"].v, renewal_of=old, start=s)
    old["IsRenewed"] = True
    settle(pol, "Active")
    return pol

STATUS_W = [("Active", 58), ("Expired", 11), ("Pending", 8), ("Approved", 4), ("Lapsed", 7), ("Cancelled", 6), ("Rejected", 4)]
for c in CUSTOMERS:
    if c["Id"] == 1: continue
    if c["Status"] == "Deactivated" and R.random() < 0.5: continue
    k = R.choices([0, 1, 2, 3, 4], weights=[9, 40, 32, 15, 4])[0]
    if c["Status"] != "Active": k = 1
    for _ in range(k):
        st = R.choices([s_ for s_, _w in STATUS_W], weights=[_w for _s, _w in STATUS_W])[0]
        if c["Status"] != "Active": st = R.choice(["Lapsed", "Cancelled", "Expired"])
        pol = new_policy(c, st)
        if pol and st == "Expired" and R.random() < 0.45: renew(pol)

# customer 1 — the documented demo account
c1 = CUSTOMERS[0]
hb = PLANS[2]; lt = PLANS[0]
s1 = datetime(NOW.year, NOW.month, NOW.day) - timedelta(days=0)
s1 = add_months(s1, -3)
p1 = make_policy(c1, hb, "Active", s1 - timedelta(days=3), freq="Monthly", coverage=500000, start=s1)
p1["AgentId"] = AGENTS[0]["Id"]
for p in p1["_prems"]:
    if p["InstallmentNumber"] <= 3: pay(p, p1, c1, office_time(p["DueDate"]))
p1["ActivatedAt"] = p1["_prems"][0]["PaidAt"]
nxt = p1["_prems"][3]
p2 = make_policy(c1, lt, "Pending", NOW - timedelta(days=2), freq="Yearly", coverage=2000000, created_by="agent")
for p in p1["_prems"][3:4]:
    p["ReminderSentAt"] = p["DueDate"] - timedelta(days=7)
    notify(c1["_user"], "Premium due soon", f"Instalment 4 of {p1['PolicyNumber']} (BDT {p['_amt']:,.2f}) is due on {p['DueDate']:%d %b %Y}.",
           "প্রিমিয়াম পরিশোধের সময় ঘনিয়ে এসেছে", f"{p1['PolicyNumber']} এর কিস্তি ৪ (৳{p['_amt']:,.2f}) {p['DueDate']:%d-%m-%Y} তারিখে দেয়।",
           "warning", "/app/premiums", p["ReminderSentAt"])

# ------------------------------------------------------------------------------------------------ nominees
RELS_M = ["Spouse", "Son", "Daughter", "Mother", "Father", "Brother", "Sister"]
for c in CUSTOMERS:
    life = [p for p in POLICIES if p["CustomerId"] == c["Id"] and p["_plan"]["RequiresNominee"]]
    if not life and R.random() > 0.35: continue
    first = min([p["AppliedAt"] for p in life], default=c["CreatedAt"] + timedelta(days=R.randint(1, 30)))
    at = max(c["CreatedAt"] + timedelta(hours=1), min(first - timedelta(hours=R.randint(1, 48)), NOW - timedelta(hours=3)))
    count = 1 if R.random() < 0.65 else 2
    shares = [100] if count == 1 else R.choice([[50, 50], [60, 40], [70, 30]])
    for i in range(count):
        rel = "Spouse" if i == 0 and age_on(c["_dob"], NOW) > 26 else R.choice(RELS_M)
        if rel in ("Son", "Daughter") and c["_dob"].year + 20 > 2020: rel = R.choice(["Mother", "Father", "Brother", "Sister"])
        g = {"Son": "Male", "Father": "Male", "Brother": "Male", "Daughter": "Female", "Mother": "Female", "Sister": "Female"}.get(rel)
        if rel == "Spouse": g = "Female" if c["Gender"] == "Male" else "Male"
        _, nm, _ = person(g)
        if c["Id"] == 1 and i == 0: nm, rel = "Fatema Begum", "Spouse"
        dob = datetime(R.randint(1955, 2012), R.randint(1, 12), R.randint(1, 28))
        if rel in ("Son", "Daughter"): dob = datetime(R.randint(max(c["_dob"].year + 20, 1985), 2020), R.randint(1, 12), R.randint(1, 28))
        if rel in ("Father", "Mother"): dob = datetime(R.randint(1940, c["_dob"].year - 18), R.randint(1, 12), R.randint(1, 28))
        adult = age_on(dob, NOW) >= 18
        st = "Verified" if R.random() < 0.8 or c["Id"] == 1 else "Pending"
        rv = R.choice(ADMINS)
        n_ = row("Nominees", CustomerId=c["Id"], FullName=nm, Relationship=rel, NidNumber=nid(dob) if adult else None, Phone=phone() if adult else None,
                 DateOfBirth=dob, SharePercentage=D(shares[i]), DocumentPath="demo/nominee_nid.jpg" if adult and R.random() < 0.6 else None,
                 DocumentContentType=None, DocumentName=None, Status=st, ReviewNote=None,
                 ReviewedAt=min(at + timedelta(hours=R.randint(3, 60)), NOW - timedelta(hours=1)) if st == "Verified" else None,
                 ReviewedById=rv["Id"] if st == "Verified" else None, IsDeleted=False, DeletedAt=None, CreatedAt=at, UpdatedAt=at)
        if n_["DocumentPath"]: n_.update(DocumentContentType="image/jpeg", DocumentName="nominee-nid.jpg")
        audit(at, "Nominee.Added", "Nominee", None, f"{nm} ({rel}) {shares[i]}%", c["_user"])
    if R.random() < 0.06:  # a removed nominee kept in history
        _, nm, _ = person()
        dt = min(at + timedelta(days=R.randint(10, 90)), NOW - timedelta(hours=2))
        row("Nominees", CustomerId=c["Id"], FullName=nm, Relationship="Brother", NidNumber=None, Phone=phone(), DateOfBirth=None,
            SharePercentage=D(0), DocumentPath=None, DocumentContentType=None, DocumentName=None, Status="Pending", ReviewNote=None, ReviewedAt=None,
            ReviewedById=None, IsDeleted=True, DeletedAt=dt, CreatedAt=at, UpdatedAt=dt)

# ------------------------------------------------------------------------------------------------ commission payouts
batches = {}
for cm in COMMISSIONS:
    pay_day = datetime(cm["CreatedAt"].year + (cm["CreatedAt"].month // 12), cm["CreatedAt"].month % 12 + 1, 5, 6, 0)
    if pay_day <= NOW and not (cm["_ag"]["Status"] == "Suspended" and cm["CreatedAt"] > NOW - timedelta(days=60)):
        ref = f"AGT-PAY-{cm['CreatedAt']:%Y%m}-{cm['_ag']['AgentCode'][-6:]}"
        cm.update(Status="Paid", PaidAt=pay_day, PayoutReference=ref)
        batches.setdefault((cm["_ag"]["Id"], ref), [cm["_ag"], pay_day, 0.0])[2] += cm["Amount"].v
for (_, ref), (ag, at, total) in batches.items():
    notify(ag["_user"], "Commission paid", f"BDT {total:,.2f} commission was paid (reference {ref}).", "কমিশন পরিশোধিত",
           f"৳{total:,.2f} কমিশন পরিশোধ করা হয়েছে (রেফারেন্স {ref})।", "success", "/agent/commissions", at)
    audit(at, "Commission.Paid", "Agent", ag["Id"], f"{ref} BDT {total:,.2f}", superadmin)

# ------------------------------------------------------------------------------------------------ policy documents
DOC_BY_TYPE = {1: ["Application form", "NID copy", "Medical report"], 2: ["Application form", "Medical report"], 3: ["Vehicle papers", "Application form"],
               4: ["Property papers", "Application form"], 5: ["Passport / visa"], 6: ["Trade licence", "Property papers"]}
for pol in POLICIES:
    if R.random() < 0.55:
        for dt_ in R.sample(DOC_BY_TYPE[pol["_plan"]["type"]], R.randint(1, len(DOC_BY_TYPE[pol["_plan"]["type"]]))):
            pdf = dt_ in ("Application form", "Medical report", "Property papers", "Trade licence")
            row("PolicyDocuments", PolicyId=pol["Id"], DocumentType=dt_, FileName=dt_.lower().replace(" / ", "-").replace(" ", "-") + (".pdf" if pdf else ".jpg"),
                FilePath="demo/document.pdf" if pdf else "demo/document.jpg", ContentType="application/pdf" if pdf else "image/jpeg",
                SizeBytes=fsize("demo/document.pdf" if pdf else "demo/document.jpg"), UploadedById=pol["CreatedByUserId"], UploadedAt=pol["AppliedAt"] + timedelta(minutes=R.randint(2, 40)))

# ------------------------------------------------------------------------------------------------ claims
CLAIMS = []
def verified_bank(c):
    return next((b for b in TABLES.get("BankAccounts", []) if b["CustomerId"] == c["Id"] and b["Status"] == "Verified" and not b["IsDeleted"]), None)

AMOUNTS = {"Death": (1.0, 1.0), "Terminal illness": (0.5, 0.5), "Permanent disability": (0.5, 1.0), "Maturity": (1.0, 1.0),
           "Hospitalization": (8000, 120000), "Surgery": (40000, 300000), "Outpatient": (2000, 9000), "Critical illness": (100000, 400000),
           "Maternity": (20000, 50000), "Accident damage": (15000, 250000), "Theft": (40000, 400000), "Fire": (50000, 800000),
           "Third-party liability": (20000, 200000), "Natural disaster": (20000, 300000), "Flood": (30000, 400000), "Storm": (15000, 150000),
           "Burglary": (20000, 200000), "Earthquake": (50000, 500000), "Medical emergency": (20000, 300000), "Trip cancellation": (15000, 80000),
           "Lost baggage": (5000, 30000), "Flight delay": (3000, 10000), "Passport loss": (5000, 15000), "Property damage": (50000, 1500000),
           "Business interruption": (100000, 800000), "Public liability": (50000, 600000), "Employee injury": (30000, 300000)}
DESC = {
 "Hospitalization": "Admitted to {h} for {d} days with {ill}. Bills for room, tests and medicine attached.",
 "Surgery": "Underwent {op} at {h}. Discharge summary and final bill attached.",
 "Outpatient": "Consultation and tests at {h} for {ill}. Prescriptions and receipts attached.",
 "Critical illness": "Diagnosed with {crit} at {h}. Medical reports attached.",
 "Maternity": "Delivery at {h}. Hospital bill and birth certificate attached.",
 "Accident damage": "Collision on {road}; front bumper, headlight and bonnet damaged. Workshop estimate and photos attached.",
 "Theft": "Stolen from the parking area on {road}. Police GD copy attached.",
 "Fire": "Fire from an electrical short circuit damaged the {room}. Fire service report and photos attached.",
 "Third-party liability": "Hit a rickshaw van on {road}; repair cost of the other party paid. Receipts attached.",
 "Natural disaster": "Vehicle damaged by flood water during heavy rain. Workshop estimate attached.",
 "Flood": "Flood water entered the ground floor and damaged furniture and appliances. Photos and list of items attached.",
 "Storm": "Tin roof and windows damaged in the storm. Repair estimate attached.",
 "Burglary": "Burglary while the family was away; TV, laptop and jewellery stolen. Police report attached.",
 "Earthquake": "Cracks in walls and staircase after the earthquake. Engineer's report attached.",
 "Medical emergency": "Hospitalised in {country} with {ill} during the trip. Hospital bills attached.",
 "Trip cancellation": "Trip cancelled because of a family emergency. Airline cancellation receipt attached.",
 "Lost baggage": "Checked baggage lost by the airline on arrival in {country}. Property irregularity report attached.",
 "Flight delay": "Flight to {country} delayed by 16 hours. Airline delay certificate attached.",
 "Passport loss": "Passport lost in {country}; emergency travel document issued by the embassy. Receipts attached.",
 "Death": "The policyholder passed away after a sudden cardiac arrest. Death certificate and hospital records attached.",
 "Terminal illness": "Diagnosed with a terminal illness; terminal illness advance requested. Medical board report attached.",
 "Permanent disability": "Permanent disability after a road accident. Medical board certificate attached.",
 "Property damage": "Fire in the neighbouring shop spread to our premises and damaged stock. Fire service report attached.",
 "Business interruption": "Shop closed for {d} weeks for repairs after flood damage. Sales records attached.",
 "Public liability": "A customer slipped on the wet floor and was injured; medical cost paid. Bills attached.",
 "Employee injury": "Worker injured while loading goods. Hospital bills attached."}
def describe(cat, pol):
    t = DESC.get(cat, "Loss reported under {cat}. Supporting documents attached.")
    return t.format(h=R.choice(HOSPITALS), d=R.randint(2, 6), ill=R.choice(["dengue fever", "typhoid", "pneumonia", "a kidney stone", "food poisoning", "high fever"]),
                    op=R.choice(["appendix surgery", "gall bladder surgery", "a knee operation", "a hernia operation", "cataract surgery"]),
                    crit=R.choice(["cancer", "a heart attack", "kidney failure", "a stroke"]), road=R.choice(["Airport Road", "Dhaka–Mawa Expressway", "Mirpur Road", "Dhaka–Chattogram Highway", "Pragati Sarani"]),
                    room=R.choice(["kitchen", "store room", "bedroom"]), country=pol["InsuredItem"] or "abroad", cat=cat)

CLAIM_DOCS = {1: ["Death certificate", "Medical report"], 2: ["Hospital bill", "Medical report", "Receipt"], 3: ["Police report", "Repair estimate", "Photos"],
              4: ["Photos", "Repair estimate", "Police report"], 5: ["Receipt", "Medical report", "Other"], 6: ["Photos", "Receipt", "Repair estimate"]}
cands = []
for pol in POLICIES:
    c = pol["_c"]; plan = pol["_plan"]
    if c["Id"] == 1 or pol["Status"] not in ("Active", "Expired", "Lapsed") or not pol["ActivatedAt"] or c["KycStatus"] != "Verified" or not verified_bank(c): continue
    lo = pol["StartDate"] + timedelta(days=plan["WaitingPeriodDays"] + 1); hi = min(NOW - timedelta(days=3), pol["EndDate"])
    if pol["Status"] == "Lapsed": hi = min(hi, pol["UpdatedAt"] - timedelta(days=35))
    if hi > lo: cands.append((pol, lo, hi))
R.shuffle(cands)
targets = ["Paid"] * 30 + ["Submitted"] * 12 + ["UnderReview"] * 10 + ["Recommended"] * 6 + ["Approved"] * 7 + ["Rejected"] * 9 + ["Withdrawn"] * 3
R.shuffle(targets)
RECENT = {"Submitted", "UnderReview", "Recommended", "Approved"}
life_claims = 0
for st in targets:
    pick = None
    for i_, (pol, lo, hi) in enumerate(cands):
        if pol["_plan"]["type"] == 1 and (life_claims >= 3 or st not in ("Paid", "Recommended", "Rejected")): continue
        if st in RECENT and hi < NOW - timedelta(days=25): continue
        if st not in RECENT and lo > NOW - timedelta(days=30): continue
        pick = cands.pop(i_); break
    if not pick: continue
    pol, lo, hi = pick; plan = pol["_plan"]; c = pol["_c"]
    if plan["type"] == 1: life_claims += 1
    cats = TYPES[plan["type"] - 1]["ClaimCategories"].split(",")
    if plan["type"] == 1: cats = ["Death", "Terminal illness", "Permanent disability"]
    if plan["Code"] != "HEALTH-FAMILY": cats = [x for x in cats if x != "Maternity"]
    cat = R.choice(cats)
    if st in RECENT: lo = max(lo, NOW - timedelta(days=25))
    else: hi = min(hi, NOW - timedelta(days=25))
    incident = datetime(*(rand_dt(lo, hi).timetuple()[:3]))
    submitted = min(office_time(incident + timedelta(days=R.randint(1, 10))), NOW - timedelta(hours=R.randint(2, 30)))
    cov = pol["CoverageAmount"].v
    a, b = AMOUNTS.get(cat, (10000, 100000))
    amount = cov * R.uniform(a, b) if b <= 1.0 else R.randrange(int(a), int(b) + 1, 500)
    amount = r2(min(amount, cov))
    if amount * plan["ClaimCoveragePercent"] / 100 - plan["Deductible"] < 1000:
        amount = r2(min(cov, (plan["Deductible"] + R.randrange(3000, 15000, 500)) * 100 / plan["ClaimCoveragePercent"]))
    payable = max(0.0, r2(amount * plan["ClaimCoveragePercent"] / 100 - plan["Deductible"]))
    bank = verified_bank(c)
    cid = len(CLAIMS) + 1
    cl = dict(Id=cid, ClaimNumber=code("CLM", cid, submitted), PolicyId=pol["Id"], CustomerId=c["Id"], Category=cat, IncidentDate=incident,
              ClaimAmount=D(amount), Description=describe(cat, pol), BankAccountId=bank["Id"], Status=st, AssignedOfficerId=None,
              CustomerVerified=False, PolicyVerified=False, DocumentsVerified=False, OfficerNotes=None, Recommendation=None, RecommendedAmount=None,
              ApprovedAmount=None, DecisionReason=None, DecidedById=None, DecidedByRole=None, SubmittedAt=submitted, ReviewStartedAt=None,
              RecommendedAt=None, DecidedAt=None, PaidAt=None, UpdatedAt=submitted)
    CLAIMS.append(cl)
    audit(submitted, "Claim.Submitted", "Claim", cid, f"{cl['ClaimNumber']} {cat} BDT {amount:,.2f}", c["_user"])
    notify(c["_user"], "Claim submitted", f"Your claim {cl['ClaimNumber']} was submitted. A claim officer will review it.", "দাবি জমা হয়েছে",
           f"আপনার দাবি {cl['ClaimNumber']} জমা হয়েছে। একজন ক্লেইম অফিসার এটি যাচাই করবেন।", "info", f"/app/claims/{cid}", submitted)
    for dt_ in R.sample(CLAIM_DOCS[plan["type"]], R.randint(1, len(CLAIM_DOCS[plan["type"]]))):
        pdf = dt_ in ("Hospital bill", "Medical report", "Police report", "Death certificate", "Repair estimate")
        row("ClaimDocuments", ClaimId=cid, DocumentType=dt_, FileName=dt_.lower().replace(" ", "-") + (".pdf" if pdf else ".jpg"),
            FilePath="demo/claim_document.pdf" if pdf else "demo/claim_photo.jpg", ContentType="application/pdf" if pdf else "image/jpeg",
            SizeBytes=fsize("demo/claim_document.pdf" if pdf else "demo/claim_photo.jpg"), UploadedById=c["UserId"], UploadedAt=submitted + timedelta(minutes=R.randint(1, 20)))
    if c["Id"] == 1: pass
    t = submitted
    def step(h1, h2):
        global t
        t = min(t + timedelta(hours=R.randint(h1, h2)), NOW - timedelta(minutes=R.randint(30, 600)))
        return t
    big = payable > 50000
    officer = R.choice([o for o in OFFICERS if (o["ApprovalLimit"].v < payable) == (st == "Recommended" or (big and R.random() < 0.7))] or OFFICERS)
    if st == "Submitted":
        if R.random() < 0.3:
            cl["AssignedOfficerId"] = officer["Id"]; audit(step(1, 20), "Claim.Assigned", "Claim", cid, officer["OfficerCode"], R.choice(ADMINS))
        continue
    cl["AssignedOfficerId"] = officer["Id"]
    cl["ReviewStartedAt"] = step(4, 60); audit(t, "Claim.ReviewStarted", "Claim", cid, None, officer["_user"])
    notify(c["_user"], "Claim under review", f"Claim {cl['ClaimNumber']} is being reviewed by {officer['FullName']}.", "দাবি যাচাই চলছে",
           f"দাবি {cl['ClaimNumber']} যাচাই করছেন {officer['FullName']}।", "info", f"/app/claims/{cid}", t)
    if st == "Withdrawn":
        cl["UpdatedAt"] = step(5, 48); audit(t, "Claim.Withdrawn", "Claim", cid, "Withdrawn by the customer", c["_user"]); continue
    if st == "UnderReview":
        cl.update(CustomerVerified=R.random() < 0.7, PolicyVerified=R.random() < 0.6, DocumentsVerified=False, UpdatedAt=t,
                  OfficerNotes=R.choice([None, "Waiting for the original hospital bill.", "Called the customer; documents being collected."]))
        continue
    cl.update(CustomerVerified=True, PolicyVerified=True, DocumentsVerified=True)
    reject = st == "Rejected"
    by_officer = payable <= officer["ApprovalLimit"].v and st != "Recommended"
    approve_amt = payable if R.random() < 0.75 else r2(payable * R.uniform(0.7, 0.95))
    notes = R.choice(["Documents checked with the hospital.", "Bills verified; amounts match the discharge summary.", "Site visit done; damage confirmed.",
                      "Police report confirmed with the police station.", "Documents verified."])
    reasons_rej = ["Treatment relates to a pre-existing condition excluded in the first year.", "The loss is excluded under the policy terms.",
                   "Documents could not be verified with the hospital.", "Incident not covered: driving without a valid licence."]
    if not by_officer:
        cl.update(Recommendation="Reject" if reject else "Approve", RecommendedAmount=None if reject else D(approve_amt), RecommendedAt=step(10, 96),
                  OfficerNotes=notes)
        audit(t, "Claim.Recommended", "Claim", cid, f"{cl['Recommendation']} BDT {approve_amt:,.2f}", officer["_user"])
        for adm in ADMINS[:2]:
            notify(adm, "Claim waiting for approval", f"{cl['ClaimNumber']} was recommended by {officer['FullName']}.", "দাবি অনুমোদনের অপেক্ষায়",
                   f"{cl['ClaimNumber']} সুপারিশ করেছেন {officer['FullName']}।", "info", f"/admin/claims/{cid}", t)
        if st == "Recommended": cl["UpdatedAt"] = t; continue
        decider, role = R.choice(ADMINS[:2]), "Admin"
    else:
        cl["OfficerNotes"] = notes; decider, role = officer["_user"], "ClaimOfficer"
    cl.update(DecidedAt=step(6, 72), DecidedById=decider["Id"], DecidedByRole=role, UpdatedAt=t)
    if reject:
        cl["DecisionReason"] = R.choice(reasons_rej)
        audit(t, "Claim.Rejected", "Claim", cid, cl["DecisionReason"], decider, role)
        notify(c["_user"], "Claim rejected", f"Claim {cl['ClaimNumber']} was rejected: {cl['DecisionReason']}", "দাবি বাতিল",
               f"দাবি {cl['ClaimNumber']} বাতিল হয়েছে: {cl['DecisionReason']}", "danger", f"/app/claims/{cid}", t)
        continue
    cl["ApprovedAmount"] = D(approve_amt)
    if approve_amt < payable: cl["DecisionReason"] = "Part of the bill is not covered (non-medical items / items outside the policy)."
    audit(t, "Claim.Approved", "Claim", cid, f"BDT {approve_amt:,.2f}", decider, role)
    notify(c["_user"], "Claim approved", f"Claim {cl['ClaimNumber']} was approved for BDT {approve_amt:,.2f}. Payment to your bank account is being processed.",
           "দাবি অনুমোদিত", f"দাবি {cl['ClaimNumber']} ৳{approve_amt:,.2f} অনুমোদিত হয়েছে। আপনার ব্যাংক অ্যাকাউন্টে পেমেন্ট প্রক্রিয়াধীন।",
           "success", f"/app/claims/{cid}", t)
    cp = row("ClaimPayments", ClaimId=cid, BankAccountId=bank["Id"], Amount=D(approve_amt), Status="Pending", Reference=None, FailureReason=None,
             CreatedAt=t, PaidAt=None, ProcessedById=None)
    if st == "Approved":
        if R.random() < 0.2:
            adm = R.choice(ADMINS); cp.update(Status="Failed", FailureReason="Bank returned the transfer: account number mismatch.", ProcessedById=adm["Id"])
            audit(step(10, 40), "ClaimPayment.Failed", "ClaimPayment", None, cp["FailureReason"], adm)
        continue
    adm = R.choice(ADMINS)
    cp.update(Status="Paid", PaidAt=step(20, 120), Reference=f"BEFTN-{t:%Y%m%d}-{R.randint(100000, 999999)}", ProcessedById=adm["Id"])
    cl.update(PaidAt=t, UpdatedAt=t)
    audit(t, "ClaimPayment.Paid", "ClaimPayment", None, f"{cl['ClaimNumber']} {cp['Reference']}", adm)
    notify(c["_user"], "Claim paid", f"BDT {approve_amt:,.2f} for claim {cl['ClaimNumber']} was sent to your bank account ({cp['Reference']}).",
           "দাবির টাকা পরিশোধিত", f"দাবি {cl['ClaimNumber']} এর ৳{approve_amt:,.2f} আপনার ব্যাংক অ্যাকাউন্টে পাঠানো হয়েছে ({cp['Reference']})।",
           "success", f"/app/claims/{cid}", t)

# customer 1's claim, exactly like the README describes
hb_bank = verified_bank(c1)
cid = len(CLAIMS) + 1; sub = NOW - timedelta(days=5)
CLAIMS.append(dict(Id=cid, ClaimNumber=code("CLM", cid, sub), PolicyId=p1["Id"], CustomerId=1, Category="Hospitalization",
                   IncidentDate=datetime(NOW.year, NOW.month, NOW.day) - timedelta(days=10), ClaimAmount=D(25000),
                   Description="Admitted to Square Hospital for 3 days with dengue fever. Bills for room, tests and medicine attached.",
                   BankAccountId=hb_bank["Id"], Status="Submitted", AssignedOfficerId=None, CustomerVerified=False, PolicyVerified=False,
                   DocumentsVerified=False, OfficerNotes=None, Recommendation=None, RecommendedAmount=None, ApprovedAmount=None, DecisionReason=None,
                   DecidedById=None, DecidedByRole=None, SubmittedAt=sub, ReviewStartedAt=None, RecommendedAt=None, DecidedAt=None, PaidAt=None, UpdatedAt=sub))
row("ClaimDocuments", ClaimId=cid, DocumentType="Hospital bill", FileName="square-hospital-bill.pdf", FilePath="demo/claim_document.pdf",
    ContentType="application/pdf", SizeBytes=fsize("demo/claim_document.pdf"), UploadedById=c1["UserId"], UploadedAt=sub + timedelta(minutes=5))

# ------------------------------------------------------------------------------------------------ complaints
COMPLAINTS = [
 ("Premium", "Premium paid but still shows pending", "I paid my premium by bKash but the app still shows it as pending. Please check."),
 ("Claim", "Claim taking too long", "My claim was submitted two weeks ago and is still under review. When will it be decided?"),
 ("Bank", "Bank account verification", "My bank account has been pending for several days. Please verify it."),
 ("Agent", "Agent not responding", "My agent is not answering calls about my renewal."),
 ("Technical", "Cannot download policy document", "The policy document PDF does not open on my phone."),
 ("Policy", "Wrong vehicle number on policy", "The registration number on my vehicle policy is wrong. Please correct it."),
 ("Verification", "Face verification keeps failing", "The camera check fails every time even in good light."),
 ("General", "Request for premium certificate", "I need a premium payment certificate for my tax return."),
 ("Premium", "Late fee charged wrongly", "I was charged a late fee although I paid on the due date."),
 ("Claim", "Approved amount is lower than my bill", "The approved claim amount is lower than my hospital bill. Please explain."),
 ("Policy", "Change of nominee", "I want to change my nominee from my brother to my wife."),
 ("Technical", "OTP / reset email not received", "I did not receive the password reset email."),
]
RESP = {"Premium": "We checked with the payment gateway; the payment is now recorded and your receipt is available.",
        "Claim": "Your claim has been reviewed. Please see the decision and the reason on the claim page.",
        "Bank": "Your bank account has been verified. Thank you for your patience.",
        "Agent": "We have spoken to the agent; he will contact you today about the renewal.",
        "Technical": "Please update the app/browser and try again. We have also emailed you the document.",
        "Policy": "The change has been made. Please check the policy details page.",
        "Verification": "Please try again in daylight facing the camera; an admin can also review your photo manually.",
        "General": "The certificate has been sent to your email address."}
cc = 0
for c in R.sample([c for c in CUSTOMERS if c["Status"] == "Active"], 38):
    cat, subj, msg = R.choice(COMPLAINTS); cc += 1
    at = rand_dt(max(c["CreatedAt"], NOW - timedelta(days=200)), NOW - timedelta(hours=3))
    st = R.choices(["Open", "InProgress", "Resolved", "Closed"], weights=[9, 7, 15, 7])[0]
    if at > NOW - timedelta(days=2): st = "Open"
    cp = row("Complaints", Id=cc, ComplaintNumber=code("CMP", cc, at), CustomerId=c["Id"], Category=cat, Subject=subj, Message=msg, Status=st,
             AdminResponse=None, RespondedById=None, RespondedAt=None, CreatedAt=at, UpdatedAt=at)
    audit(at, "Complaint.Created", "Complaint", cc, f"{cp['ComplaintNumber']} {subj}", c["_user"])
    for adm in ADMINS[:1]:
        notify(adm, "New complaint", f"{c['FullName']}: {subj} ({cp['ComplaintNumber']})", "নতুন অভিযোগ", f"{c['FullName']}: {subj}", "info", "/admin/complaints", at)
    if st != "Open":
        adm = R.choice(ADMINS); rt = min(at + timedelta(hours=R.randint(3, 96)), NOW - timedelta(hours=1))
        cp.update(AdminResponse=RESP[cat] if st != "InProgress" else "We are looking into this and will update you soon.",
                  RespondedById=adm["Id"], RespondedAt=rt, UpdatedAt=rt)
        audit(rt, "Complaint.Responded", "Complaint", cc, st, adm)
        notify(c["_user"], "Complaint updated", f"Your complaint {cp['ComplaintNumber']} has a response.", "অভিযোগের উত্তর",
               f"আপনার অভিযোগ {cp['ComplaintNumber']} এর উত্তর দেওয়া হয়েছে।", "info", "/app/support", rt)

# ------------------------------------------------------------------------------------------------ sign-in history
PORTAL = {"Customer": "customer", "Agent": "agent", "ClaimOfficer": "officer", "Admin": "admin", "SuperAdmin": "admin"}
for u in USERS:
    if not u["IsActive"] and R.random() < 0.5: continue
    n = R.randint(1, 7)
    if u["Email"] in ("admin@smartpension.local", "agent@smartpension.local", "officer@smartpension.local", "customer@smartpension.local"): n = 8
    lo = max(u["CreatedAt"], NOW - timedelta(days=60))
    times = sorted(rand_dt(lo, NOW - timedelta(minutes=30)) for _ in range(n))
    ua = R.choice(UAS); addr = ip()
    for t_ in times:
        if R.random() < 0.08:
            AUDIT.append(dict(UserId=u["Id"], UserEmail=u["Email"], UserRole=None, Action="Auth.LoginFailed", EntityType="User", EntityId=u["Id"],
                              Details=PORTAL[u["_role"]], IpAddress=addr, UserAgent=ua, CreatedAt=t_ - timedelta(minutes=1)))
        AUDIT.append(dict(UserId=u["Id"], UserEmail=u["Email"], UserRole=u["_role"], Action="Auth.Login", EntityType="User", EntityId=u["Id"],
                          Details=PORTAL[u["_role"]], IpAddress=addr, UserAgent=ua, CreatedAt=t_))
    if times and u["IsActive"]: u["LastLoginAt"] = times[-1]
    for r_ in TABLES["AspNetUsers"]:
        if r_["Id"] == u["Id"]: r_["LastLoginAt"] = u["LastLoginAt"] if u["IsActive"] else (times[-1] if times else None)

# a locked-out customer, to try "Unlock" in the admin portal
lk = CUSTOMERS[R.randint(20, 170)]
if lk["Status"] == "Active":
    for r_ in TABLES["AspNetUsers"]:
        if r_["Id"] == lk["UserId"]: r_.update(LockoutEnd=NOW + timedelta(days=3650), AccessFailedCount=0)
    audit(NOW - timedelta(hours=5), "Auth.LockedOut", "User", lk["UserId"], None, lk["_user"])
    LOCKED = lk["_user"]["Email"]
else: LOCKED = None

# ------------------------------------------------------------------------------------------------ registry mode
# Customers now come from the pensioner registry: an account is opened on the first sign-in (Pension ID + Account ID +
# date of birth + OTP). The generated sample customers and everything that belongs to them are therefore left out.
KEEP_SAMPLE_CUSTOMERS = False
STAFF_ACTIONS = {"AdminUser.Created", "Agent.Created", "Agent.Updated", "ClaimOfficer.Created"}
if not KEEP_SAMPLE_CUSTOMERS:
    staff_ids = {u["Id"] for u in USERS if u["_role"] != "Customer"}
    USERS[:] = [u for u in USERS if u["Id"] in staff_ids]
    TABLES["AspNetUsers"] = [r_ for r_ in TABLES["AspNetUsers"] if r_["Id"] in staff_ids]
    TABLES["AspNetUserRoles"] = [r_ for r_ in TABLES["AspNetUserRoles"] if r_["UserId"] in staff_ids]
    for t_name in ["Customers", "BankAccounts", "BankVerifications", "Nominees", "PolicyDocuments", "ClaimDocuments", "ClaimPayments",
                   "Complaints", "FaceVerifications"]:
        TABLES[t_name] = []
    POLICIES.clear(); PREMIUMS.clear(); COMMISSIONS.clear(); CLAIMS.clear(); NOTIF.clear()
    AUDIT[:] = [a_ for a_ in AUDIT if a_["UserId"] in staff_ids and (a_["Action"].startswith("Auth.") or a_["Action"] in STAFF_ACTIONS)]
    LOCKED = None

# pensioner registry (database/DEMO_pensioner_registry_200.csv)
REG_CSV = os.path.join(OUT, "database", "DEMO_pensioner_registry_200.csv")
IMPORTED_AT = datetime(2026, 11, 1, 4, 30, 0)
with open(REG_CSV, encoding="utf-8-sig") as f_:
    for i, rec in enumerate(csv.DictReader(f_), 1):
        g = lambda k: (rec.get(k) or "").strip()
        row("PensionRecords", Id=i, PensionId=g("PensionId").upper(), FullName=g("FullName"), FullNameBn=g("FullNameBn") or None,
            NidNumber=g("NidNumber"), DateOfBirth=datetime.strptime(g("DateOfBirth"), "%Y-%m-%d"), Gender=g("Gender"),
            PensionType=g("PensionType"), FormerOrganization=g("FormerOrganization"), Designation=g("Designation"),
            EmployeeId=g("EmployeeId") or None, RetirementDate=datetime.strptime(g("RetirementDate"), "%Y-%m-%d"),
            LastBasicSalary=D(g("LastBasicSalary") or 0), MonthlyPensionAmount=D(g("MonthlyPensionAmount")), Phone=g("Phone") or None,
            IsActive=True, ClaimedByCustomerId=None, ClaimedAt=None, ImportBatch="20261101043000", CreatedAt=IMPORTED_AT, UpdatedAt=IMPORTED_AT)
AUDIT.append(dict(UserId=superadmin["Id"], UserEmail=superadmin["Email"], UserRole="SuperAdmin", Action="Registry.Imported",
                  EntityType="PensionRecord", EntityId="20261101043000",
                  Details=f"DEMO_pensioner_registry_200.csv: {len(TABLES['PensionRecords'])} created, 0 updated, 0 unchanged, 0 with errors",
                  IpAddress=ip(), UserAgent=ADMIN_UA, CreatedAt=IMPORTED_AT))

# ------------------------------------------------------------------------------------------------ final tables
def strip(d): return {k: v for k, v in d.items() if not k.startswith("_")}
TABLES["Policies"] = [strip(p) for p in POLICIES]
TABLES["PremiumPayments"] = [strip(p) for p in PREMIUMS]
COMMISSIONS.sort(key=lambda x: x["CreatedAt"])
TABLES["Commissions"] = [dict(Id=i + 1, **strip(c_)) for i, c_ in enumerate(COMMISSIONS)]
TABLES["Claims"] = CLAIMS
NOTIF.sort(key=lambda x: x["CreatedAt"])
TABLES["Notifications"] = [dict(Id=i + 1, **n_) for i, n_ in enumerate(NOTIF) if n_["CreatedAt"] <= NOW]
AUDIT.sort(key=lambda x: x["CreatedAt"])
TABLES["AuditLogs"] = [dict(Id=i + 1, **a_) for i, a_ in enumerate(AUDIT) if a_["CreatedAt"] <= NOW]
for t_name in ["AspNetUsers", "Customers", "Agents", "ClaimOfficers"]:
    for r_ in TABLES[t_name]:
        for k in [k for k in r_ if k.startswith("_")]: del r_[k]
for t_name in ["BankVerifications", "Nominees", "PolicyDocuments", "ClaimDocuments", "ClaimPayments", "FaceVerifications"]:
    TABLES[t_name] = [dict(Id=i + 1, **{k: v for k, v in r_.items() if k != "Id"}) for i, r_ in enumerate(sorted(TABLES.get(t_name, []), key=lambda r_: r_.get("CreatedAt") or r_.get("UploadedAt") or r_.get("SubmittedAt")))]
for r_ in TABLES["AspNetUsers"]:
    for k in [k for k in r_ if k.startswith("_")]: del r_[k]

# future timestamps are a bug
for tn, rows_ in TABLES.items():
    for r_ in rows_:
        for k, v in r_.items():
            if isinstance(v, datetime) and v > NOW and k not in ("DueDate", "EndDate", "StartDate", "LockoutEnd", "ReminderSentAt"):
                raise SystemExit(f"future value {tn}.{k} = {v}")

# ------------------------------------------------------------------------------------------------ SQL output
DDL = r"""
CREATE TABLE `AspNetRoles` (
  `Id` varchar(255) NOT NULL,
  `Name` varchar(256) NULL,
  `NormalizedName` varchar(256) NULL,
  `ConcurrencyStamp` longtext NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `RoleNameIndex` (`NormalizedName`)
);

CREATE TABLE `AspNetUsers` (
  `Id` varchar(255) NOT NULL,
  `FullName` varchar(150) NOT NULL,
  `PreferredLanguage` varchar(5) NOT NULL,
  `IsActive` tinyint(1) NOT NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `LastLoginAt` datetime(6) NULL,
  `UserName` varchar(256) NULL,
  `NormalizedUserName` varchar(256) NULL,
  `Email` varchar(256) NULL,
  `NormalizedEmail` varchar(256) NULL,
  `EmailConfirmed` tinyint(1) NOT NULL,
  `PasswordHash` longtext NULL,
  `SecurityStamp` longtext NULL,
  `ConcurrencyStamp` longtext NULL,
  `PhoneNumber` longtext NULL,
  `PhoneNumberConfirmed` tinyint(1) NOT NULL,
  `TwoFactorEnabled` tinyint(1) NOT NULL,
  `LockoutEnd` datetime(6) NULL,
  `LockoutEnabled` tinyint(1) NOT NULL,
  `AccessFailedCount` int NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UserNameIndex` (`NormalizedUserName`),
  KEY `EmailIndex` (`NormalizedEmail`)
);

CREATE TABLE `AspNetRoleClaims` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `RoleId` varchar(255) NOT NULL,
  `ClaimType` longtext NULL,
  `ClaimValue` longtext NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_AspNetRoleClaims_RoleId` (`RoleId`),
  CONSTRAINT `FK_AspNetRoleClaims_AspNetRoles_RoleId` FOREIGN KEY (`RoleId`) REFERENCES `AspNetRoles` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `AspNetUserClaims` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `UserId` varchar(255) NOT NULL,
  `ClaimType` longtext NULL,
  `ClaimValue` longtext NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_AspNetUserClaims_UserId` (`UserId`),
  CONSTRAINT `FK_AspNetUserClaims_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `AspNetUserLogins` (
  `LoginProvider` varchar(255) NOT NULL,
  `ProviderKey` varchar(255) NOT NULL,
  `ProviderDisplayName` longtext NULL,
  `UserId` varchar(255) NOT NULL,
  PRIMARY KEY (`LoginProvider`, `ProviderKey`),
  KEY `IX_AspNetUserLogins_UserId` (`UserId`),
  CONSTRAINT `FK_AspNetUserLogins_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `AspNetUserRoles` (
  `UserId` varchar(255) NOT NULL,
  `RoleId` varchar(255) NOT NULL,
  PRIMARY KEY (`UserId`, `RoleId`),
  KEY `IX_AspNetUserRoles_RoleId` (`RoleId`),
  CONSTRAINT `FK_AspNetUserRoles_AspNetRoles_RoleId` FOREIGN KEY (`RoleId`) REFERENCES `AspNetRoles` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_AspNetUserRoles_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `AspNetUserTokens` (
  `UserId` varchar(255) NOT NULL,
  `LoginProvider` varchar(255) NOT NULL,
  `Name` varchar(255) NOT NULL,
  `Value` longtext NULL,
  PRIMARY KEY (`UserId`, `LoginProvider`, `Name`),
  CONSTRAINT `FK_AspNetUserTokens_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `Agents` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `UserId` varchar(255) NOT NULL,
  `AgentCode` varchar(30) NULL,
  `FullName` varchar(150) NOT NULL,
  `Phone` varchar(20) NOT NULL,
  `Region` varchar(100) NOT NULL,
  `LicenseNumber` varchar(50) NULL,
  `CommissionRatePercent` decimal(5,2) NOT NULL,
  `Status` varchar(30) NOT NULL,
  `JoinedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_Agents_AgentCode` (`AgentCode`),
  UNIQUE KEY `IX_Agents_UserId` (`UserId`),
  CONSTRAINT `FK_Agents_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `ClaimOfficers` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `UserId` varchar(255) NOT NULL,
  `OfficerCode` varchar(30) NULL,
  `FullName` varchar(150) NOT NULL,
  `Phone` varchar(20) NOT NULL,
  `Department` varchar(100) NOT NULL,
  `ApprovalLimit` decimal(18,2) NOT NULL,
  `Status` varchar(30) NOT NULL,
  `JoinedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_ClaimOfficers_OfficerCode` (`OfficerCode`),
  UNIQUE KEY `IX_ClaimOfficers_UserId` (`UserId`),
  CONSTRAINT `FK_ClaimOfficers_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `Customers` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `UserId` varchar(255) NOT NULL,
  `CustomerCode` varchar(30) NULL,
  `FullName` varchar(150) NOT NULL,
  `FullNameBn` varchar(150) NULL,
  `NidNumber` varchar(17) NOT NULL,
  `DateOfBirth` datetime(6) NOT NULL,
  `Gender` varchar(30) NOT NULL,
  `Phone` varchar(20) NOT NULL,
  `Address` varchar(300) NOT NULL,
  `Occupation` varchar(100) NOT NULL,
  `MonthlyIncome` decimal(18,2) NULL,
  `Status` varchar(30) NOT NULL,
  `StatusReason` varchar(500) NULL,
  `KycStatus` varchar(30) NOT NULL,
  `KycNote` varchar(500) NULL,
  `KycSubmittedAt` datetime(6) NULL,
  `KycReviewedAt` datetime(6) NULL,
  `KycReviewedById` varchar(255) NULL,
  `NidFrontPath` varchar(300) NULL,
  `NidFrontContentType` varchar(50) NULL,
  `NidBackPath` varchar(300) NULL,
  `NidBackContentType` varchar(50) NULL,
  `FaceDescriptor` varchar(4000) NULL,
  `FaceEnrolledAt` datetime(6) NULL,
  `FacePhotoPath` varchar(300) NULL,
  `AgentId` int NULL,
  `PensionId` varchar(30) NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `UpdatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_Customers_CustomerCode` (`CustomerCode`),
  UNIQUE KEY `IX_Customers_NidNumber` (`NidNumber`),
  UNIQUE KEY `IX_Customers_UserId` (`UserId`),
  KEY `IX_Customers_AgentId` (`AgentId`),
  KEY `IX_Customers_KycStatus` (`KycStatus`),
  KEY `IX_Customers_PensionId` (`PensionId`),
  KEY `IX_Customers_Phone` (`Phone`),
  KEY `IX_Customers_Status` (`Status`),
  CONSTRAINT `FK_Customers_Agents_AgentId` FOREIGN KEY (`AgentId`) REFERENCES `Agents` (`Id`) ON DELETE SET NULL,
  CONSTRAINT `FK_Customers_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `InsuranceTypes` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `Code` varchar(20) NOT NULL,
  `Name` varchar(100) NOT NULL,
  `NameBn` varchar(100) NULL,
  `Description` varchar(1000) NOT NULL,
  `DescriptionBn` varchar(1000) NULL,
  `Icon` varchar(40) NOT NULL,
  `InsuredItemLabel` varchar(100) NULL,
  `ClaimCategories` varchar(300) NOT NULL,
  `IsActive` tinyint(1) NOT NULL,
  `SortOrder` int NOT NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `UpdatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_InsuranceTypes_Code` (`Code`)
);

CREATE TABLE `InsurancePlans` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `InsuranceTypeId` int NOT NULL,
  `Code` varchar(30) NOT NULL,
  `Name` varchar(120) NOT NULL,
  `NameBn` varchar(120) NULL,
  `Description` varchar(1000) NOT NULL,
  `CoverageDetails` varchar(2000) NOT NULL,
  `Exclusions` varchar(2000) NOT NULL,
  `Terms` varchar(3000) NOT NULL,
  `Eligibility` varchar(1000) NOT NULL,
  `MinCoverage` decimal(18,2) NOT NULL,
  `MaxCoverage` decimal(18,2) NOT NULL,
  `BaseRatePercent` decimal(7,3) NOT NULL,
  `MinAnnualPremium` decimal(18,2) NOT NULL,
  `DurationMonths` int NOT NULL,
  `MinAge` int NOT NULL,
  `MaxAge` int NOT NULL,
  `AgeRated` tinyint(1) NOT NULL,
  `WaitingPeriodDays` int NOT NULL,
  `GracePeriodDays` int NOT NULL,
  `LateFeePercent` decimal(5,2) NOT NULL,
  `Deductible` decimal(18,2) NOT NULL,
  `ClaimCoveragePercent` decimal(5,2) NOT NULL,
  `AllowedFrequencies` varchar(40) NOT NULL,
  `RequiresNominee` tinyint(1) NOT NULL,
  `IsActive` tinyint(1) NOT NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `UpdatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_InsurancePlans_Code` (`Code`),
  KEY `IX_InsurancePlans_InsuranceTypeId` (`InsuranceTypeId`),
  CONSTRAINT `FK_InsurancePlans_InsuranceTypes_InsuranceTypeId` FOREIGN KEY (`InsuranceTypeId`) REFERENCES `InsuranceTypes` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `Policies` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `PolicyNumber` varchar(40) NULL,
  `CustomerId` int NOT NULL,
  `InsurancePlanId` int NOT NULL,
  `AgentId` int NULL,
  `CoverageAmount` decimal(18,2) NOT NULL,
  `PaymentFrequency` varchar(30) NOT NULL,
  `AnnualPremium` decimal(18,2) NOT NULL,
  `InstallmentAmount` decimal(18,2) NOT NULL,
  `DiscountPercent` decimal(5,2) NOT NULL,
  `DurationMonths` int NOT NULL,
  `InsuredItem` varchar(200) NULL,
  `ApplicationNote` varchar(1000) NULL,
  `Status` varchar(30) NOT NULL,
  `StatusReason` varchar(500) NULL,
  `AppliedAt` datetime(6) NOT NULL,
  `ReviewedAt` datetime(6) NULL,
  `ReviewedById` varchar(255) NULL,
  `StartDate` datetime(6) NULL,
  `EndDate` datetime(6) NULL,
  `ActivatedAt` datetime(6) NULL,
  `CancelledAt` datetime(6) NULL,
  `ExpiryReminderSentAt` datetime(6) NULL,
  `RenewedFromPolicyId` int NULL,
  `IsRenewed` tinyint(1) NOT NULL,
  `CreatedByUserId` varchar(255) NULL,
  `UpdatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_Policies_PolicyNumber` (`PolicyNumber`),
  KEY `IX_Policies_AgentId` (`AgentId`),
  KEY `IX_Policies_CustomerId` (`CustomerId`),
  KEY `IX_Policies_EndDate` (`EndDate`),
  KEY `IX_Policies_InsurancePlanId` (`InsurancePlanId`),
  KEY `IX_Policies_Status` (`Status`),
  CONSTRAINT `FK_Policies_Agents_AgentId` FOREIGN KEY (`AgentId`) REFERENCES `Agents` (`Id`) ON DELETE SET NULL,
  CONSTRAINT `FK_Policies_Customers_CustomerId` FOREIGN KEY (`CustomerId`) REFERENCES `Customers` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_Policies_InsurancePlans_InsurancePlanId` FOREIGN KEY (`InsurancePlanId`) REFERENCES `InsurancePlans` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `PolicyDocuments` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `PolicyId` int NOT NULL,
  `DocumentType` varchar(60) NOT NULL,
  `FileName` varchar(200) NOT NULL,
  `FilePath` varchar(300) NOT NULL,
  `ContentType` varchar(80) NOT NULL,
  `SizeBytes` bigint NOT NULL,
  `UploadedById` varchar(255) NULL,
  `UploadedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_PolicyDocuments_PolicyId` (`PolicyId`),
  CONSTRAINT `FK_PolicyDocuments_Policies_PolicyId` FOREIGN KEY (`PolicyId`) REFERENCES `Policies` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `PremiumPayments` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `PolicyId` int NOT NULL,
  `InstallmentNumber` int NOT NULL,
  `DueDate` datetime(6) NOT NULL,
  `Amount` decimal(18,2) NOT NULL,
  `LateFee` decimal(18,2) NOT NULL,
  `AmountPaid` decimal(18,2) NOT NULL,
  `Status` varchar(30) NOT NULL,
  `InvoiceNumber` varchar(30) NULL,
  `ReceiptNumber` varchar(30) NULL,
  `Method` varchar(30) NULL,
  `TransactionId` varchar(60) NULL,
  `PaidAt` datetime(6) NULL,
  `RecordedById` varchar(255) NULL,
  `Note` varchar(300) NULL,
  `ReminderSentAt` datetime(6) NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `UpdatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_PremiumPayments_InvoiceNumber` (`InvoiceNumber`),
  UNIQUE KEY `IX_PremiumPayments_PolicyId_InstallmentNumber` (`PolicyId`, `InstallmentNumber`),
  UNIQUE KEY `IX_PremiumPayments_ReceiptNumber` (`ReceiptNumber`),
  KEY `IX_PremiumPayments_PaidAt` (`PaidAt`),
  KEY `IX_PremiumPayments_Status_DueDate` (`Status`, `DueDate`),
  CONSTRAINT `FK_PremiumPayments_Policies_PolicyId` FOREIGN KEY (`PolicyId`) REFERENCES `Policies` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `BankAccounts` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `CustomerId` int NOT NULL,
  `BankName` varchar(120) NOT NULL,
  `BranchName` varchar(120) NOT NULL,
  `AccountHolderName` varchar(150) NOT NULL,
  `AccountNumber` varchar(30) NOT NULL,
  `RoutingNumber` varchar(20) NULL,
  `IsPrimary` tinyint(1) NOT NULL,
  `Status` varchar(30) NOT NULL,
  `RejectionReason` varchar(500) NULL,
  `VerifiedAt` datetime(6) NULL,
  `VerifiedById` varchar(255) NULL,
  `IsDeleted` tinyint(1) NOT NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `UpdatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_BankAccounts_CustomerId` (`CustomerId`),
  KEY `IX_BankAccounts_Status` (`Status`),
  CONSTRAINT `FK_BankAccounts_Customers_CustomerId` FOREIGN KEY (`CustomerId`) REFERENCES `Customers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `BankVerifications` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `BankAccountId` int NOT NULL,
  `Action` varchar(30) NOT NULL,
  `StatusAfter` varchar(30) NOT NULL,
  `Note` varchar(500) NULL,
  `ActorId` varchar(255) NULL,
  `ActorName` varchar(150) NULL,
  `CreatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_BankVerifications_BankAccountId` (`BankAccountId`),
  CONSTRAINT `FK_BankVerifications_BankAccounts_BankAccountId` FOREIGN KEY (`BankAccountId`) REFERENCES `BankAccounts` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `Claims` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `ClaimNumber` varchar(30) NULL,
  `PolicyId` int NOT NULL,
  `CustomerId` int NOT NULL,
  `Category` varchar(60) NOT NULL,
  `IncidentDate` datetime(6) NOT NULL,
  `ClaimAmount` decimal(18,2) NOT NULL,
  `Description` varchar(2000) NOT NULL,
  `BankAccountId` int NULL,
  `Status` varchar(30) NOT NULL,
  `AssignedOfficerId` int NULL,
  `CustomerVerified` tinyint(1) NOT NULL,
  `PolicyVerified` tinyint(1) NOT NULL,
  `DocumentsVerified` tinyint(1) NOT NULL,
  `OfficerNotes` varchar(2000) NULL,
  `Recommendation` varchar(30) NULL,
  `RecommendedAmount` decimal(18,2) NULL,
  `ApprovedAmount` decimal(18,2) NULL,
  `DecisionReason` varchar(1000) NULL,
  `DecidedById` varchar(255) NULL,
  `DecidedByRole` varchar(30) NULL,
  `SubmittedAt` datetime(6) NOT NULL,
  `ReviewStartedAt` datetime(6) NULL,
  `RecommendedAt` datetime(6) NULL,
  `DecidedAt` datetime(6) NULL,
  `PaidAt` datetime(6) NULL,
  `UpdatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_Claims_ClaimNumber` (`ClaimNumber`),
  KEY `IX_Claims_AssignedOfficerId` (`AssignedOfficerId`),
  KEY `IX_Claims_BankAccountId` (`BankAccountId`),
  KEY `IX_Claims_CustomerId` (`CustomerId`),
  KEY `IX_Claims_PolicyId` (`PolicyId`),
  KEY `IX_Claims_Status` (`Status`),
  CONSTRAINT `FK_Claims_BankAccounts_BankAccountId` FOREIGN KEY (`BankAccountId`) REFERENCES `BankAccounts` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `FK_Claims_ClaimOfficers_AssignedOfficerId` FOREIGN KEY (`AssignedOfficerId`) REFERENCES `ClaimOfficers` (`Id`) ON DELETE SET NULL,
  CONSTRAINT `FK_Claims_Customers_CustomerId` FOREIGN KEY (`CustomerId`) REFERENCES `Customers` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_Claims_Policies_PolicyId` FOREIGN KEY (`PolicyId`) REFERENCES `Policies` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `ClaimDocuments` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `ClaimId` int NOT NULL,
  `DocumentType` varchar(60) NOT NULL,
  `FileName` varchar(200) NOT NULL,
  `FilePath` varchar(300) NOT NULL,
  `ContentType` varchar(80) NOT NULL,
  `SizeBytes` bigint NOT NULL,
  `UploadedById` varchar(255) NULL,
  `UploadedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_ClaimDocuments_ClaimId` (`ClaimId`),
  CONSTRAINT `FK_ClaimDocuments_Claims_ClaimId` FOREIGN KEY (`ClaimId`) REFERENCES `Claims` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `ClaimPayments` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `ClaimId` int NOT NULL,
  `BankAccountId` int NOT NULL,
  `Amount` decimal(18,2) NOT NULL,
  `Status` varchar(30) NOT NULL,
  `Reference` varchar(60) NULL,
  `FailureReason` varchar(500) NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `PaidAt` datetime(6) NULL,
  `ProcessedById` varchar(255) NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_ClaimPayments_ClaimId` (`ClaimId`),
  KEY `IX_ClaimPayments_BankAccountId` (`BankAccountId`),
  KEY `IX_ClaimPayments_Status` (`Status`),
  CONSTRAINT `FK_ClaimPayments_BankAccounts_BankAccountId` FOREIGN KEY (`BankAccountId`) REFERENCES `BankAccounts` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `FK_ClaimPayments_Claims_ClaimId` FOREIGN KEY (`ClaimId`) REFERENCES `Claims` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `Nominees` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `CustomerId` int NOT NULL,
  `FullName` varchar(150) NOT NULL,
  `Relationship` varchar(50) NOT NULL,
  `NidNumber` varchar(17) NULL,
  `Phone` varchar(20) NULL,
  `DateOfBirth` datetime(6) NULL,
  `SharePercentage` decimal(5,2) NOT NULL,
  `DocumentPath` varchar(300) NULL,
  `DocumentContentType` varchar(80) NULL,
  `DocumentName` varchar(200) NULL,
  `Status` varchar(30) NOT NULL,
  `ReviewNote` varchar(500) NULL,
  `ReviewedAt` datetime(6) NULL,
  `ReviewedById` varchar(255) NULL,
  `IsDeleted` tinyint(1) NOT NULL,
  `DeletedAt` datetime(6) NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `UpdatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_Nominees_CustomerId` (`CustomerId`),
  KEY `IX_Nominees_Status` (`Status`),
  CONSTRAINT `FK_Nominees_Customers_CustomerId` FOREIGN KEY (`CustomerId`) REFERENCES `Customers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `Notifications` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `UserId` varchar(255) NOT NULL,
  `Title` varchar(150) NOT NULL,
  `Message` varchar(500) NOT NULL,
  `TitleBn` varchar(150) NULL,
  `MessageBn` varchar(500) NULL,
  `Type` varchar(30) NOT NULL,
  `Link` varchar(200) NULL,
  `IsRead` tinyint(1) NOT NULL,
  `CreatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_Notifications_UserId_IsRead` (`UserId`, `IsRead`)
);

CREATE TABLE `Complaints` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `ComplaintNumber` varchar(30) NULL,
  `CustomerId` int NOT NULL,
  `Category` varchar(50) NOT NULL,
  `Subject` varchar(150) NOT NULL,
  `Message` varchar(2000) NOT NULL,
  `Status` varchar(30) NOT NULL,
  `AdminResponse` varchar(2000) NULL,
  `RespondedById` varchar(255) NULL,
  `RespondedAt` datetime(6) NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `UpdatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_Complaints_ComplaintNumber` (`ComplaintNumber`),
  KEY `IX_Complaints_CustomerId` (`CustomerId`),
  CONSTRAINT `FK_Complaints_Customers_CustomerId` FOREIGN KEY (`CustomerId`) REFERENCES `Customers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `Commissions` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `AgentId` int NOT NULL,
  `PolicyId` int NOT NULL,
  `PremiumPaymentId` int NULL,
  `PremiumAmount` decimal(18,2) NOT NULL,
  `RatePercent` decimal(5,2) NOT NULL,
  `Amount` decimal(18,2) NOT NULL,
  `Status` varchar(30) NOT NULL,
  `PayoutReference` varchar(60) NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `PaidAt` datetime(6) NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_Commissions_AgentId` (`AgentId`),
  KEY `IX_Commissions_PolicyId` (`PolicyId`),
  KEY `IX_Commissions_PremiumPaymentId` (`PremiumPaymentId`),
  KEY `IX_Commissions_Status` (`Status`),
  CONSTRAINT `FK_Commissions_Agents_AgentId` FOREIGN KEY (`AgentId`) REFERENCES `Agents` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_Commissions_Policies_PolicyId` FOREIGN KEY (`PolicyId`) REFERENCES `Policies` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_Commissions_PremiumPayments_PremiumPaymentId` FOREIGN KEY (`PremiumPaymentId`) REFERENCES `PremiumPayments` (`Id`) ON DELETE SET NULL
);

CREATE TABLE `FaceVerifications` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `CustomerId` int NOT NULL,
  `Purpose` varchar(30) NOT NULL,
  `PhotoPath` varchar(300) NOT NULL,
  `PhotoContentType` varchar(50) NOT NULL,
  `Status` varchar(30) NOT NULL,
  `Method` varchar(30) NOT NULL,
  `MatchDistance` double NULL,
  `LivenessPassed` tinyint(1) NULL,
  `LivenessChallenge` varchar(100) NULL,
  `RejectionReason` varchar(500) NULL,
  `SubmittedAt` datetime(6) NOT NULL,
  `ReviewedAt` datetime(6) NULL,
  `ReviewedById` varchar(255) NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_FaceVerifications_CustomerId` (`CustomerId`),
  KEY `IX_FaceVerifications_Status` (`Status`),
  CONSTRAINT `FK_FaceVerifications_Customers_CustomerId` FOREIGN KEY (`CustomerId`) REFERENCES `Customers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `AuditLogs` (
  `Id` bigint NOT NULL AUTO_INCREMENT,
  `UserId` varchar(255) NULL,
  `UserEmail` varchar(256) NULL,
  `UserRole` varchar(30) NULL,
  `Action` varchar(100) NOT NULL,
  `EntityType` varchar(60) NOT NULL,
  `EntityId` varchar(60) NULL,
  `Details` varchar(1000) NULL,
  `IpAddress` varchar(64) NULL,
  `UserAgent` varchar(300) NULL,
  `CreatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_AuditLogs_Action` (`Action`),
  KEY `IX_AuditLogs_CreatedAt` (`CreatedAt`),
  KEY `IX_AuditLogs_UserId` (`UserId`)
);

CREATE TABLE `PensionRecords` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `PensionId` varchar(30) NOT NULL,
  `FullName` varchar(150) NOT NULL,
  `FullNameBn` varchar(150) NULL,
  `NidNumber` varchar(17) NOT NULL,
  `DateOfBirth` datetime(6) NOT NULL,
  `Gender` varchar(30) NOT NULL,
  `PensionType` varchar(30) NOT NULL,
  `FormerOrganization` varchar(150) NOT NULL,
  `Designation` varchar(100) NOT NULL,
  `EmployeeId` varchar(50) NULL,
  `RetirementDate` datetime(6) NOT NULL,
  `LastBasicSalary` decimal(18,2) NOT NULL,
  `MonthlyPensionAmount` decimal(18,2) NOT NULL,
  `Phone` varchar(20) NULL,
  `IsActive` tinyint(1) NOT NULL,
  `ClaimedByCustomerId` int NULL,
  `ClaimedAt` datetime(6) NULL,
  `ImportBatch` varchar(60) NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `UpdatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_PensionRecords_NidNumber` (`NidNumber`),
  UNIQUE KEY `IX_PensionRecords_PensionId` (`PensionId`),
  KEY `IX_PensionRecords_ClaimedByCustomerId` (`ClaimedByCustomerId`)
);

CREATE TABLE `PensionWithdrawals` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `WithdrawalNumber` varchar(30) NULL,
  `CustomerId` int NOT NULL,
  `BankAccountId` int NOT NULL,
  `Amount` decimal(18,2) NOT NULL,
  `Note` varchar(300) NULL,
  `Status` varchar(30) NOT NULL,
  `RejectionReason` varchar(500) NULL,
  `RequestedAt` datetime(6) NOT NULL,
  `ReviewedAt` datetime(6) NULL,
  `ReviewedById` varchar(255) NULL,
  `PaidAt` datetime(6) NULL,
  `Reference` varchar(60) NULL,
  `PaidById` varchar(255) NULL,
  `CancelledAt` datetime(6) NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_PensionWithdrawals_WithdrawalNumber` (`WithdrawalNumber`),
  KEY `IX_PensionWithdrawals_BankAccountId` (`BankAccountId`),
  KEY `IX_PensionWithdrawals_CustomerId_RequestedAt` (`CustomerId`, `RequestedAt`),
  KEY `IX_PensionWithdrawals_Status` (`Status`),
  CONSTRAINT `FK_PensionWithdrawals_BankAccounts_BankAccountId` FOREIGN KEY (`BankAccountId`) REFERENCES `BankAccounts` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `FK_PensionWithdrawals_Customers_CustomerId` FOREIGN KEY (`CustomerId`) REFERENCES `Customers` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `PensionTransactions` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `CustomerId` int NOT NULL,
  `Type` varchar(30) NOT NULL,
  `Amount` decimal(18,2) NOT NULL,
  `BalanceAfter` decimal(18,2) NOT NULL,
  `Description` varchar(200) NOT NULL,
  `Period` varchar(7) NULL,
  `WithdrawalId` int NULL,
  `CreatedAt` datetime(6) NOT NULL,
  `CreatedById` varchar(255) NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_PensionTransactions_CustomerId_Period` (`CustomerId`, `Period`),
  KEY `IX_PensionTransactions_CustomerId_CreatedAt` (`CustomerId`, `CreatedAt`),
  KEY `IX_PensionTransactions_WithdrawalId` (`WithdrawalId`),
  CONSTRAINT `FK_PensionTransactions_Customers_CustomerId` FOREIGN KEY (`CustomerId`) REFERENCES `Customers` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_PensionTransactions_PensionWithdrawals_WithdrawalId` FOREIGN KEY (`WithdrawalId`) REFERENCES `PensionWithdrawals` (`Id`) ON DELETE SET NULL
);

CREATE TABLE `SystemSettings` (
  `Key` varchar(80) NOT NULL,
  `Value` varchar(500) NOT NULL,
  `Description` varchar(200) NULL,
  `Group` varchar(30) NOT NULL,
  `UpdatedAt` datetime(6) NOT NULL,
  PRIMARY KEY (`Key`)
);
"""

ORDER = ["AspNetRoles", "AspNetUsers", "AspNetUserRoles", "Agents", "ClaimOfficers", "Customers", "InsuranceTypes", "InsurancePlans", "Policies",
         "PolicyDocuments", "PremiumPayments", "BankAccounts", "BankVerifications", "Claims", "ClaimDocuments", "ClaimPayments", "Nominees",
         "Notifications", "Complaints", "Commissions", "FaceVerifications", "AuditLogs", "SystemSettings", "PensionRecords", "PensionWithdrawals", "PensionTransactions"]

# cross-check every generated column against the DDL
import re
ddl_cols = {}
for m in re.finditer(r"CREATE TABLE `(\w+)` \((.*?)\n\);", DDL, re.S):
    cols = re.findall(r"^\s+`(\w+)` (\w+)", m.group(2), re.M)
    ddl_cols[m.group(1)] = [c_ for c_, _t in cols]
for t_name in ORDER:
    for r_ in TABLES.get(t_name, []):
        extra = set(r_) - set(ddl_cols[t_name])
        if extra: raise SystemExit(f"{t_name}: columns not in DDL {extra}")
    if TABLES.get(t_name):
        missing = set(ddl_cols[t_name]) - set(TABLES[t_name][0]) - {"Id"}
        if missing: raise SystemExit(f"{t_name}: DDL columns not generated {missing}")

os.makedirs(os.path.join(OUT, "database"), exist_ok=True)
sql_path = os.path.join(OUT, "database", "smart_pension.sql")
with open(sql_path, "w", encoding="utf-8") as f:
    counts = {t_name: len(TABLES.get(t_name, [])) for t_name in ORDER}
    f.write("-- =====================================================================================\n")
    f.write("--  Smart Pension Management System — MySQL 8 / MariaDB 10.4+ database\n")
    f.write("--  Schema identical to what the API (EF Core 8 + Pomelo) creates, plus demo data:\n")
    f.write(f"--  Staff accounts (3 admins, 12 agents, 5 claim officers) + pensioner registry ({len(TABLES['PensionRecords'])} records), as of {NOW:%Y-%m-%d}.\n")
    f.write("--  Customers sign in with Pension ID + Account ID (NID or Employee ID) + date of birth + OTP; the account is created on first sign-in.\n")
    f.write("--  Import: phpMyAdmin → Import → this file   (or: mysql -u root -p < smart_pension.sql)\n")
    f.write("--  WARNING: drops and re-creates the database `smart_pension`.\n")
    f.write("--  Rows: " + ", ".join(f"{k} {v}" for k, v in counts.items() if v) + "\n")
    f.write("-- =====================================================================================\n\n")
    f.write("SET NAMES utf8mb4;\nSET FOREIGN_KEY_CHECKS = 0;\nSET UNIQUE_CHECKS = 0;\nSET SQL_MODE = 'NO_AUTO_VALUE_ON_ZERO';\nSET time_zone = '+00:00';\n\n")
    f.write("DROP DATABASE IF EXISTS `smart_pension`;\n")
    f.write("CREATE DATABASE `smart_pension` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;\nUSE `smart_pension`;\n")
    f.write(DDL.replace("\n);", "\n) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;"))
    f.write("\n-- ============================================== DATA ==============================================\n")
    for t_name in ORDER:
        rows_ = TABLES.get(t_name, [])
        if not rows_: continue
        cols = [c_ for c_ in ddl_cols[t_name] if c_ in rows_[0]]
        f.write(f"\n-- {t_name} ({len(rows_)} rows)\n")
        for i in range(0, len(rows_), 200):
            f.write(f"INSERT INTO `{t_name}` (" + ", ".join(f"`{c_}`" for c_ in cols) + ") VALUES\n")
            f.write(",\n".join("(" + ", ".join(q(r_.get(c_)) for c_ in cols) + ")" for r_ in rows_[i:i + 200]) + ";\n")
    f.write("\nSET FOREIGN_KEY_CHECKS = 1;\nSET UNIQUE_CHECKS = 1;\n")

# accounts list
old_csv = os.path.join(OUT, "database", "users_200.csv")
if os.path.exists(old_csv): os.remove(old_csv)
with open(os.path.join(OUT, "database", "staff_accounts.csv"), "w", encoding="utf-8-sig", newline="") as f:
    w = csv.writer(f)
    w.writerow(["No", "Role", "Email (login)", "Password", "Login page", "Full name", "Code", "Phone", "Account status"])
    page = {"SuperAdmin": "/admin/login", "Admin": "/admin/login", "Agent": "/agent/login", "ClaimOfficer": "/officer/login", "Customer": "/login"}
    codes = {}
    for a in TABLES["Agents"]: codes[a["UserId"]] = (a["AgentCode"], a["Status"], "", "")
    for o in TABLES["ClaimOfficers"]: codes[o["UserId"]] = (o["OfficerCode"], o["Status"], "", "")
    for c in TABLES["Customers"]:
        codes[c["UserId"]] = (c["CustomerCode"], c["Status"], c["KycStatus"], sum(1 for p in POLICIES if p["CustomerId"] == c["Id"]))
    for i, u in enumerate(USERS, 1):
        cd = codes.get(u["Id"], ("", "Active", "", ""))
        status = cd[1] + (" (locked out)" if u["Email"] == LOCKED else "")
        w.writerow([i, u["_role"], u["Email"], u["_password"], page[u["_role"]], u["FullName"], cd[0], u["PhoneNumber"] or "", status])

# summary for the README
from collections import Counter
print("rows:", {k: len(TABLES.get(k, [])) for k in ORDER})
print("policies:", Counter(p["Status"] for p in POLICIES))
print("claims:", Counter(c_["Status"] for c_ in CLAIMS))
print("premiums:", Counter(p["Status"] for p in PREMIUMS))
print("kyc:", Counter(c["KycStatus"] for c in TABLES["Customers"]))
print("cust status:", Counter(c["Status"] for c in TABLES["Customers"]))
print("commissions:", Counter(c_["Status"] for c_ in COMMISSIONS))
print("locked:", LOCKED, "users:", len(USERS), "registry:", len(TABLES["PensionRecords"]), "size:", os.path.getsize(sql_path))

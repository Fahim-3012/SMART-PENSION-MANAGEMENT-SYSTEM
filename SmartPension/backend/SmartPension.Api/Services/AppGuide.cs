namespace SmartPension.Api.Services;

/// <summary>One feature of the app explained for the assistant (English + Bangla), with the roles that can use it.</summary>
/// <param name="Roles">Letters: G = visitor, C = customer, A = agent, O = claim officer, D = admin.</param>
public record GuideTopic(string Key, string Roles, string[] Words, string En, string Bn, string? Link = null, string? LinkEn = null, string? LinkBn = null);

/// <summary>
/// How-to guide for every page and feature of Smart Pension, per role. The rule-based assistant answers from it directly;
/// the AI gets the topics for the user's role as its knowledge of the app.
/// </summary>
public static class AppGuide
{
    public const string Visitor = "Guest";

    public static char Letter(string role) => role switch
    {
        Models.Roles.Customer => 'C',
        Models.Roles.Agent => 'A',
        Models.Roles.ClaimOfficer => 'O',
        Models.Roles.Admin or Models.Roles.SuperAdmin => 'D',
        _ => 'G'
    };

    public static readonly GuideTopic[] Topics =
    {
        // ---------------- everyone signed in ----------------
        new("work", "AOD", new[] { "what to do", "todo", "to do", "pending", "waiting", "my work", "my tasks", "kaj ki", "ki ki baki", "baki kaj", "কী কাজ", "বাকি কাজ", "অপেক্ষমাণ" },
            "", "", null),
        new("staffGreeting", "AOD", new[] { "hello", "hi", "hey", "assalam", "salam", "হ্যালো", "আসসালামু", "সালাম" },
            "Hello! I can explain any page of your portal step by step, and tell you what is waiting for you (ask \"what is pending?\").",
            "আসসালামু আলাইকুম! আপনার পোর্টালের যেকোনো পাতা ধাপে ধাপে বুঝিয়ে দিতে পারি, আর কী কাজ বাকি আছে তাও বলতে পারি (লিখুন \"কী কাজ বাকি?\")।"),
        new("staffThanks", "AOD", new[] { "thank", "thanks", "dhonnobad", "ধন্যবাদ" },
            "You're welcome! Ask me about any other page or feature.", "আপনাকেও ধন্যবাদ! অন্য যেকোনো পাতা বা ফিচার নিয়ে জিজ্ঞাসা করুন।"),
        new("staffLogin", "AOD", new[] { "login", "log in", "sign in", "forgot password", "password", "locked", "লগইন", "পাসওয়ার্ড" },
            "Agents, claim officers and admins sign in with their email and password on their own sign-in page (/agent/login, /officer/login, /admin/login). Forgot it? Choose \"Forgot password?\" and a reset link is emailed. After 5 wrong passwords the account locks for 15 minutes; an admin can unlock it from Agents / Claim officers / Customers.",
            "এজেন্ট, ক্লেইম অফিসার ও প্রশাসক নিজের লগইন পাতায় (/agent/login, /officer/login, /admin/login) ইমেইল ও পাসওয়ার্ড দিয়ে লগইন করেন। পাসওয়ার্ড ভুলে গেলে \"পাসওয়ার্ড ভুলে গেছেন?\" চাপুন, ইমেইলে লিংক যাবে। ৫ বার ভুল দিলে ১৫ মিনিট লক থাকে; প্রশাসক আনলক করতে পারেন।"),
        new("profile", "CAOD", new[] { "profile", "change password", "my details", "address", "phone number", "login history", "sign-in history", "প্রোফাইল", "পাসওয়ার্ড পরিবর্তন" },
            "Open \"Profile & security\" from the menu (or your name at the top right). There you can update your details, change or set a password, and see your sign-in history (time, device, IP).",
            "মেনু থেকে (বা উপরে ডানে আপনার নামে চাপুন) \"প্রোফাইল ও নিরাপত্তা\" খুলুন। সেখানে তথ্য হালনাগাদ, পাসওয়ার্ড পরিবর্তন/সেট এবং লগইনের ইতিহাস (সময়, ডিভাইস, IP) দেখা যায়।",
            "/profile", "Profile & security", "প্রোফাইল ও নিরাপত্তা"),
        new("notifications", "CAOD", new[] { "notification", "notifications", "bell", "alert", "message", "নোটিফিকেশন", "বার্তা" },
            "The bell at the top shows new notifications (approvals, payments, claim updates, reminders). Click one to open the related page; \"Notifications\" in the menu lists all of them and lets you mark them read. Important ones are also emailed.",
            "উপরের ঘণ্টা আইকনে নতুন নোটিফিকেশন দেখায় (অনুমোদন, পেমেন্ট, দাবির আপডেট, রিমাইন্ডার)। চাপলে সংশ্লিষ্ট পাতা খুলবে; মেনুর \"নোটিফিকেশন\" পাতায় সব দেখা ও পড়া হিসেবে চিহ্নিত করা যায়।",
            "/notifications", "Notifications", "নোটিফিকেশন"),
        new("display", "GCAOD", new[] { "language", "bangla", "english", "text size", "font", "bigger text", "dark", "theme", "ভাষা", "বাংলা", "ইংরেজি", "লেখা বড়" },
            "Use the 🌐 button in the top bar to switch between Bangla and English, and the \"T\" button to make the text larger. The menu on the left can be collapsed with the arrow at its bottom.",
            "উপরের বারে 🌐 বোতাম দিয়ে বাংলা/ইংরেজি বদলান, আর \"T\" বোতাম দিয়ে লেখা বড় করুন। বাম পাশের মেনু নিচের তীর চেপে ছোট করা যায়।"),
        new("search", "CAOD", new[] { "search", "find page", "where is", "kothay", "কোথায়", "খুঁজ" },
            "Type in the \"Search pages…\" box at the top to jump to any page of your portal. Admins and agents can also find a customer there by name, phone or code.",
            "উপরের \"পাতা খুঁজুন…\" বক্সে লিখে আপনার পোর্টালের যেকোনো পাতায় যান। প্রশাসক ও এজেন্ট সেখানে নাম, ফোন বা কোড দিয়ে গ্রাহকও খুঁজতে পারেন।"),
        new("logout", "CAOD", new[] { "logout", "log out", "sign out", "signout", "লগআউট", "সাইন আউট" },
            "Click your name at the top right and choose \"Sign out\". You are also signed out automatically when the session expires.",
            "উপরে ডানে আপনার নামে চাপুন → \"সাইন আউট\"। সেশনের মেয়াদ শেষ হলেও নিজে থেকে সাইন আউট হয়ে যায়।"),

        // ---------------- banking industry (general knowledge, everyone) ----------------
        new("b.account", "GCAOD", new[] { "open bank account", "savings account", "current account", "account types", "account kholar niyom", "e-kyc", "সঞ্চয়ী হিসাব", "চলতি হিসাব", "ব্যাংক হিসাব খোলা" },
            "Main bank accounts in Bangladesh: Savings (for individuals, earns interest, limited withdrawals), Current (for business, many transactions, little or no interest), and special accounts such as student, farmer (Tk 10) or Islamic Mudaraba accounts. To open one you usually need your NID, two photos, a nominee's NID and photo, and proof of income/TIN for larger amounts; many banks now offer e-KYC opening through their app.",
            "বাংলাদেশে প্রধান ব্যাংক হিসাব: সঞ্চয়ী (ব্যক্তির জন্য, সুদ/মুনাফা পাওয়া যায়, উত্তোলন সীমিত), চলতি (ব্যবসার জন্য, বেশি লেনদেন, সুদ কম বা নেই), এবং বিশেষ হিসাব যেমন ছাত্র, কৃষকের ১০ টাকার হিসাব বা ইসলামী মুদারাবা হিসাব। খুলতে সাধারণত এনআইডি, দুই কপি ছবি, নমিনির এনআইডি ও ছবি এবং বড় অঙ্কের জন্য আয়ের প্রমাণ/টিআইএন লাগে; অনেক ব্যাংক অ্যাপে ই-কেওয়াইসি দিয়েও হিসাব খোলে।"),
        new("b.deposit", "GCAOD", new[] { "fdr", "fixed deposit", "dps", "deposit scheme", "savings scheme", "sanchayapatra", "monthly savings", "স্থায়ী আমানত", "ডিপিএস", "সঞ্চয়পত্র" },
            "FDR (fixed deposit): you deposit a lump sum for a fixed term (e.g. 3 months to 3 years) at a fixed rate; breaking it early cuts the profit. DPS: you save a fixed amount every month for 3–10 years and get the total with profit at maturity. Government savings certificates (Sanchayapatra) usually pay more but have purchase limits and need a TIN above a certain amount. Rates, tax (source tax on profit) and limits change, so check the current figures with the bank.",
            "এফডিআর (স্থায়ী আমানত): নির্দিষ্ট মেয়াদে (যেমন ৩ মাস থেকে ৩ বছর) নির্দিষ্ট হারে এককালীন টাকা রাখা; আগে ভাঙলে মুনাফা কমে যায়। ডিপিএস: প্রতি মাসে নির্দিষ্ট টাকা ৩–১০ বছর জমিয়ে মেয়াদ শেষে মুনাফাসহ পাওয়া। সরকারি সঞ্চয়পত্রে সাধারণত হার বেশি, তবে কেনার সীমা আছে ও নির্দিষ্ট অঙ্কের বেশি হলে টিআইএন লাগে। হার, উৎসে কর ও সীমা বদলায়, তাই ব্যাংকে বর্তমান তথ্য জেনে নিন।"),
        new("b.loan", "GCAOD", new[] { "loan", "emi", "installment loan", "home loan", "personal loan", "car loan", "interest rate", "rin", "lon", "ঋণ", "লোন", "ইএমআই", "সুদের হার" },
            "Common loans: personal, home, car, SME and loans against FDR/DPS. EMI = P × r × (1+r)^n ÷ ((1+r)^n − 1), where P is the loan, r the monthly rate (yearly rate ÷ 12 ÷ 100) and n the number of months. Example: Tk 5,00,000 at 12% for 5 years → r = 0.01, n = 60 → EMI ≈ Tk 11,122. Banks check income, existing loans and your CIB credit report; a lower debt-to-income ratio improves approval.",
            "প্রচলিত ঋণ: ব্যক্তিগত, গৃহ, গাড়ি, এসএমই ও এফডিআর/ডিপিএসের বিপরীতে ঋণ। ইএমআই = P × r × (1+r)^n ÷ ((1+r)^n − 1), যেখানে P ঋণের অঙ্ক, r মাসিক হার (বার্ষিক হার ÷ ১২ ÷ ১০০), n মাসের সংখ্যা। উদাহরণ: ৫,০০,০০০ টাকা, ১২%, ৫ বছর → r = ০.০১, n = ৬০ → ইএমআই প্রায় ১১,১২২ টাকা। ব্যাংক আয়, চলমান ঋণ ও সিআইবি রিপোর্ট দেখে সিদ্ধান্ত নেয়।"),
        new("b.interest", "GCAOD", new[] { "simple interest", "compound interest", "interest calculate", "profit calculate", "sud", "munafa", "সরল সুদ", "চক্রবৃদ্ধি", "মুনাফা হিসাব" },
            "Simple interest = Principal × rate × years (e.g. Tk 1,00,000 at 8% for 3 years = Tk 24,000). Compound interest adds interest to the balance each period: Amount = P × (1 + r/m)^(m×t); Tk 1,00,000 at 8% compounded yearly for 3 years ≈ Tk 1,25,971. Islamic banks pay 'profit' from shared business income instead of fixed interest.",
            "সরল সুদ = আসল × হার × বছর (যেমন ১,০০,০০০ টাকা, ৮%, ৩ বছর = ২৪,০০০ টাকা)। চক্রবৃদ্ধিতে প্রতি মেয়াদে সুদ আসলের সাথে যোগ হয়: মোট = P × (1 + r/m)^(m×t); ১,০০,০০০ টাকা ৮% বার্ষিক চক্রবৃদ্ধিতে ৩ বছরে প্রায় ১,২৫,৯৭১ টাকা। ইসলামী ব্যাংক নির্দিষ্ট সুদের বদলে ব্যবসার আয় থেকে 'মুনাফা' দেয়।"),
        new("b.transfer", "GCAOD", new[] { "beftn", "npsb", "rtgs", "fund transfer", "send money bank", "bank to bank", "transfer money", "taka pathabo", "টাকা পাঠানো", "ফান্ড ট্রান্সফার" },
            "Bank-to-bank transfers in Bangladesh: BEFTN — cheap, processed in batches during banking days (good for salary or claim payouts); NPSB — instant, 24/7, through internet/mobile banking and ATMs, for smaller amounts; RTGS — real-time for large, high-value payments during RTGS hours. You need the receiver's account number, bank, branch and routing number. Limits and fees depend on the bank.",
            "বাংলাদেশে ব্যাংক থেকে ব্যাংকে টাকা পাঠানো: বিইএফটিএন — কম খরচ, ব্যাংকিং দিনে ধাপে ধাপে প্রক্রিয়া (বেতন বা দাবির টাকার জন্য ভালো); এনপিএসবি — তাৎক্ষণিক, ২৪/৭, ইন্টারনেট/মোবাইল ব্যাংকিং ও এটিএমে, ছোট অঙ্কের জন্য; আরটিজিএস — বড় অঙ্ক রিয়েল-টাইমে, নির্দিষ্ট সময়ে। প্রাপকের হিসাব নম্বর, ব্যাংক, শাখা ও রাউটিং নম্বর লাগে। সীমা ও ফি ব্যাংকভেদে আলাদা।"),
        new("b.mfs", "GCAOD", new[] { "mobile banking", "mfs", "cash out", "cash in", "send money", "mobile financial", "upay", "মোবাইল ব্যাংকিং", "ক্যাশ আউট" },
            "Mobile financial services (bKash, Nagad, Rocket, Upay) let you cash in, cash out, send money, pay bills and merchants, and pay insurance premiums from a phone wallet opened with your NID. Cash out has a fee; sending money and payments are cheaper. Daily and monthly limits are set by Bangladesh Bank and the provider. Never share your PIN or OTP — the company never asks for it.",
            "মোবাইল আর্থিক সেবা (বিকাশ, নগদ, রকেট, উপায়) দিয়ে এনআইডি দিয়ে খোলা ওয়ালেট থেকে ক্যাশ ইন, ক্যাশ আউট, টাকা পাঠানো, বিল ও কেনাকাটা এবং বিমার প্রিমিয়াম দেওয়া যায়। ক্যাশ আউটে চার্জ লাগে; সেন্ড মানি ও পেমেন্ট সস্তা। দৈনিক ও মাসিক সীমা বাংলাদেশ ব্যাংক ও প্রতিষ্ঠান ঠিক করে। পিন বা ওটিপি কখনো কাউকে বলবেন না।"),
        new("b.card", "GCAOD", new[] { "credit card", "debit card", "card limit", "card bill", "atm card", "prepaid card", "ক্রেডিট কার্ড", "ডেবিট কার্ড" },
            "A debit card spends money already in your account. A credit card lets you borrow up to a limit: pay the full bill by the due date and there is no interest; paying only the minimum adds high interest on the rest. Prepaid cards are loaded in advance (useful for travel). Keep the card PIN secret and turn on SMS alerts.",
            "ডেবিট কার্ডে হিসাবে থাকা টাকাই খরচ হয়। ক্রেডিট কার্ডে সীমা পর্যন্ত ধার নেওয়া যায়: নির্ধারিত তারিখের মধ্যে পুরো বিল দিলে সুদ লাগে না; শুধু ন্যূনতম দিলে বাকির উপর বেশি সুদ লাগে। প্রিপেইড কার্ডে আগে টাকা ভরতে হয় (ভ্রমণে সুবিধা)। পিন গোপন রাখুন ও এসএমএস অ্যালার্ট চালু রাখুন।"),
        new("b.cib", "GCAOD", new[] { "cib", "cib report", "credit report", "credit score", "loan default", "credit history", "ক্রেডিট রিপোর্ট", "খেলাপি" },
            "The CIB (Credit Information Bureau) of Bangladesh Bank keeps everyone's loan and card history. Banks check it before giving a loan; late payments or defaults make approval hard. You can request your own CIB report through your bank or Bangladesh Bank's online service. Paying EMIs and card bills on time keeps the report clean.",
            "বাংলাদেশ ব্যাংকের সিআইবি (ক্রেডিট ইনফরমেশন ব্যুরো) সবার ঋণ ও কার্ডের ইতিহাস রাখে। ঋণ দেওয়ার আগে ব্যাংক এটি দেখে; দেরিতে পরিশোধ বা খেলাপি হলে ঋণ পাওয়া কঠিন। নিজের ব্যাংক বা বাংলাদেশ ব্যাংকের অনলাইন সেবার মাধ্যমে নিজের সিআইবি রিপোর্ট নেওয়া যায়। সময়মতো কিস্তি দিলে রিপোর্ট ভালো থাকে।"),
        new("b.banca", "GCAOD", new[] { "bancassurance", "bank insurance", "insurance through bank", "bank and insurance", "idra", "regulator", "ব্যাংকাস্যুরেন্স", "আইডিআরএ" },
            "Bancassurance means a bank sells an insurance company's policies to its customers, and premiums can be paid straight from the bank account. In Bangladesh banks act as corporate agents under IDRA (Insurance Development and Regulatory Authority) rules; Bangladesh Bank regulates the banks. The insurer, not the bank, pays the claims.",
            "ব্যাংকাস্যুরেন্স মানে ব্যাংক তার গ্রাহকদের কাছে বিমা কোম্পানির পলিসি বিক্রি করে, আর প্রিমিয়াম সরাসরি ব্যাংক হিসাব থেকে দেওয়া যায়। বাংলাদেশে ব্যাংক আইডিআরএ (বীমা উন্নয়ন ও নিয়ন্ত্রণ কর্তৃপক্ষ)-এর নিয়মে কর্পোরেট এজেন্ট হিসেবে কাজ করে; ব্যাংক নিয়ন্ত্রণ করে বাংলাদেশ ব্যাংক। দাবি পরিশোধ করে বিমা কোম্পানি, ব্যাংক নয়।"),
        new("b.fraud", "GCAOD", new[] { "fraud", "scam", "phishing", "otp share", "asked my otp", "asked for otp", "otp chaise", "otp chay", "fraud call", "hacked", "fake call", "protaron", "প্রতারণা", "ফ্রড", "জালিয়াতি" },
            "Stay safe: never share your PIN, OTP, password or card CVV — banks, bKash or this app never ask for them. Ignore calls or SMS saying you won a prize or that your account will be blocked. Check links before logging in, use SMS alerts, and if money is taken, call your bank or wallet's hotline immediately to block it and file a GD at the police station.",
            "নিরাপদ থাকুন: পিন, ওটিপি, পাসওয়ার্ড বা কার্ডের সিভিভি কখনো কাউকে দেবেন না — ব্যাংক, বিকাশ বা এই অ্যাপ এগুলো চায় না। পুরস্কার জেতা বা হিসাব বন্ধ হওয়ার কল/এসএমএস উপেক্ষা করুন। লগইনের আগে লিংক যাচাই করুন, এসএমএস অ্যালার্ট রাখুন; টাকা খোয়া গেলে সাথে সাথে ব্যাংক বা ওয়ালেটের হটলাইনে ফোন করে বন্ধ করুন এবং থানায় জিডি করুন।"),

        // ---------------- customer / visitor ----------------
        new("c.dashboard", "C", new[] { "dashboard", "home page", "overview", "ড্যাশবোর্ড" },
            "Your Dashboard shows your pension record, active policies, total coverage, the next premium to pay, open claims, a payment chart and shortcuts to every service.",
            "ড্যাশবোর্ডে আপনার পেনশন রেকর্ড, সক্রিয় পলিসি, মোট কভারেজ, পরবর্তী প্রিমিয়াম, চলমান দাবি, পেমেন্টের চার্ট ও সব সেবার শর্টকাট দেখায়।",
            "/app/dashboard", "Dashboard", "ড্যাশবোর্ড"),
        new("c.compare", "GC", new[] { "compare", "calculator", "quote", "premium calculator", "how much", "koto taka", "তুলনা", "ক্যালকুলেটর", "কত টাকা" },
            "On Browse plans, tick \"Compare\" on up to 3 plans and press Compare to see them side by side. Open a plan and use the Premium calculator: choose coverage, payment frequency and date of birth to see the exact yearly premium and instalment before applying.",
            "\"পরিকল্পনা দেখুন\" পাতায় সর্বোচ্চ ৩টি পরিকল্পনায় \"তুলনা\" টিক দিয়ে পাশাপাশি দেখুন। কোনো পরিকল্পনা খুলে প্রিমিয়াম ক্যালকুলেটরে কভারেজ, কিস্তির ধরন ও জন্মতারিখ দিলে আবেদনের আগেই বার্ষিক প্রিমিয়াম ও কিস্তি দেখা যায়।",
            "/app/plans", "Browse plans", "পরিকল্পনা দেখুন"),
        new("c.policyDoc", "C", new[] { "policy document", "policy certificate", "certificate", "policy pdf", "upload documents", "পলিসি সনদ", "পলিসির কাগজ" },
            "Open My policies → the policy. There you can download the policy document (PDF), see the premium schedule, upload documents (\"Upload documents\"), renew or cancel.",
            "\"আমার পলিসি\" → পলিসিটি খুলুন। সেখানে পলিসির সনদ (PDF) ডাউনলোড, কিস্তির তালিকা, কাগজ আপলোড, নবায়ন বা বাতিল করা যায়।",
            "/app/policies", "My policies", "আমার পলিসি"),
        new("c.pay", "C", new[] { "how to pay", "pay premium", "bkash", "nagad", "rocket", "card", "payment method", "taka dibo", "kivabe pay", "বিকাশ", "নগদ", "কীভাবে পরিশোধ" },
            "Open Premiums → press Pay next to the instalment → choose bKash, Nagad, Rocket or card → confirm. Pay the oldest instalment first. The receipt appears immediately and you can download it. (Demo: test card 4242 4242 4242 4242 works; 4000 0000 0000 0002 is declined.)",
            "\"প্রিমিয়াম\" → কিস্তির পাশে \"পরিশোধ\" → বিকাশ, নগদ, রকেট বা কার্ড বাছুন → নিশ্চিত করুন। আগের কিস্তি আগে দিতে হয়। সাথে সাথে রসিদ পাবেন ও ডাউনলোড করতে পারবেন। (ডেমো: কার্ড 4242 4242 4242 4242 সফল হয়।)",
            "/app/premiums", "Premiums", "প্রিমিয়াম"),
        new("c.lapsed", "C", new[] { "lapsed", "lapse", "reinstate", "grace period", "overdue", "স্থগিত", "ল্যাপস", "বকেয়া" },
            "If a premium stays unpaid for more than the grace period (30 days) the policy is Lapsed and claims are not accepted. Pay the overdue premiums (with the late fee) on the Premiums page and the policy becomes Active again.",
            "কিস্তি ৩০ দিনের বেশি বকেয়া থাকলে পলিসি স্থগিত (Lapsed) হয় এবং দাবি করা যায় না। \"প্রিমিয়াম\" পাতায় বিলম্ব ফিসহ বকেয়া পরিশোধ করলে আবার সক্রিয় হবে।",
            "/app/premiums", "Premiums", "প্রিমিয়াম"),
        new("c.claimDocs", "C", new[] { "claim document", "upload bill", "add documents", "upload claim", "hospital bill", "দাবির কাগজ", "বিল আপলোড" },
            "Open Claims → your claim → upload bills, reports, police reports or photos (PDF or images, up to 10 MB each). You can add documents while the claim is being reviewed.",
            "\"দাবি\" → আপনার দাবি খুলুন → বিল, রিপোর্ট, পুলিশ রিপোর্ট বা ছবি আপলোড করুন (PDF বা ছবি, প্রতিটি ১০ MB পর্যন্ত)। যাচাই চলার সময়ও কাগজ যোগ করা যায়।",
            "/app/claims", "Claims", "দাবি"),
        new("c.claimTrack", "C", new[] { "track claim", "withdraw", "withdraw claim", "timeline", "দাবি প্রত্যাহার", "দাবির অবস্থা" },
            "Open Claims → the claim to see its timeline: submitted → under review → (sent to admin) → approved/rejected → paid, with the approved amount and the reason. While it is not decided you can press \"Withdraw claim\".",
            "\"দাবি\" → দাবিটি খুললে ধাপগুলো দেখা যায়: জমা → যাচাই → (প্রশাসকের কাছে) → অনুমোদিত/বাতিল → পরিশোধিত, সাথে অনুমোদিত অর্থ ও কারণ। সিদ্ধান্তের আগে \"দাবি প্রত্যাহার\" করা যায়।",
            "/app/claims", "Claims", "দাবি"),
        new("c.face", "C", new[] { "face", "camera", "face verification", "selfie", "liveness", "nid upload", "upload nid", "মুখ যাচাই", "ক্যামেরা" },
            "Open Identity verification. Upload both sides of your NID, then use AI face verification: Start camera → allow the camera → \"Enrol my face\" and follow the blink / turn-head challenge. Later \"Verify me\" compares your face. Pensioners who signed in with Pension ID are already verified.",
            "\"পরিচয় যাচাই\" পাতায় এনআইডির দুই পাশ আপলোড করুন, তারপর এআই মুখ যাচাই: ক্যামেরা চালু → অনুমতি দিন → \"মুখ নিবন্ধন\" ও চোখের পলক/মাথা ঘোরানোর নির্দেশ মানুন। পরে \"যাচাই করুন\" আপনার মুখ মিলিয়ে দেখে। পেনশন আইডি দিয়ে লগইন করলে পরিচয় আগেই যাচাই হয়ে থাকে।",
            "/app/identity", "Identity verification", "পরিচয় যাচাই"),
        new("c.bankManage", "C", new[] { "primary account", "make primary", "remove bank", "delete bank", "change bank", "edit bank", "প্রাথমিক অ্যাকাউন্ট", "ব্যাংক মুছ" },
            "On Bank accounts: \"Make primary\" chooses where claim money goes; \"Change account details\" edits it (it goes back to verification); the bin icon removes it. Every change is kept in the account's history.",
            "\"ব্যাংক অ্যাকাউন্ট\" পাতায়: \"প্রাথমিক করুন\" দিয়ে দাবির টাকা কোথায় যাবে ঠিক করুন; \"তথ্য পরিবর্তন\" করলে আবার যাচাই হবে; মুছতে ডাস্টবিন আইকন। সব পরিবর্তনের ইতিহাস থাকে।",
            "/app/bank-accounts", "Bank accounts", "ব্যাংক অ্যাকাউন্ট"),
        new("c.pension", "C", new[] { "pension balance", "my pension", "monthly pension", "withdraw pension", "pension withdrawal", "withdraw money", "take money", "cash out", "taka tolbo", "taka tola", "pension tolbo", "withdrawal history", "পেনশন ব্যালেন্স", "মাসিক পেনশন", "টাকা তোলা", "টাকা তুলব", "উত্তোলন", "উত্তোলনের ইতিহাস" },
            "Open \"Pension & withdrawals\". It shows your pension balance, the monthly pension credited each month and what you can withdraw now. Press \"Withdraw money\", enter the amount and choose a verified bank account. An admin approves it (the balance goes down), then sends the money and records the bank reference. Every request and every credit stays in the history on the same page; you can cancel a request while it is still pending.",
            "\"পেনশন ও উত্তোলন\" পাতা খুলুন। সেখানে পেনশন ব্যালেন্স, প্রতি মাসে জমা হওয়া পেনশন এবং এখন কত তোলা যাবে দেখা যায়। \"টাকা তুলুন\" চাপুন, পরিমাণ লিখে যাচাইকৃত ব্যাংক অ্যাকাউন্ট বেছে নিন। প্রশাসক অনুমোদন করলে ব্যালেন্স কমে, তারপর টাকা পাঠিয়ে ব্যাংক রেফারেন্স লিখে রাখেন। প্রতিটি অনুরোধ ও জমার ইতিহাস একই পাতায় থাকে; অপেক্ষমাণ অনুরোধ বাতিল করা যায়।",
            "/app/pension", "Pension & withdrawals", "পেনশন ও উত্তোলন"),
        new("c.nomineeManage", "C", new[] { "edit nominee", "remove nominee", "nominee share", "share percent", "নমিনি পরিবর্তন", "নমিনির অংশ" },
            "On Nominees press \"Add nominee\" (name, relationship, date of birth, NID, phone, share %) and upload an NID or birth certificate. Edit or remove with the buttons on each card. Shares of all nominees must total 100%. Life plans need at least one nominee.",
            "\"নমিনি\" পাতায় \"নমিনি যোগ করুন\" (নাম, সম্পর্ক, জন্মতারিখ, এনআইডি, ফোন, অংশ %) ও এনআইডি/জন্মসনদ আপলোড করুন। প্রতিটি কার্ডের বোতামে সম্পাদনা বা মুছুন। সবার অংশ মিলে ১০০% হতে হবে; জীবন বিমায় অন্তত একজন নমিনি লাগে।",
            "/app/nominees", "Nominees", "নমিনি"),
        new("c.complaint", "C", new[] { "complaint", "complain", "new complaint", "report problem", "help and support", "obhijog", "অভিযোগ" },
            "Open Help & support → \"New complaint\" → choose a category, write the subject and details → submit. You get a complaint number, and the admin's reply and status appear on the same page.",
            "\"সাহায্য ও সহায়তা\" → \"নতুন অভিযোগ\" → ধরন বাছুন, বিষয় ও বিবরণ লিখুন → জমা দিন। একটি অভিযোগ নম্বর পাবেন; প্রশাসকের উত্তর ও অবস্থা একই পাতায় দেখা যাবে।",
            "/app/support", "Help & support", "সাহায্য ও সহায়তা"),
        new("c.assistant", "GC", new[] { "assistant", "chatbot", "ai", "what can you do", "help me", "tumi ki paro", "সহকারী", "তুমি কী পারো" },
            "I can explain every page of the app step by step (plans, applying, premiums, claims, bank accounts, nominees, identity, statements, complaints, profile) and show your own policies, premiums and claims. Ask in Bangla or English.",
            "আমি অ্যাপের প্রতিটি পাতা ধাপে ধাপে বুঝিয়ে দিতে পারি (পরিকল্পনা, আবেদন, প্রিমিয়াম, দাবি, ব্যাংক অ্যাকাউন্ট, নমিনি, পরিচয় যাচাই, স্টেটমেন্ট, অভিযোগ, প্রোফাইল) এবং আপনার নিজের পলিসি, প্রিমিয়াম ও দাবির তথ্য দেখাতে পারি। বাংলা বা ইংরেজিতে জিজ্ঞাসা করুন।"),

        // ---------------- agent ----------------
        new("a.dashboard", "A", new[] { "dashboard", "overview", "home", "ড্যাশবোর্ড" },
            "Your Dashboard shows your customers, active policies, premiums collected and commission this month, a 12-month chart, policies due for renewal and customers with overdue premiums.",
            "ড্যাশবোর্ডে আপনার গ্রাহক, সক্রিয় পলিসি, এ মাসে আদায় হওয়া প্রিমিয়াম ও কমিশন, ১২ মাসের চার্ট, নবায়নযোগ্য পলিসি এবং বকেয়া প্রিমিয়ামের গ্রাহক দেখায়।",
            "/agent/dashboard", "Dashboard", "ড্যাশবোর্ড"),
        new("a.newCustomer", "A", new[] { "register customer", "add customer", "new customer", "create customer", "customer add", "customer khulbo", "গ্রাহক যোগ", "নতুন গ্রাহক" },
            "Open My customers → \"Register customer\" → enter name, NID, date of birth, gender, phone, email, address and occupation → save. The customer gets an email link to set a password and is linked to you. A pensioner can also simply sign in with Pension ID; if the NID matches, the account is linked.",
            "\"আমার গ্রাহক\" → \"গ্রাহক নিবন্ধন\" → নাম, এনআইডি, জন্মতারিখ, লিঙ্গ, ফোন, ইমেইল, ঠিকানা ও পেশা দিন → সংরক্ষণ। গ্রাহক ইমেইলে পাসওয়ার্ড সেটের লিংক পাবেন এবং আপনার সাথে যুক্ত হবেন।",
            "/agent/customers", "My customers", "আমার গ্রাহক"),
        new("a.customers", "A", new[] { "my customers", "customer list", "customer details", "edit customer", "গ্রাহক তালিকা", "গ্রাহকের তথ্য" },
            "My customers lists everyone assigned to you with search. Open a customer to see their profile, policies, premiums and claims, update contact details, or start a policy application for them.",
            "\"আমার গ্রাহক\" পাতায় আপনার সব গ্রাহক খোঁজা যায়। গ্রাহক খুললে প্রোফাইল, পলিসি, প্রিমিয়াম ও দাবি দেখা, যোগাযোগের তথ্য হালনাগাদ বা তার জন্য পলিসির আবেদন করা যায়।",
            "/agent/customers", "My customers", "আমার গ্রাহক"),
        new("a.apply", "A", new[] { "apply", "apply for customer", "sell policy", "new policy", "application", "policy kinbo", "আবেদন", "পলিসি বিক্রি" },
            "Open the customer (My customers) → \"Apply for a policy\", or Browse plans → plan → Apply and choose the customer. Fill in coverage and payment frequency and submit. An admin approves it, then the customer pays the first premium.",
            "\"আমার গ্রাহক\" থেকে গ্রাহক খুলে \"পলিসির আবেদন\", অথবা \"পরিকল্পনা দেখুন\" → পরিকল্পনা → আবেদন → গ্রাহক বাছুন। কভারেজ ও কিস্তির ধরন দিয়ে জমা দিন। প্রশাসক অনুমোদন দিলে গ্রাহক প্রথম প্রিমিয়াম দেবেন।",
            "/agent/plans", "Browse plans", "পরিকল্পনা দেখুন"),
        new("a.policies", "A", new[] { "policies", "policy list", "renewal", "renewals", "পলিসি", "নবায়ন" },
            "Policies shows every policy of your customers with status filters (pending, active, lapsed, expiring). Open one for its schedule and documents; contact customers whose policies expire soon so they renew.",
            "\"পলিসি\" পাতায় আপনার গ্রাহকদের সব পলিসি অবস্থা অনুযায়ী (অপেক্ষমাণ, সক্রিয়, স্থগিত, মেয়াদ শেষ হচ্ছে) দেখা যায়। মেয়াদ শেষ হওয়ার আগে গ্রাহককে নবায়নের কথা মনে করিয়ে দিন।",
            "/agent/policies", "Policies", "পলিসি"),
        new("a.followup", "A", new[] { "premium follow-up", "follow up", "overdue", "collection", "unpaid", "due premium", "বকেয়া", "আদায়" },
            "Premium follow-up lists due and overdue premiums of your customers with phone numbers. Call them before the due date; after 30 days unpaid the policy lapses and you lose commission on it.",
            "\"প্রিমিয়াম ফলো-আপ\" পাতায় গ্রাহকদের দেয় ও বকেয়া প্রিমিয়াম ফোন নম্বরসহ দেখায়। শেষ তারিখের আগে ফোন করুন; ৩০ দিন বকেয়া থাকলে পলিসি স্থগিত হয় এবং কমিশন পাবেন না।",
            "/agent/premiums", "Premium follow-up", "প্রিমিয়াম ফলো-আপ"),
        new("a.commission", "A", new[] { "commission", "my commission", "earning", "income", "commission kobe", "কমিশন", "আয়" },
            "You earn your commission rate (%) on every premium your customers pay. Commissions shows each one as Pending or Paid with totals; an admin pays pending commission in a batch and you get a notification with the payout reference.",
            "আপনার গ্রাহকদের প্রতিটি পরিশোধিত প্রিমিয়ামে কমিশনের হার (%) অনুযায়ী কমিশন পান। \"কমিশন\" পাতায় অপেক্ষমাণ ও পরিশোধিত কমিশন দেখা যায়; প্রশাসক একসাথে পরিশোধ করলে রেফারেন্সসহ নোটিফিকেশন পাবেন।",
            "/agent/commissions", "Commissions", "কমিশন"),
        new("a.reports", "A", new[] { "report", "reports", "export", "pdf", "csv", "excel", "রিপোর্ট" },
            "Reports → choose policies, premiums or commissions and a date range → see the chart and table → \"Export PDF\" or \"Export CSV\". Only your own customers' data is included.",
            "\"রিপোর্ট\" → পলিসি, প্রিমিয়াম বা কমিশন ও সময়কাল বাছুন → চার্ট ও টেবিল দেখুন → PDF বা CSV এক্সপোর্ট করুন। শুধু আপনার গ্রাহকদের তথ্য থাকে।",
            "/agent/reports", "Reports", "রিপোর্ট"),

        // ---------------- claim officer ----------------
        new("o.dashboard", "O", new[] { "dashboard", "overview", "home", "ড্যাশবোর্ড" },
            "Your Dashboard shows new claims waiting for an officer, claims assigned to you, claims you sent to admin, and approvals this month.",
            "ড্যাশবোর্ডে অফিসারের অপেক্ষায় থাকা নতুন দাবি, আপনার দায়িত্বে থাকা দাবি, প্রশাসকের কাছে পাঠানো দাবি ও এ মাসের অনুমোদন দেখায়।",
            "/officer/dashboard", "Dashboard", "ড্যাশবোর্ড"),
        new("o.take", "O", new[] { "take", "take for review", "assign to me", "start review", "queue", "new claims", "review claim", "দাবি নিন", "যাচাই শুরু" },
            "Open Claims → filter \"New claims\" → open a claim → \"Take for review\". It is assigned to you and the customer sees \"Under review\".",
            "\"দাবি\" → \"নতুন দাবি\" → দাবি খুলুন → \"যাচাইয়ের জন্য নিন\"। দাবিটি আপনার দায়িত্বে আসবে এবং গ্রাহক \"যাচাই চলছে\" দেখবেন।",
            "/officer/claims", "Claims", "দাবি"),
        new("o.check", "O", new[] { "check", "verify claim", "documents", "checklist", "notes", "eligibility", "যাচাই", "কাগজ" },
            "In the claim, read the description, open every document and the policy (coverage, waiting period, remaining coverage). Tick the three checks: customer verified, policy verified, documents verified, and write notes. The page shows the payable amount = claimed (up to remaining coverage) × coverage % − deductible.",
            "দাবির বিবরণ, সব কাগজ ও পলিসি (কভারেজ, অপেক্ষার সময়, অবশিষ্ট কভারেজ) দেখুন। তিনটি টিক দিন: গ্রাহক, পলিসি ও কাগজ যাচাই হয়েছে, এবং নোট লিখুন। পাতায় প্রদেয় অর্থ দেখায় = দাবিকৃত (অবশিষ্ট কভারেজ পর্যন্ত) × কভারেজ % − ডিডাক্টিবল।",
            "/officer/claims", "Claims", "দাবি"),
        new("o.decide", "O", new[] { "approve", "reject", "approval limit", "limit", "send to admin", "recommend", "decision", "অনুমোদন", "বাতিল", "সুপারিশ", "সীমা" },
            "After the three checks: if the amount is within your approval limit press \"Approve claim\" (amount up to the payable) or \"Reject claim\" with a reason. Above your limit use \"Send to admin\" with \"Recommend approval\" or \"Recommend rejection\" and an amount; an admin decides.",
            "তিনটি যাচাইয়ের পর: অর্থ আপনার অনুমোদন সীমার মধ্যে হলে \"দাবি অনুমোদন\" (প্রদেয় অর্থ পর্যন্ত) বা কারণসহ \"দাবি বাতিল\"। সীমার বেশি হলে \"প্রশাসকের কাছে পাঠান\" → অনুমোদন বা বাতিলের সুপারিশ ও অর্থ দিন; প্রশাসক সিদ্ধান্ত নেবেন।",
            "/officer/claims", "Claims", "দাবি"),
        new("o.reports", "O", new[] { "report", "reports", "export", "pdf", "csv", "রিপোর্ট" },
            "Reports → claim report or claim decisions → choose dates → \"Export PDF\" or \"Export CSV\".",
            "\"রিপোর্ট\" → দাবির রিপোর্ট বা সিদ্ধান্ত → তারিখ বাছুন → PDF বা CSV এক্সপোর্ট করুন।",
            "/officer/reports", "Reports", "রিপোর্ট"),

        // ---------------- admin ----------------
        new("d.dashboard", "D", new[] { "dashboard", "overview", "home", "statistics", "ড্যাশবোর্ড" },
            "The admin Dashboard shows customers, policies by status, premiums collected, claims and payouts, charts by month and type, and a \"waiting for you\" list that links to each queue.",
            "প্রশাসকের ড্যাশবোর্ডে গ্রাহক, অবস্থা অনুযায়ী পলিসি, আদায় হওয়া প্রিমিয়াম, দাবি ও পরিশোধ, মাস ও ধরন অনুযায়ী চার্ট এবং \"আপনার অপেক্ষায়\" তালিকা দেখায়।",
            "/admin/dashboard", "Dashboard", "ড্যাশবোর্ড"),
        new("d.registry", "D", new[] { "registry", "pensioner registry", "import", "csv", "template", "pension list", "upload csv", "রেজিস্ট্রি", "পেনশনভোগী তালিকা", "ইমপোর্ট" },
            "Pensioner registry lists all pension records and who already has an account. To update it: \"Download template\" (or use your CSV) → \"Choose CSV file\" → \"Check file\" (nothing is saved, errors are listed by line) → \"Import\". Existing Pension IDs are updated, new ones added. Deactivate a record to stop it being used for sign-in.",
            "\"পেনশনভোগী তালিকা\" পাতায় সব রেকর্ড ও কার অ্যাকাউন্ট আছে দেখা যায়। হালনাগাদ করতে: টেমপ্লেট ডাউনলোড → CSV বাছুন → \"ফাইল যাচাই\" (কিছু সংরক্ষণ হয় না, ভুল লাইন দেখায়) → \"ইমপোর্ট\"। রেকর্ড নিষ্ক্রিয় করলে তা দিয়ে আর লগইন করা যায় না।",
            "/admin/registry", "Pensioner registry", "পেনশনভোগী তালিকা"),
        new("d.customers", "D", new[] { "customers", "customer", "suspend", "deactivate", "assign agent", "reveal nid", "unlock", "reset password", "গ্রাহক", "স্থগিত করুন", "আনলক" },
            "Customers: search and filter by KYC or status, open a customer to see everything (policies, premiums, claims, banks, nominees, sign-ins). From there: verify/reject identity, suspend/deactivate/reactivate, assign an agent, reveal the full NID (logged), \"Unlock sign-in\" or \"Send password reset link\".",
            "\"গ্রাহক\" পাতায় KYC বা অবস্থা দিয়ে খুঁজুন; গ্রাহক খুললে সব তথ্য দেখা যায়। সেখান থেকে পরিচয় যাচাই/বাতিল, স্থগিত/নিষ্ক্রিয়/পুনরায় সক্রিয়, এজেন্ট নির্ধারণ, পূর্ণ এনআইডি দেখা (লগ হয়), \"লগইন আনলক\" বা \"পাসওয়ার্ড রিসেট লিংক\" পাঠানো যায়।",
            "/admin/customers", "Customers", "গ্রাহক"),
        new("d.applications", "D", new[] { "application", "applications", "approve policy", "reject policy", "pending policy", "new policy", "আবেদন", "পলিসি অনুমোদন" },
            "Applications lists new policy applications. Open one, check the customer, plan, coverage, documents and nominee, then \"Approve\" with a start date (today or later) or \"Reject\" with a reason. Approval creates the premium schedule and invoices; the customer is notified.",
            "\"আবেদন\" পাতায় নতুন আবেদন থাকে। খুলে গ্রাহক, পরিকল্পনা, কভারেজ, কাগজ ও নমিনি দেখুন, তারপর শুরুর তারিখসহ \"অনুমোদন\" বা কারণসহ \"বাতিল\"। অনুমোদনে কিস্তির তালিকা ও ইনভয়েস তৈরি হয়; গ্রাহক নোটিফিকেশন পান।",
            "/admin/applications", "Applications", "আবেদন"),
        new("d.policies", "D", new[] { "all policies", "policies", "cancel policy", "policy agent", "renewal due", "সব পলিসি", "পলিসি বাতিল" },
            "All policies: filter by status, type or \"renewal due\", open a policy to see its schedule, payments, claims and documents, assign or change the agent, or cancel it with a reason.",
            "\"সব পলিসি\" পাতায় অবস্থা, ধরন বা নবায়ন অনুযায়ী খুঁজুন; পলিসি খুলে কিস্তি, পেমেন্ট, দাবি ও কাগজ দেখুন, এজেন্ট নির্ধারণ বা কারণসহ বাতিল করুন।",
            "/admin/policies", "All policies", "সব পলিসি"),
        new("d.premiums", "D", new[] { "record payment", "cash payment", "office payment", "waive", "late fee", "daily check", "maintenance", "premiums", "নগদ পেমেন্ট", "বিলম্ব ফি মওকুফ" },
            "Premiums & payments: \"Record payment\" for cash or bank deposits at the office (method + reference), \"Waive late fee\" with a reason, and \"Run daily check now\" to mark overdue premiums, lapse/expire policies and send reminders immediately (it also runs every 6 hours).",
            "\"প্রিমিয়াম ও পেমেন্ট\" পাতায়: অফিসে নগদ/ব্যাংক জমার জন্য \"পেমেন্ট রেকর্ড\", কারণসহ \"বিলম্ব ফি মওকুফ\", এবং \"এখনই দৈনিক যাচাই\" চালিয়ে বকেয়া চিহ্নিত, পলিসি স্থগিত/মেয়াদোত্তীর্ণ ও রিমাইন্ডার পাঠানো (প্রতি ৬ ঘণ্টায় নিজেও চলে)।",
            "/admin/premiums", "Premiums & payments", "প্রিমিয়াম ও পেমেন্ট"),
        new("d.claims", "D", new[] { "claims", "assign officer", "recommended", "decide claim", "approve claim", "reject claim", "দাবি", "অফিসার নির্ধারণ" },
            "Claims: \"Assign officer\" to new claims, and decide claims an officer sent to you (recommended): read the officer's notes and recommendation, then Approve (amount up to the payable) or Reject with a reason. Admins can also decide any claim directly.",
            "\"দাবি\" পাতায় নতুন দাবিতে \"অফিসার নির্ধারণ\" করুন এবং অফিসারের সুপারিশ করা দাবিতে নোট দেখে অনুমোদন (প্রদেয় পর্যন্ত) বা কারণসহ বাতিল করুন।",
            "/admin/claims", "Claims", "দাবি"),
        new("d.payouts", "D", new[] { "payout", "payouts", "claim payment", "mark paid", "mark claim paid", "claim paid", "pay claim", "send money", "transfer", "failed", "দাবির টাকা", "পরিশোধিত চিহ্নিত" },
            "Claim payouts lists approved claims waiting for money. After sending the bank transfer, press \"Mark as paid\" with the bank reference: the claim becomes Paid and the customer is notified. If the bank returns it, \"Mark failed\" with the reason and retry later.",
            "\"দাবির পরিশোধ\" পাতায় অনুমোদিত দাবি থাকে। ব্যাংক ট্রান্সফারের পর রেফারেন্সসহ \"পরিশোধিত চিহ্নিত\" করুন; গ্রাহক নোটিফিকেশন পাবেন। ব্যাংক ফেরত দিলে কারণসহ \"ব্যর্থ চিহ্নিত\" করে পরে আবার চেষ্টা করুন।",
            "/admin/claim-payments", "Claim payouts", "দাবির পরিশোধ"),
        new("d.withdrawals", "D", new[] { "pension withdrawal", "withdrawal request", "withdrawals", "approve withdrawal", "credit pension", "monthly pension", "credit month", "pension balance", "টাকা তোলার অনুরোধ", "উত্তোলন", "পেনশন জমা" },
            "Pension withdrawals lists pensioners' requests. Approve takes the amount off the pension balance; Reject needs a reason; after sending the bank transfer, Mark as paid with the reference. \"Credit monthly pension\" adds one month's pension (from the registry amount) to every linked pensioner; a month is never credited twice.",
            "\"পেনশন উত্তোলন\" পাতায় পেনশনভোগীদের অনুরোধ থাকে। অনুমোদন করলে পেনশন ব্যালেন্স থেকে টাকা কাটা হয়; বাতিলে কারণ লিখতে হয়; ব্যাংক ট্রান্সফারের পর রেফারেন্সসহ \"পরিশোধিত চিহ্নিত\" করুন। \"মাসিক পেনশন জমা\" চাপলে রেজিস্ট্রির পরিমাণ অনুযায়ী সব সংযুক্ত পেনশনভোগীর এক মাসের পেনশন জমা হয়; এক মাস দুবার জমা হয় না।",
            "/admin/withdrawals", "Pension withdrawals", "পেনশন উত্তোলন"),
        new("d.products", "D", new[] { "insurance type", "insurance types", "add plan", "new plan", "edit plan", "plan rate", "deactivate plan", "product", "বিমার ধরন", "নতুন পরিকল্পনা" },
            "Insurance types and Insurance plans: add or edit types (name, icon, claim categories) and plans (coverage range, rate %, minimum premium, duration, ages, waiting period, deductible, claim coverage %, payment options, nominee required). Deactivate to hide from customers; delete only if never used.",
            "\"বিমার ধরন\" ও \"বিমার পরিকল্পনা\" পাতায় ধরন (নাম, আইকন, দাবির ধরন) ও পরিকল্পনা (কভারেজ, হার %, ন্যূনতম প্রিমিয়াম, মেয়াদ, বয়স, অপেক্ষার সময়, ডিডাক্টিবল, কভারেজ %, কিস্তির ধরন, নমিনি) যোগ/সম্পাদনা করুন। নিষ্ক্রিয় করলে গ্রাহকরা দেখবেন না।",
            "/admin/plans", "Insurance plans", "বিমার পরিকল্পনা"),
        new("d.verification", "D", new[] { "kyc", "identity", "bank verification", "verify bank", "nominee review", "face check", "যাচাই", "ব্যাংক যাচাই" },
            "Verification menu: Identity (KYC) — view NID photos and face checks, approve or reject; Bank verification — reveal the full number (logged), check the holder name, Verify or Reject with a reason; Nominees — review nominee documents.",
            "যাচাই মেনু: পরিচয় (KYC) — এনআইডির ছবি ও মুখ যাচাই দেখে অনুমোদন/বাতিল; ব্যাংক যাচাই — পূর্ণ নম্বর দেখুন (লগ হয়), নাম মিলিয়ে কারণসহ যাচাই/বাতিল; নমিনি — নমিনির কাগজ পর্যালোচনা।",
            "/admin/identity", "Identity (KYC)", "পরিচয় (KYC)"),
        new("d.complaints", "D", new[] { "complaints", "complaint", "reply complaint", "respond", "অভিযোগ" },
            "Complaints: open a complaint, write a response and set the status (In progress, Resolved, Closed). The customer is notified and sees your reply.",
            "\"অভিযোগ\" পাতায় অভিযোগ খুলে উত্তর লিখুন ও অবস্থা (চলমান, সমাধান, বন্ধ) দিন। গ্রাহক নোটিফিকেশন পান ও উত্তর দেখেন।",
            "/admin/complaints", "Complaints", "অভিযোগ"),
        new("d.staff", "D", new[] { "agent", "agents", "claim officer", "officers", "add agent", "new officer", "commission rate", "approval limit", "staff", "এজেন্ট", "অফিসার" },
            "Agents / Claim officers: add a staff member (they get an email to set a password), edit the commission rate or approval limit, suspend or reactivate (suspended staff cannot sign in), and send a password reset link.",
            "\"এজেন্ট\" / \"ক্লেইম অফিসার\" পাতায় নতুন কর্মী যোগ (ইমেইলে পাসওয়ার্ড সেটের লিংক যায়), কমিশনের হার বা অনুমোদন সীমা পরিবর্তন, স্থগিত/পুনরায় সক্রিয় ও পাসওয়ার্ড রিসেট লিংক পাঠানো যায়।",
            "/admin/agents", "Agents", "এজেন্ট"),
        new("d.commissions", "D", new[] { "commissions", "pay agent", "pay commission", "agent payout", "কমিশন পরিশোধ" },
            "Commissions: see pending commission per agent and pay it in one batch with a payout reference; the agent is notified.",
            "\"কমিশন\" পাতায় এজেন্টভিত্তিক অপেক্ষমাণ কমিশন দেখে রেফারেন্সসহ একসাথে পরিশোধ করুন; এজেন্ট নোটিফিকেশন পান।",
            "/admin/commissions", "Commissions", "কমিশন"),
        new("d.reports", "D", new[] { "report", "reports", "export", "pdf", "csv", "revenue", "রিপোর্ট", "আয়" },
            "Reports: choose one of 10 reports (customers, policies, premiums, payments, claims, claim decisions, agents, commissions, monthly and yearly revenue) and a date range → chart, totals and table → \"Export PDF\" or \"Export CSV\".",
            "\"রিপোর্ট\" পাতায় ১০টি রিপোর্টের একটি (গ্রাহক, পলিসি, প্রিমিয়াম, পেমেন্ট, দাবি, সিদ্ধান্ত, এজেন্ট, কমিশন, মাসিক ও বার্ষিক আয়) ও সময়কাল বাছুন → চার্ট, মোট ও টেবিল → PDF বা CSV এক্সপোর্ট।",
            "/admin/reports", "Reports", "রিপোর্ট"),
        new("d.audit", "D", new[] { "audit", "audit log", "logs", "history", "who did", "activity", "অডিট", "লগ" },
            "Audit logs record every important action with user, role, time, IP and device. Filter by action or date to see who approved, changed or viewed what.",
            "\"অডিট লগ\" পাতায় প্রতিটি গুরুত্বপূর্ণ কাজের ব্যবহারকারী, ভূমিকা, সময়, IP ও ডিভাইস থাকে। কাজ বা তারিখ দিয়ে খুঁজুন।",
            "/admin/audit-logs", "Audit logs", "অডিট লগ"),
        new("d.settings", "D", new[] { "settings", "system settings", "discount", "grace", "reminder", "support phone", "admin users", "add admin", "super admin", "সেটিংস", "প্রশাসক যোগ" },
            "System settings (super admin only): discounts, age loading, reminder days, renewal window, KYC rules, face-match threshold, email notifications and support contacts. Admin users (super admin only): add admins, change roles, deactivate (not yourself).",
            "\"সিস্টেম সেটিংস\" (শুধু সুপার অ্যাডমিন): ছাড়, বয়সভিত্তিক বৃদ্ধি, রিমাইন্ডার, নবায়নের সময়, KYC নিয়ম, মুখ মেলানোর সীমা, ইমেইল ও সাপোর্টের তথ্য। \"প্রশাসক ব্যবহারকারী\": প্রশাসক যোগ, ভূমিকা পরিবর্তন, নিষ্ক্রিয় করা।",
            "/admin/settings", "System settings", "সিস্টেম সেটিংস"),
    };

    /// <summary>Best topic for this role, with its score (0 = none).</summary>
    public static (GuideTopic? Topic, int Score) Match(string text, string role)
    {
        var letter = Letter(role);
        GuideTopic? best = null;
        var bestScore = 0;
        foreach (var t in Topics)
        {
            if (!t.Roles.Contains(letter)) continue;
            var score = AssistantService.KeywordScore(text, t.Words);
            if (score > bestScore) { bestScore = score; best = t; }
        }
        return (best, bestScore);
    }

    /// <summary>Path for this role (e.g. "/profile" → "/agent/profile").</summary>
    public static string? LinkFor(GuideTopic t, string role) => t.Link switch
    {
        null => null,
        "/profile" or "/notifications" => (Letter(role) switch { 'C' => "/app", 'A' => "/agent", 'O' => "/officer", 'D' => "/admin", _ => null }) is { } b ? b + t.Link : null,
        _ => t.Link
    };

    /// <summary>The guide for one role, as text for the AI.</summary>
    public static string PromptFor(string role)
    {
        var letter = Letter(role);
        return string.Join("\n", Topics.Where(t => t.Roles.Contains(letter) && t.En.Length > 0)
            .Select(t => $"- {t.En}" + (LinkFor(t, role) is { } link ? $" (page: {link})" : "")));
    }
}

using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Data;
using SmartPension.Api.DTOs;
using SmartPension.Api.Models;

namespace SmartPension.Api.Services;

/// <summary>
/// Insurance assistant (Bangla + English).
/// - Rule-based engine: answers from live data (policies, premiums, claims) for signed-in customers, and gives guidance
///   (registration, claim submission, eligibility, premiums) to everyone.
/// - When an AI is configured (Ai:Provider = Gemini, Groq or OpenAI plus its ApiKey) the AI writes the answer, limited to
///   insurance topics, using a short account summary (amounts and statuses only, no NID or account numbers).
/// </summary>
public class AssistantService(AppDbContext db, SettingsService settings, IChatAi ai)
{
    public const string Engine = "rule-based";

    /// <summary>
    /// Keywords per topic in English, Bangla and Banglish (Bangla written in English letters). The topic with the most
    /// specific match wins (longer phrases count more), so "how to add bank account" beats the plain word "account".
    /// </summary>
    private static readonly (string Intent, string[] Words)[] Intents =
    {
        ("greeting", new[] { "hello", "hi", "hey", "assalam", "salam", "good morning", "good evening", "হ্যালো", "আসসালামু", "সালাম", "নমস্কার" }),
        ("thanks", new[] { "thank", "thanks", "dhonnobad", "dhonyobad", "ধন্যবাদ" }),
        ("register", new[] { "register", "registration", "sign up", "signup", "create account", "open account", "new account", "new customer",
            "account khulbo", "account khulte", "account kholar", "নিবন্ধন", "রেজিস্ট্রেশন", "অ্যাকাউন্ট খুল", "নতুন অ্যাকাউন্ট" }),
        ("login", new[] { "login", "log in", "sign in", "signin", "otp", "code", "pension id", "cannot login", "can't login", "login korbo",
            "login hocche na", "লগইন", "ওটিপি", "কোড", "পেনশন আইডি", "সাইন ইন" }),
        ("password", new[] { "password", "forgot", "locked", "lock", "pass", "পাসওয়ার্ড", "লক" }),
        ("apply", new[] { "apply", "buy", "purchase", "get a policy", "take a policy", "new policy", "start a policy", "kinbo", "kinte", "nibo",
            "nite chai", "korte chai", "kinte chai", "policy kinbo", "policy nibo", "policy nite", "aplay", "আবেদন", "কিনব", "কিনতে", "নিতে চাই", "নতুন পলিসি" }),
        ("eligibility", new[] { "eligible", "eligibility", "waiting period", "can i claim", "jogyo", "যোগ্য", "যোগ্যতা", "অপেক্ষার সময়" }),
        ("claimHow", new[] { "how to claim", "submit claim", "submit a claim", "file a claim", "make a claim", "claim process", "new claim",
            "claim korbo", "claim kivabe", "dabi korbo", "দাবি করব", "দাবি জমা", "জমা দেব", "জমা দিব", "জমা দিতে", "ক্লেইম করব", "কিভাবে দাবি", "কীভাবে দাবি" }),
        ("claim", new[] { "claim", "claims", "payout", "claim status", "claim money", "claim er taka", "kobe pabo", "when will i get",
            "dabi", "দাবি", "ক্লেইম", "দাবির টাকা", "কবে পাব" }),
        ("due", new[] { "due", "next payment", "next premium", "upcoming", "when pay", "kobe", "kokhon", "porer kisti", "পরবর্তী", "কবে", "বকেয়া", "শেষ তারিখ" }),
        ("premium", new[] { "premium", "pay", "payment", "installment", "instalment", "late fee", "fine", "bkash", "nagad", "rocket", "card",
            "kisti", "taka dibo", "প্রিমিয়াম", "কিস্তি", "পেমেন্ট", "পরিশোধ", "বিলম্ব ফি", "বিকাশ", "নগদ" }),
        ("renew", new[] { "renew", "renewal", "expire", "expiry", "expired", "noboyon", "নবায়ন", "মেয়াদ" }),
        ("cancel", new[] { "cancel", "close policy", "stop policy", "batil", "বাতিল" }),
        ("statement", new[] { "statement", "receipt", "invoice", "certificate", "download", "pdf", "document", "history", "roshid",
            "রসিদ", "স্টেটমেন্ট", "সনদ", "ডাউনলোড", "ইতিহাস" }),
        ("policy", new[] { "my policy", "my policies", "policies", "policy", "coverage", "covered", "polisi", "পলিসি", "কভারেজ", "বিমা" }),
        ("plans", new[] { "plan", "plans", "life insurance", "health", "vehicle", "car", "property", "travel", "business", "senior", "type",
            "compare", "পরিকল্পনা", "প্ল্যান", "জীবন বিমা", "স্বাস্থ্য", "গাড়ি", "সম্পত্তি", "ভ্রমণ", "ব্যবসা" }),
        ("nominee", new[] { "nominee", "nominees", "heir", "beneficiary", "add nominee", "change nominee", "nomini", "নমিনি", "উত্তরাধিকারী", "মনোনীত" }),
        ("bank", new[] { "bank", "bank account", "add account", "add an account", "add bank", "account add", "account number", "routing",
            "where money", "account jog", "account add korbo", "ব্যাংক", "অ্যাকাউন্ট যোগ", "ব্যাংক অ্যাকাউন্ট", "অ্যাকাউন্ট নম্বর" }),
        ("kyc", new[] { "verify", "verification", "verified", "kyc", "nid", "face", "identity", "jachai", "যাচাই", "পরিচয়", "এনআইডি", "মুখ" }),
        ("pension", new[] { "pension", "pension record", "monthly pension", "retirement", "registry", "penshon", "পেনশন", "অবসর" }),
        ("profile", new[] { "profile", "address", "phone number", "mobile number", "change name", "update my", "edit my", "my details",
            "thikana", "প্রোফাইল", "ঠিকানা", "মোবাইল নম্বর", "তথ্য পরিবর্তন" }),
        ("agent", new[] { "agent", "my agent", "এজেন্ট" }),
        ("language", new[] { "language", "bangla", "bengali", "english", "font", "text size", "ভাষা", "বাংলা", "ইংরেজি" }),
        ("support", new[] { "complain", "complaint", "help", "support", "problem", "contact", "call", "hotline", "obhijog", "অভিযোগ", "সাহায্য",
            "সমস্যা", "সহায়তা", "যোগাযোগ" }),
    };

    // Broad topics lose a little and "doing" topics win a little, so "cancel my policy" means cancel, not "show my policies".
    private static readonly HashSet<string> Broad = new() { "policy", "claim", "plans", "kyc", "support", "premium" };
    private static readonly HashSet<string> Doing = new()
        { "cancel", "renew", "apply", "claimHow", "bank", "nominee", "statement", "profile", "password", "login", "eligibility", "register" };

    private static readonly char[] Separators = { ' ', ',', '.', '?', '!', ':', ';', '"', '\'', '(', ')', '/', '-', '।', '\n', '\t' };

    // Common Bangla words written in English letters ("Banglish").
    private static readonly HashSet<string> BanglishWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "ami", "amar", "amake", "apni", "apnar", "tumi", "tomar", "ki", "keno", "kivabe", "kibhabe", "kemne", "kemon", "kobe",
        "kokhon", "koto", "kotha", "kothay", "korbo", "korte", "korbe", "kori", "dibo", "dite", "dao", "den", "nibo", "nite", "pabo",
        "pai", "ache", "nai", "nei", "hobe", "hoy", "hoi", "hocche", "bolo", "bolen", "jabe", "jai", "chai", "lagbe", "taka", "theke",
        "kintu", "ebong", "naki", "ekta", "eta", "oita", "sob", "shob", "bhai", "apa", "vai", "vabe", "bhabe", "janao", "janen", "bolun",
        "assalamu", "alaikum", "salam", "dhonnobad", "accha", "thik", "ar", "er", "te", "e", "na"
    };

    /// <summary>"bn" when the question is in Bangla script or Banglish, "en" when it is English; <paramref name="fallback"/> when unclear.</summary>
    public static string DetectLanguage(string message, string fallback)
    {
        if (string.IsNullOrWhiteSpace(message)) return fallback == "en" ? "en" : "bn";
        if (message.Any(ch => ch >= '\u0980' && ch <= '\u09FF')) return "bn";
        var words = message.ToLowerInvariant().Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return fallback == "en" ? "en" : "bn";
        var banglish = words.Count(w => BanglishWords.Contains(w));
        // Short words like "e", "ar", "na" also appear in English text, so require at least one distinctive word.
        var distinctive = words.Count(w => BanglishWords.Contains(w) && w.Length >= 3);
        if (distinctive >= 1 && banglish * 3 >= words.Length) return "bn";
        if (banglish >= 1 && banglish * 2 >= words.Length) return "bn"; // short questions such as "fdr ki?"
        if (distinctive >= 2) return "bn";
        return words.Any(w => w.All(char.IsLetter)) ? "en" : (fallback == "en" ? "en" : "bn");
    }

    /// <summary>How well a message matches a keyword list (0 = not at all). Longer phrases score higher.</summary>
    internal static int KeywordScore(string text, string[] words)
    {
        var tokens = text.ToLowerInvariant().Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        var padded = " " + string.Join(' ', tokens) + " ";
        var score = 0;
        foreach (var w in words)
        {
            // Latin keywords must match whole words ("hi" must not match "this"); Bangla keywords match inside words.
            var latin = w.All(ch => ch < 128);
            var hit = latin ? padded.Contains(" " + w + " ") || (w.Length >= 6 && padded.Contains(" " + w)) : padded.Contains(w);
            if (!hit && latin && w.Length >= 5 && !w.Contains(' ')) hit = tokens.Any(t => Math.Abs(t.Length - w.Length) <= 1 && Distance(t, w) <= 1);
            if (hit) score = Math.Max(score, w.Length + (w.Contains(' ') ? 4 : 0));
        }
        return score;
    }

    private static (string Intent, int Score) Detect(string text)
    {
        string best = "unknown";
        var bestScore = 0;
        foreach (var (intent, words) in Intents)
        {
            var score = KeywordScore(text, words);
            if (score == 0) continue;
            if (Broad.Contains(intent)) score -= 4;
            else if (Doing.Contains(intent)) score += 4;
            if (score > bestScore) { bestScore = score; best = intent; }
        }
        return (best, bestScore);
    }

    /// <summary>Edit distance, so small spelling mistakes ("premum", "nomine") still match.</summary>
    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length];
    }

    /// <param name="role">Customer, Agent, ClaimOfficer, Admin / SuperAdmin, or <see cref="AppGuide.Visitor"/> when not signed in.</param>
    public async Task<AssistantReply> ReplyAsync(string? userId, string role, string message, string lang)
    {
        var bn = lang == "bn";
        var isCustomer = role == Roles.Customer;
        var isStaff = AppGuide.Letter(role) is 'A' or 'O' or 'D';
        var customer = isCustomer && userId != null
            ? await db.Customers.Include(c => c.BankAccounts).FirstOrDefaultAsync(c => c.UserId == userId) : null;

        var rule = isStaff
            ? await StaffRuleReplyAsync(userId, role, message, bn)
            : await RuleReplyAsync(customer, role, message, lang);
        if (!ai.IsConfigured) return rule;

        var context = isStaff
            ? await WorkSummaryAsync(userId, role, false)
            : customer != null ? await BuildAccountContextAsync(customer) : "- The user is not signed in (visitor): give general guidance and explain how to sign in.";
        var plans = await PlanContextAsync();
        var answer = await ai.GenerateAsync(SystemPrompt(bn, role, context, plans), message.Trim());
        if (answer == null) return rule; // AI unavailable: keep the rule-based answer

        return new AssistantReply(answer, rule.Intent, rule.Actions, ai.Name);
    }

    private static string RoleName(string role) => AppGuide.Letter(role) switch
    {
        'C' => "a customer (pensioner)", 'A' => "an insurance agent", 'O' => "a claim officer", 'D' => "an administrator", _ => "a visitor who is not signed in"
    };

    private static string SystemPrompt(bool bn, string role, string context, string plans) => $"""
        You are the assistant inside "Smart Pension Management System", an insurance app in Bangladesh.
        The person you are talking to is {RoleName(role)}.

        SCOPE: Answer whatever the user asks, as a knowledgeable and friendly general assistant. You are especially expert in:
        (1) insurance (life, health, vehicle, property, travel, business; coverage, premiums, claims, nominees, regulation);
        (2) the banking and financial industry, especially in Bangladesh: account types, FDR/DPS and savings schemes, loans,
        EMI and interest calculations, cards, BEFTN / NPSB / RTGS transfers, mobile financial services (bKash, Nagad, Rocket),
        Islamic banking, credit reports (CIB), bancassurance, digital banking, fraud prevention, and how banks and insurers
        work; give general, educational information and worked examples, and say that exact rates, fees and limits vary by
        bank and change over time (check the bank or Bangladesh Bank for current figures);
        (3) EVERY feature of this app for this person's role (see APP GUIDE): what each page does and step by step how to use
        it, plus what is waiting for them.
        Questions on any other topic are welcome too: answer them helpfully. Only refuse requests that are clearly harmful or
        illegal (for example fraud, hacking or stealing money). Personal financial or legal decisions: explain the options and
        trade-offs, and suggest confirming with a licensed adviser for big decisions.
        For app pages, only explain features this role can use; if they ask about another role's page, say who can do it.

        STYLE: {(bn ? "Reply in Bangla (Bengali script): the user asked in Bangla or Banglish. Keep terms people use in Bangladesh (FDR, DPS, EMI, BEFTN, NID, OTP, bKash) as they are." : "Reply in simple English: the user asked in English. If they ask for Bangla, switch to Bangla.")} Be clear and
        polite; keep simple answers short and give fuller answers (with a numbered list or a small example) when the question needs it.
        Use only the facts below for questions about the user's own account or work; never invent amounts, dates, numbers,
        page names or buttons that are not in the APP GUIDE.
        Never ask for or repeat passwords, OTPs, PINs, card numbers or full account numbers. You cannot make payments or
        approve claims yourself; tell the user which page to open and which button to press instead. Medical or legal
        decisions: give general information only. For steps, use a short numbered list.
        Amounts are in Bangladeshi Taka (BDT, ৳).

        HOW THE APP WORKS:
        - Sign-in for customers (pensioners): on the sign-in page choose "Pension ID", enter Pension ID, NID number and date of
          birth exactly as in the pensioner registry, then the 6-digit code sent to the registry mobile. The first sign-in opens
          the account automatically from the registry with identity already verified. No separate registration is needed.
          Agents, claim officers and admins sign in with email and password.
        - Bank account (for claim money): Bank accounts → Add account → bank, branch, account holder name (same as profile),
          account number, routing number → an admin verifies it. Nominees: Nominees → Add nominee (shares total 100%).
        - Profile: update address and mobile on the Profile page; a password can be set there (optional).
        - Applying: Browse plans → compare → Apply. An admin reviews the application. After approval the customer pays the
          first premium (bKash, Nagad, Rocket or card in the sandbox) and the policy becomes Active.
        - Premiums: monthly, quarterly (discount) or yearly (bigger discount). A late fee applies after the due date. If a
          premium stays unpaid beyond the plan's grace period the policy lapses; paying the overdue premium reinstates it.
        - Claims: only on Active policies, for incidents inside the policy period and after the plan's waiting period, with
          no overdue premium and a verified identity. Choose the policy, claim type, incident date, amount and a verified bank
          account, then upload supporting documents (PDF or photos). A claim officer verifies it; small claims are approved by
          the officer, larger ones by an admin. Payable = (claimed amount, up to remaining coverage) × claim coverage % − deductible.
          Approved money is sent to the verified bank account.
        - Renewal opens before expiry and gives a loyalty discount.

        APP GUIDE FOR THIS ROLE:
        {AppGuide.PromptFor(role)}

        PLANS ON OFFER:
        {plans}

        LIVE FACTS FOR THIS USER:
        {context}
        """;

    private async Task<string> PlanContextAsync()
    {
        var plans = await db.InsurancePlans.Include(p => p.InsuranceType).Where(p => p.IsActive && p.InsuranceType!.IsActive)
            .OrderBy(p => p.InsuranceType!.SortOrder).Take(30).ToListAsync();
        var sb = new StringBuilder();
        foreach (var p in plans)
            sb.AppendLine($"- {p.InsuranceType!.Name}: {p.Name} — coverage BDT {p.MinCoverage:N0}–{p.MaxCoverage:N0}, {p.DurationMonths} months, ages {p.MinAge}–{p.MaxAge}, waiting {p.WaitingPeriodDays} days, deductible BDT {p.Deductible:N0}, pays {p.ClaimCoveragePercent:0}% of eligible loss");
        return sb.Length == 0 ? "- (no plans configured)" : sb.ToString();
    }

    private async Task<string> BuildAccountContextAsync(Customer c)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"- Customer status: {c.Status}; identity (KYC): {c.KycStatus}");
        sb.AppendLine($"- Bank accounts: {c.BankAccounts.Count(b => !b.IsDeleted)} ({c.BankAccounts.Count(b => !b.IsDeleted && b.Status == VerificationStatus.Verified)} verified)");
        var policies = await db.Policies.Include(p => p.InsurancePlan).Where(p => p.CustomerId == c.Id)
            .OrderByDescending(p => p.AppliedAt).Take(10).ToListAsync();
        if (policies.Count == 0) sb.AppendLine("- Policies: none yet");
        foreach (var p in policies)
            sb.AppendLine($"- Policy {p.PolicyNumber}: {p.InsurancePlan!.Name}, {p.Status}, coverage BDT {p.CoverageAmount:N0}, {p.PaymentFrequency} instalment BDT {p.InstallmentAmount:N2}"
                + (p.StartDate.HasValue ? $", period {p.StartDate:yyyy-MM-dd} to {p.EndDate:yyyy-MM-dd}" : ""));
        var now = DateTime.UtcNow;
        var due = await db.PremiumPayments.Include(x => x.Policy).ThenInclude(x => x!.InsurancePlan)
            .Where(x => x.Policy!.CustomerId == c.Id && (x.Status == PremiumStatus.Pending || x.Status == PremiumStatus.Overdue)
                && (x.Policy.Status == PolicyStatus.Active || x.Policy.Status == PolicyStatus.Approved || x.Policy.Status == PolicyStatus.Lapsed))
            .OrderBy(x => x.DueDate).Take(5).ToListAsync();
        if (due.Count == 0) sb.AppendLine("- Upcoming premiums: none");
        foreach (var x in due)
            sb.AppendLine($"- Premium {x.Policy!.PolicyNumber} #{x.InstallmentNumber}: due {x.DueDate:yyyy-MM-dd}, BDT {x.Amount + PolicyService.LateFeeFor(x, x.Policy.InsurancePlan!, now):N2}, {x.Status}");
        var claims = await db.Claims.Include(x => x.Policy).Where(x => x.CustomerId == c.Id).OrderByDescending(x => x.SubmittedAt).Take(5).ToListAsync();
        if (claims.Count == 0) sb.AppendLine("- Claims: none");
        foreach (var x in claims)
            sb.AppendLine($"- Claim {x.ClaimNumber} on {x.Policy!.PolicyNumber}: {x.Category}, claimed BDT {x.ClaimAmount:N2}, {x.Status}"
                + (x.ApprovedAmount.HasValue ? $", approved BDT {x.ApprovedAmount:N2}" : "")
                + (x.Status == ClaimStatus.Rejected && x.DecisionReason != null ? $" (reason: {x.DecisionReason})" : ""));
        var nominees = await db.Nominees.Where(n => n.CustomerId == c.Id && !n.IsDeleted).ToListAsync();
        sb.AppendLine($"- Nominees: {nominees.Count}, total share {nominees.Sum(n => n.SharePercentage):0.##}%");
        sb.AppendLine($"- Today: {now:yyyy-MM-dd}");
        return sb.ToString();
    }

    private async Task<AssistantReply> RuleReplyAsync(Customer? c, string role, string message, string lang)
    {
        var bn = lang == "bn";
        var text = message.Trim().ToLowerInvariant();
        var (intent, intentScore) = Detect(text);

        // A more specific how-to from the app guide wins over the general insurance topics.
        var (topic, topicScore) = AppGuide.Match(text, role);
        if (topic != null && topic.En.Length > 0 && (intent == "unknown" || topicScore > intentScore))
            return GuideReply(topic, role, bn);
        var bnCulture = new CultureInfo("bn-BD");
        string Money(decimal v) => bn ? "৳" + v.ToString("N2", bnCulture) : "BDT " + v.ToString("N2", CultureInfo.InvariantCulture);
        string Date(DateTime d) => bn ? d.ToString("d MMMM yyyy", bnCulture) : d.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
        var actions = new List<AssistantAction>();
        void Act(string en, string bnLabel, string to) => actions.Add(new AssistantAction(bn ? bnLabel : en, to));
        string reply;

        switch (intent)
        {
            case "greeting":
                reply = bn
                    ? $"আসসালামু আলাইকুম{(c != null ? ", " + (c.FullNameBn ?? c.FullName) : "")}! আমি আপনার বিমা সহকারী। পলিসি, প্রিমিয়াম, দাবি, নমিনি বা নিবন্ধন সম্পর্কে জিজ্ঞাসা করুন।"
                    : $"Hello{(c != null ? ", " + c.FullName : "")}! I'm your insurance assistant. Ask me about policies, premiums, claims, nominees or registration.";
                break;

            case "register":
            case "login":
                if (c != null && intent == "register")
                {
                    reply = bn
                        ? "আপনার অ্যাকাউন্ট ইতিমধ্যে খোলা আছে। দাবির টাকা পেতে ব্যাংক অ্যাকাউন্ট যোগ করতে চাইলে \"ব্যাংক অ্যাকাউন্ট\" → \"অ্যাকাউন্ট যোগ করুন\" চাপুন।"
                        : "Your account is already open. To add a bank account for claim money, open Bank accounts → Add account.";
                    Act("Bank accounts", "ব্যাংক অ্যাকাউন্ট", "/app/bank-accounts");
                    break;
                }
                reply = bn
                    ? "আলাদা নিবন্ধন লাগে না। লগইন পাতায় \"পেনশন আইডি\" বেছে নিন → পেনশন আইডি, এনআইডি নম্বর ও জন্মতারিখ দিন (পেনশন তালিকায় যেভাবে আছে) → আপনার মোবাইলে আসা ৬ সংখ্যার কোড দিন। প্রথমবার লগইনে তালিকার তথ্য দিয়ে অ্যাকাউন্ট নিজে থেকেই খুলে যায় এবং পরিচয় যাচাই হয়ে যায়। কোড ৫ মিনিট কার্যকর; কাউকে কোড বলবেন না।"
                    : "No separate registration is needed. On the sign-in page choose \"Pension ID\" → enter your Pension ID, NID number and date of birth (as in the pension registry) → enter the 6-digit code sent to your mobile. On your first sign-in the account opens automatically from the registry with your identity already verified. The code works for 5 minutes; never share it.";
                if (c == null) Act("Sign in", "লগইন", "/login");
                else Act("My profile", "আমার প্রোফাইল", "/app/profile");
                break;

            case "thanks":
                reply = bn ? "আপনাকেও ধন্যবাদ! আর কিছু জানতে চাইলে জিজ্ঞাসা করুন।" : "You're welcome! Ask me anything else about your insurance.";
                break;

            case "apply":
            {
                var age = c != null ? AgeOn(c.DateOfBirth, DateTime.UtcNow) : (int?)null;
                var plans = await db.InsurancePlans.Include(p => p.InsuranceType)
                    .Where(p => p.IsActive && p.InsuranceType!.IsActive && (age == null || (p.MinAge <= age && p.MaxAge >= age)))
                    .OrderBy(p => p.InsuranceType!.SortOrder).Take(5).ToListAsync();
                reply = bn
                    ? "পলিসি নিতে: \"পরিকল্পনা দেখুন\" → একটি পরিকল্পনা বাছুন (চাইলে তুলনা করুন) → \"আবেদন\" → কভারেজ ও কিস্তির ধরন দিন → জমা দিন। প্রশাসক অনুমোদন দিলে প্রথম প্রিমিয়াম দিন, তখন পলিসি সক্রিয় হবে।"
                    : "To get a policy: Browse plans → pick a plan (compare if you like) → Apply → choose the coverage and how often to pay → submit. After an admin approves it, pay the first premium and the policy becomes active.";
                if (plans.Count > 0)
                    reply += (bn ? (age != null ? $" আপনার বয়সে ({age}) নেওয়া যায়: " : " যেমন: ") : (age != null ? $" Plans open at your age ({age}): " : " For example: "))
                        + string.Join(", ", plans.Select(p => bn ? p.NameBn ?? p.Name : p.Name)) + ".";
                Act("Browse plans", "পরিকল্পনা দেখুন", c != null ? "/app/plans" : "/plans");
                break;
            }

            case "statement":
                reply = bn
                    ? "\"স্টেটমেন্ট\" পাতায় সময়কাল বেছে আপনার সব পেমেন্ট ও দাবির হিসাব PDF আকারে ডাউনলোড করুন। প্রতিটি পরিশোধিত প্রিমিয়ামের রসিদ ও ইনভয়েস \"প্রিমিয়াম\" পাতায় আর পলিসির সনদ পলিসির পাতায় পাবেন।"
                    : "On Statements, choose a period and download a PDF of all your payments and claims. Each paid premium has a receipt and invoice on the Premiums page, and the policy certificate is on the policy page.";
                Act("Statements", "স্টেটমেন্ট", c != null ? "/app/statements" : "/login");
                if (c != null) Act("Premiums", "প্রিমিয়াম", "/app/premiums");
                break;

            case "pension":
            {
                var rec = c?.PensionId == null ? null : await db.PensionRecords.FirstOrDefaultAsync(r => r.PensionId == c.PensionId);
                reply = rec == null
                    ? (bn ? "পেনশনভোগীরা পেনশন আইডি, এনআইডি ও জন্মতারিখ দিয়ে লগইন করেন; তথ্য পেনশন তালিকা থেকে নেওয়া হয়।"
                          : "Pensioners sign in with Pension ID, NID and date of birth; their details come from the pensioner registry.")
                    : bn
                        ? $"আপনার পেনশন রেকর্ড: {rec.PensionId}, {rec.FormerOrganization} ({rec.Designation}), অবসর {Date(rec.RetirementDate)}, মাসিক পেনশন {Money(rec.MonthlyPensionAmount)}। তথ্য ভুল থাকলে পেনশন অফিসে যোগাযোগ করুন।"
                        : $"Your pension record: {rec.PensionId}, {rec.FormerOrganization} ({rec.Designation}), retired {Date(rec.RetirementDate)}, monthly pension {Money(rec.MonthlyPensionAmount)}. If anything is wrong, please contact the pension office.";
                Act("My profile", "আমার প্রোফাইল", c != null ? "/app/profile" : "/login");
                break;
            }

            case "profile":
                reply = bn
                    ? "\"প্রোফাইল\" পাতায় ঠিকানা ও মোবাইল নম্বর হালনাগাদ করুন। নাম, এনআইডি ও জন্মতারিখ পেনশন তালিকা থেকে নেওয়া, তাই সেগুলো বদলাতে পেনশন অফিসে যোগাযোগ করুন। সেখানে চাইলে একটি পাসওয়ার্ডও সেট করতে পারেন।"
                    : "Update your address and mobile number on the Profile page. Name, NID and date of birth come from the pension registry, so contact the pension office to change them. You can also set a password there (optional).";
                Act("My profile", "আমার প্রোফাইল", c != null ? "/app/profile" : "/login");
                break;

            case "agent":
                if (c?.AgentId is int agentId && await db.Agents.FirstOrDefaultAsync(a => a.Id == agentId) is { } agent)
                    reply = bn ? $"আপনার এজেন্ট {agent.FullName}, ফোন {agent.Phone} ({agent.Region})। পলিসি বা নবায়ন নিয়ে তাকে ফোন করতে পারেন।"
                               : $"Your agent is {agent.FullName}, phone {agent.Phone} ({agent.Region}). You can call them about policies or renewals.";
                else
                    reply = bn ? "আপনার কোনো এজেন্ট নির্ধারিত নেই। এজেন্ট ছাড়াই অ্যাপ থেকে সব করা যায়; প্রয়োজনে গ্রাহক সেবায় যোগাযোগ করুন।"
                               : "No agent is assigned to you. You can do everything in the app yourself, or contact customer care.";
                Act("Support", "সহায়তা", c != null ? "/app/support" : "/login");
                break;

            case "language":
                reply = bn
                    ? "উপরের বারে 🌐 বোতাম চেপে বাংলা ও ইংরেজির মধ্যে বদলান। \"T\" বোতাম দিয়ে লেখা বড় করা যায়।"
                    : "Use the 🌐 button in the top bar to switch between Bangla and English. The \"T\" button makes the text larger.";
                break;

            case "claimHow":
                reply = bn
                    ? "দাবি জমা দিতে: \"দাবি\" পাতায় \"নতুন দাবি\" চাপুন → সক্রিয় পলিসি বাছুন → দাবির ধরন, ঘটনার তারিখ, পরিমাণ ও বিবরণ দিন → যাচাইকৃত ব্যাংক অ্যাকাউন্ট বাছুন → প্রমাণপত্র (পিডিএফ বা ছবি) আপলোড করুন। একজন ক্লেইম অফিসার যাচাই করবেন এবং আপনি প্রতিটি ধাপ দেখতে পাবেন।"
                    : "To submit a claim: open Claims → New claim → choose an active policy → enter the claim type, incident date, amount and what happened → choose a verified bank account → upload supporting documents (PDF or photos). A claim officer checks it and you can track every step.";
                Act("Submit a claim", "দাবি জমা দিন", c != null ? "/app/claims/new" : "/login");
                break;

            case "eligibility":
                reply = bn
                    ? "দাবির যোগ্যতা: পলিসি সক্রিয় থাকতে হবে, ঘটনা পলিসির মেয়াদের মধ্যে ও অপেক্ষার সময়ের পরে হতে হবে, কোনো বকেয়া প্রিমিয়াম থাকা যাবে না, পরিচয় যাচাই সম্পন্ন থাকতে হবে এবং দাবির পরিমাণ অবশিষ্ট কভারেজের বেশি হতে পারবে না। প্রদেয় অর্থ = দাবিকৃত অর্থ × কভারেজ % − ডিডাক্টিবল।"
                    : "Claim eligibility: the policy must be active, the incident must be inside the policy period and after the plan's waiting period, no premium may be overdue, your identity must be verified, and the amount cannot exceed the remaining coverage. Payable = claimed amount × claim coverage % − deductible.";
                if (c != null)
                {
                    var active = await db.Policies.Include(p => p.InsurancePlan).Where(p => p.CustomerId == c.Id && p.Status == PolicyStatus.Active).ToListAsync();
                    if (active.Count == 0)
                        reply += bn ? " আপনার এখন কোনো সক্রিয় পলিসি নেই।" : " You have no active policy right now.";
                    else
                        foreach (var p in active.Take(3))
                        {
                            var from = p.StartDate!.Value.AddDays(p.InsurancePlan!.WaitingPeriodDays);
                            reply += bn ? $" {p.PolicyNumber}: {Date(from)} থেকে ঘটনার দাবি করা যাবে।" : $" {p.PolicyNumber}: incidents from {Date(from)} can be claimed.";
                        }
                    if (c.KycStatus != VerificationStatus.Verified)
                        reply += bn ? " আপনার পরিচয় যাচাই এখনও সম্পন্ন হয়নি।" : " Your identity is not verified yet.";
                }
                Act("Claims", "দাবি", c != null ? "/app/claims" : "/login");
                break;

            case "claim":
                if (c == null) goto case "claimHow";
                {
                    var claims = await db.Claims.Where(x => x.CustomerId == c.Id).OrderByDescending(x => x.SubmittedAt).Take(3).ToListAsync();
                    if (claims.Count == 0)
                        reply = bn ? "আপনার কোনো দাবি নেই। নতুন দাবি জমা দিতে \"দাবি\" পাতায় যান।" : "You have no claims yet. Open the Claims page to submit one.";
                    else
                        reply = (bn ? "আপনার সাম্প্রতিক দাবি: " : "Your recent claims: ") + string.Join("; ", claims.Select(x =>
                            $"{x.ClaimNumber} – {Money(x.ClaimAmount)} – {StatusText(x.Status.ToString(), bn)}"
                            + (x.ApprovedAmount.HasValue ? (bn ? $" (অনুমোদিত {Money(x.ApprovedAmount.Value)})" : $" (approved {Money(x.ApprovedAmount.Value)})") : ""))) + ".";
                }
                Act("My claims", "আমার দাবি", "/app/claims");
                break;

            case "due":
            case "premium":
                if (c == null)
                {
                    reply = bn
                        ? "প্রিমিয়াম মাসিক, ত্রৈমাসিক (ছাড়সহ) বা বার্ষিক (বেশি ছাড়) পরিশোধ করা যায়। বিকাশ, নগদ, রকেট বা কার্ডে অনলাইনে পরিশোধ করা যায়। শেষ তারিখের পরে বিলম্ব ফি যোগ হয়।"
                        : "Premiums can be paid monthly, quarterly (with a discount) or yearly (bigger discount) by bKash, Nagad, Rocket or card. A late fee applies after the due date.";
                    Act("Browse plans", "পরিকল্পনা দেখুন", "/plans");
                    break;
                }
                {
                    var now = DateTime.UtcNow;
                    var next = await db.PremiumPayments.Include(x => x.Policy).ThenInclude(x => x!.InsurancePlan)
                        .Where(x => x.Policy!.CustomerId == c.Id && (x.Status == PremiumStatus.Pending || x.Status == PremiumStatus.Overdue)
                            && (x.Policy.Status == PolicyStatus.Active || x.Policy.Status == PolicyStatus.Approved || x.Policy.Status == PolicyStatus.Lapsed))
                        .OrderBy(x => x.DueDate).FirstOrDefaultAsync();
                    var overdue = await db.PremiumPayments.CountAsync(x => x.Policy!.CustomerId == c.Id && x.Status == PremiumStatus.Overdue);
                    if (next == null)
                        reply = bn ? "আপনার কোনো বকেয়া বা আসন্ন প্রিমিয়াম নেই।" : "You have no upcoming or unpaid premiums.";
                    else
                    {
                        var amount = next.Amount + PolicyService.LateFeeFor(next, next.Policy!.InsurancePlan!, now);
                        reply = bn
                            ? $"পরবর্তী প্রিমিয়াম: {next.Policy.PolicyNumber}, কিস্তি {next.InstallmentNumber}, {Money(amount)}, শেষ তারিখ {Date(next.DueDate)}।"
                            : $"Your next premium: {next.Policy.PolicyNumber}, instalment {next.InstallmentNumber}, {Money(amount)}, due {Date(next.DueDate)}.";
                        if (overdue > 0) reply += bn ? $" {overdue}টি প্রিমিয়াম বকেয়া আছে — বিলম্ব ফি প্রযোজ্য।" : $" {overdue} premium(s) are overdue — a late fee applies.";
                    }
                }
                Act("Pay premiums", "প্রিমিয়াম দিন", "/app/premiums");
                break;

            case "renew":
                reply = bn
                    ? "মেয়াদ শেষ হওয়ার আগে \"আমার পলিসি\" থেকে নবায়ন করা যায় এবং নবায়নে লয়্যালটি ছাড় পাওয়া যায়। মেয়াদ শেষের আগে আমরা আপনাকে মনে করিয়ে দেব।"
                    : "You can renew from My policies shortly before the policy ends, with a loyalty discount. We remind you before expiry.";
                if (c != null)
                {
                    var soon = await db.Policies.Where(p => p.CustomerId == c.Id && p.Status == PolicyStatus.Active && !p.IsRenewed)
                        .OrderBy(p => p.EndDate).FirstOrDefaultAsync();
                    if (soon?.EndDate != null)
                        reply += bn ? $" {soon.PolicyNumber}-এর মেয়াদ শেষ হবে {Date(soon.EndDate.Value)}।" : $" {soon.PolicyNumber} ends on {Date(soon.EndDate.Value)}.";
                }
                Act("My policies", "আমার পলিসি", c != null ? "/app/policies" : "/login");
                break;

            case "cancel":
                reply = bn
                    ? "পলিসি বাতিল করতে \"আমার পলিসি\" থেকে পলিসিটি খুলে \"বাতিল\" চাপুন এবং কারণ লিখুন। চলমান দাবি থাকলে বাতিল করা যায় না। অপরিশোধিত কিস্তিগুলো বাতিল হয়ে যাবে।"
                    : "To cancel, open the policy in My policies, choose Cancel and give a reason. A policy with a claim in progress cannot be cancelled. Unpaid instalments are cancelled too.";
                Act("My policies", "আমার পলিসি", c != null ? "/app/policies" : "/login");
                break;

            case "policy":
                if (c == null) goto case "plans";
                {
                    var policies = await db.Policies.Include(p => p.InsurancePlan).Where(p => p.CustomerId == c.Id)
                        .OrderByDescending(p => p.AppliedAt).Take(4).ToListAsync();
                    reply = policies.Count == 0
                        ? (bn ? "আপনার এখনও কোনো পলিসি নেই। \"পরিকল্পনা দেখুন\" থেকে আবেদন করুন।" : "You don't have any policy yet. Browse plans to apply.")
                        : (bn ? "আপনার পলিসি: " : "Your policies: ") + string.Join("; ", policies.Select(p =>
                            $"{p.PolicyNumber} ({p.InsurancePlan!.Name}) – {StatusText(p.Status.ToString(), bn)}, " +
                            (bn ? $"কভারেজ {Money(p.CoverageAmount)}" : $"coverage {Money(p.CoverageAmount)}") +
                            (p.EndDate.HasValue ? (bn ? $", মেয়াদ {Date(p.EndDate.Value)} পর্যন্ত" : $", until {Date(p.EndDate.Value)}") : ""))) + ".";
                }
                Act("My policies", "আমার পলিসি", "/app/policies");
                break;

            case "plans":
            {
                var types = await db.InsuranceTypes.Where(t => t.IsActive).OrderBy(t => t.SortOrder).ToListAsync();
                var names = string.Join(", ", types.Select(t => bn ? t.NameBn ?? t.Name : t.Name));
                reply = bn
                    ? $"আমাদের বিমার ধরন: {names}। প্রতিটি পরিকল্পনায় কভারেজ, প্রিমিয়াম, মেয়াদ, যোগ্যতা ও বাদ পড়া বিষয় দেখানো আছে; দুই-তিনটি পরিকল্পনা তুলনাও করতে পারবেন।"
                    : $"We offer: {names}. Each plan shows its coverage, premium, duration, eligibility and exclusions, and you can compare plans side by side.";
                Act("Browse plans", "পরিকল্পনা দেখুন", c != null ? "/app/plans" : "/plans");
                break;
            }

            case "nominee":
                if (c == null)
                    reply = bn ? "নমিনি হলেন যিনি জীবন বিমার অর্থ পাবেন। লগইন করে \"নমিনি\" পাতায় নাম, সম্পর্ক ও অংশ (%) দিয়ে যোগ করুন; মোট অংশ ১০০% হতে হবে।"
                               : "A nominee receives the life insurance benefit. After signing in, add nominees with name, relationship and share (%) on the Nominees page; shares must total 100%.";
                else
                {
                    var list = await db.Nominees.Where(n => n.CustomerId == c.Id && !n.IsDeleted).ToListAsync();
                    var share = list.Sum(n => n.SharePercentage);
                    reply = list.Count == 0
                        ? (bn ? "আপনি এখনও কোনো নমিনি যোগ করেননি। জীবন বিমার জন্য নমিনি প্রয়োজন।" : "You haven't added a nominee yet. Life insurance plans require one.")
                        : (bn ? $"আপনার {list.Count} জন নমিনি আছেন, মোট অংশ {share:0.##}%।" : $"You have {list.Count} nominee(s) with a total share of {share:0.##}%.");
                    if (list.Count > 0 && share < 100) reply += bn ? " মোট অংশ ১০০% করুন।" : " Please make the shares total 100%.";
                }
                Act("Nominees", "নমিনি", c != null ? "/app/nominees" : "/login");
                break;

            case "bank":
                if (c == null)
                    reply = bn ? "দাবির টাকা শুধু যাচাইকৃত ব্যাংক অ্যাকাউন্টে পাঠানো হয়। লগইন করে \"ব্যাংক অ্যাকাউন্ট\" পাতায় অ্যাকাউন্ট যোগ করুন।"
                               : "Claim money is only sent to a verified bank account. Sign in and add one on the Bank accounts page.";
                else
                {
                    var banks = c.BankAccounts.Where(b => !b.IsDeleted).ToList();
                    var how = bn
                        ? " ব্যাংক অ্যাকাউন্ট যোগ করতে: \"ব্যাংক অ্যাকাউন্ট\" → \"অ্যাকাউন্ট যোগ করুন\" → ব্যাংকের নাম, শাখা, অ্যাকাউন্টধারীর নাম (প্রোফাইলের নামের মতো), অ্যাকাউন্ট নম্বর ও রাউটিং নম্বর দিন → জমা দিন। প্রশাসক যাচাই করলে দাবির টাকা সেখানে যাবে।"
                        : " To add a bank account: Bank accounts → Add account → enter the bank, branch, account holder name (same as your profile name), account number and routing number → save. An admin verifies it, then claim money is sent there.";
                    reply = (banks.Count == 0
                        ? (bn ? "আপনি এখনও কোনো ব্যাংক অ্যাকাউন্ট যোগ করেননি।" : "You haven't added a bank account yet.")
                        : banks.Any(b => b.Status == VerificationStatus.Verified)
                            ? (bn ? "আপনার একটি যাচাইকৃত ব্যাংক অ্যাকাউন্ট আছে; দাবির টাকা সেখানে পাঠানো হবে।" : "You have a verified bank account; claim payouts will be sent there.")
                            : (bn ? "আপনার ব্যাংক অ্যাকাউন্ট যাচাইয়ের অপেক্ষায় বা প্রত্যাখ্যাত।" : "Your bank account is waiting for verification or was rejected.")) + how;
                }
                Act("Bank accounts", "ব্যাংক অ্যাকাউন্ট", c != null ? "/app/bank-accounts" : "/login");
                break;

            case "kyc":
                reply = c == null
                    ? (bn ? "নিবন্ধনের পর \"পরিচয় যাচাই\" পাতায় এনআইডির দুই পাশের ছবি আপলোড করুন এবং চাইলে এআই মুখ যাচাই করুন। প্রশাসক অনুমোদন দেবেন।"
                          : "After registering, upload both sides of your NID on Identity verification and optionally run the AI face check. An admin approves it.")
                    : c.KycStatus switch
                    {
                        VerificationStatus.Verified => bn ? "আপনার পরিচয় যাচাই সম্পন্ন হয়েছে।" : "Your identity is verified.",
                        VerificationStatus.Pending => bn ? "আপনার পরিচয় যাচাই পর্যালোচনার অপেক্ষায় আছে।" : "Your identity documents are waiting for review.",
                        VerificationStatus.Rejected => bn ? $"আপনার পরিচয় যাচাই প্রত্যাখ্যাত হয়েছে: {c.KycNote}। আবার জমা দিন।" : $"Your identity verification was rejected: {c.KycNote}. Please submit again.",
                        _ => bn ? "আপনি এখনও পরিচয় যাচাইয়ের কাগজ জমা দেননি।" : "You haven't submitted identity documents yet."
                    };
                Act("Identity verification", "পরিচয় যাচাই", c != null ? "/app/identity" : "/login");
                break;

            case "support":
            {
                var phone = await settings.GetAsync(SettingKeys.SupportPhone);
                var email = await settings.GetAsync(SettingKeys.SupportEmail);
                var hours = await settings.GetAsync(SettingKeys.SupportHours);
                reply = bn
                    ? $"গ্রাহক সেবা: {(string.IsNullOrWhiteSpace(phone) ? "" : $"ফোন {phone}, ")}{(string.IsNullOrWhiteSpace(email) ? "" : $"ইমেইল {email}, ")}সময় {hours}। অ্যাপ থেকে অভিযোগও জমা দিতে পারেন এবং অবস্থা দেখতে পারেন।"
                    : $"Customer care: {(string.IsNullOrWhiteSpace(phone) ? "" : $"phone {phone}, ")}{(string.IsNullOrWhiteSpace(email) ? "" : $"email {email}, ")}hours {hours}. You can also submit a complaint in the app and track it.";
                Act("Support", "সহায়তা", c != null ? "/app/support" : "/login");
                break;
            }

            case "password":
                reply = bn
                    ? "গ্রাহকদের পাসওয়ার্ড লাগে না: পেনশন আইডি, এনআইডি, জন্মতারিখ ও মোবাইলের কোড দিয়ে লগইন করুন। চাইলে \"প্রোফাইল\" পাতায় পাসওয়ার্ড সেট করা যায়। এজেন্ট/অফিসার/প্রশাসক পাসওয়ার্ড ভুলে গেলে লগইন পাতায় \"পাসওয়ার্ড ভুলে গেছেন?\" চাপুন। কাউকে পাসওয়ার্ড বা ওটিপি বলবেন না।"
                    : "Customers don't need a password: sign in with Pension ID, NID, date of birth and the code sent to your mobile. You can set a password on the Profile page if you like. Staff who forgot a password choose \"Forgot password?\" on the sign-in page. Never share a password or OTP.";
                Act("Reset password", "পাসওয়ার্ড রিসেট", "/forgot-password");
                break;

            default:
                reply = bn
                    ? "দুঃখিত, বুঝতে পারিনি। এখন এআই চালু নেই, তাই সাধারণ প্রশ্নের উত্তর দিতে পারছি না; তবে বিমা, ব্যাংকিং (এফডিআর, ডিপিএস, ঋণ, ইএমআই, ট্রান্সফার, মোবাইল ব্যাংকিং) ও অ্যাপের প্রতিটি ফিচার নিয়ে সাহায্য করতে পারি। যেমন লিখুন: \"ব্যাংক অ্যাকাউন্ট কীভাবে যোগ করব?\" বা \"ইএমআই কীভাবে হিসাব করে?\""
                    : "Sorry, I didn't catch that. The AI is not connected right now, so I can't answer general questions; I can still help with insurance, banking (FDR, DPS, loans, EMI, transfers, mobile banking) and every feature of this app. Try \"how do I add a bank account?\" or \"how is EMI calculated?\"";
                Act("Browse plans", "পরিকল্পনা দেখুন", c != null ? "/app/plans" : "/plans");
                if (c != null) { Act("Bank accounts", "ব্যাংক অ্যাকাউন্ট", "/app/bank-accounts"); Act("Claims", "দাবি", "/app/claims"); }
                break;
        }
        return new AssistantReply(reply, intent, actions, Engine);
    }

    private static AssistantReply GuideReply(GuideTopic t, string role, bool bn)
    {
        var actions = new List<AssistantAction>();
        if (AppGuide.LinkFor(t, role) is { } link && t.LinkEn != null) actions.Add(new AssistantAction(bn ? t.LinkBn ?? t.LinkEn : t.LinkEn, link));
        return new AssistantReply(bn ? t.Bn : t.En, "guide:" + t.Key, actions, Engine);
    }

    /// <summary>Rule-based answers for agents, claim officers and admins: the app guide plus their live work queue.</summary>
    private async Task<AssistantReply> StaffRuleReplyAsync(string? userId, string role, string message, bool bn)
    {
        var text = message.Trim().ToLowerInvariant();
        var (topic, _) = AppGuide.Match(text, role);
        if (topic?.Key == "work")
        {
            var home = AppGuide.Letter(role) switch { 'A' => "/agent/dashboard", 'O' => "/officer/claims", _ => "/admin/dashboard" };
            return new AssistantReply(await WorkSummaryAsync(userId, role, bn), "guide:work",
                new[] { new AssistantAction(bn ? "খুলুন" : "Open", home) }, Engine);
        }
        if (topic != null) return GuideReply(topic, role, bn);

        var letter = AppGuide.Letter(role);
        var examples = letter switch
        {
            'A' => bn ? "\"গ্রাহক কীভাবে যোগ করব?\", \"কমিশন কবে পাব?\", \"বকেয়া প্রিমিয়াম কোথায় দেখব?\", \"রিপোর্ট এক্সপোর্ট\""
                      : "\"How do I register a customer?\", \"When is commission paid?\", \"Where are overdue premiums?\", \"Export a report\"",
            'O' => bn ? "\"দাবি কীভাবে নেব?\", \"আমার অনুমোদন সীমা\", \"প্রশাসকের কাছে কীভাবে পাঠাব?\", \"কী কাজ বাকি?\""
                      : "\"How do I take a claim?\", \"What is my approval limit?\", \"How do I send a claim to admin?\", \"What is pending?\"",
            _ => bn ? "\"আবেদন কীভাবে অনুমোদন করব?\", \"রেজিস্ট্রি ইমপোর্ট\", \"দাবির টাকা পরিশোধ\", \"কী কাজ বাকি?\""
                    : "\"How do I approve an application?\", \"Import the registry\", \"Pay a claim\", \"What is pending?\""
        };
        return new AssistantReply(bn
                ? $"দুঃখিত, বুঝতে পারিনি। এখন এআই চালু নেই, তাই সাধারণ প্রশ্নের উত্তর দিতে পারছি না। আপনার পোর্টালের যেকোনো পাতা বা ব্যাংকিং নিয়ে জিজ্ঞাসা করুন, যেমন: {examples}।"
                : $"Sorry, I didn't catch that. The AI is not connected right now, so I can't answer general questions. Ask me about any page of your portal or about banking, for example: {examples}.",
            "unknown", Array.Empty<AssistantAction>(), Engine);
    }

    /// <summary>What is waiting for this staff member right now (live counts).</summary>
    private async Task<string> WorkSummaryAsync(string? userId, string role, bool bn)
    {
        var now = DateTime.UtcNow;
        switch (AppGuide.Letter(role))
        {
            case 'A':
            {
                var agent = await db.Agents.FirstOrDefaultAsync(a => a.UserId == userId);
                if (agent == null) return bn ? "এজেন্টের তথ্য পাওয়া যায়নি।" : "Agent profile not found.";
                var customers = await db.Customers.CountAsync(c => c.AgentId == agent.Id);
                var active = await db.Policies.CountAsync(p => p.AgentId == agent.Id && p.Status == PolicyStatus.Active);
                var pendingApps = await db.Policies.CountAsync(p => p.AgentId == agent.Id && p.Status == PolicyStatus.Pending);
                var overdue = await db.PremiumPayments.CountAsync(x => x.Policy!.AgentId == agent.Id && x.Status == PremiumStatus.Overdue);
                var renewals = await db.Policies.CountAsync(p => p.AgentId == agent.Id && p.Status == PolicyStatus.Active && !p.IsRenewed
                    && p.EndDate != null && p.EndDate <= now.AddDays(30));
                var pendingCommission = await db.Commissions.Where(c => c.AgentId == agent.Id && c.Status == CommissionStatus.Pending).SumAsync(c => (decimal?)c.Amount) ?? 0;
                return bn
                    ? $"আপনার কাজ: {customers} জন গ্রাহক, {active}টি সক্রিয় পলিসি, {pendingApps}টি আবেদন অনুমোদনের অপেক্ষায়, {overdue}টি বকেয়া প্রিমিয়াম (\"প্রিমিয়াম ফলো-আপ\"), ৩০ দিনের মধ্যে {renewals}টি নবায়ন, অপেক্ষমাণ কমিশন ৳{pendingCommission:N2} (হার {agent.CommissionRatePercent:0.##}%)।"
                    : $"Your work: {customers} customers, {active} active policies, {pendingApps} applications waiting for approval, {overdue} overdue premiums (see Premium follow-up), {renewals} renewals in the next 30 days, pending commission BDT {pendingCommission:N2} (rate {agent.CommissionRatePercent:0.##}%).";
            }
            case 'O':
            {
                var officer = await db.ClaimOfficers.FirstOrDefaultAsync(o => o.UserId == userId);
                if (officer == null) return bn ? "অফিসারের তথ্য পাওয়া যায়নি।" : "Claim officer profile not found.";
                var fresh = await db.Claims.CountAsync(c => c.Status == ClaimStatus.Submitted && c.AssignedOfficerId == null);
                var mine = await db.Claims.CountAsync(c => c.AssignedOfficerId == officer.Id && (c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.UnderReview));
                var sent = await db.Claims.CountAsync(c => c.AssignedOfficerId == officer.Id && c.Status == ClaimStatus.Recommended);
                return bn
                    ? $"আপনার কাজ: {fresh}টি নতুন দাবি অফিসারের অপেক্ষায়, {mine}টি দাবি আপনার যাচাইয়ে, {sent}টি প্রশাসকের সিদ্ধান্তের অপেক্ষায়। আপনার অনুমোদন সীমা ৳{officer.ApprovalLimit:N0}; এর বেশি হলে প্রশাসকের কাছে পাঠাতে হবে।"
                    : $"Your work: {fresh} new claims waiting for an officer, {mine} claims under your review, {sent} waiting for an admin decision. Your approval limit is BDT {officer.ApprovalLimit:N0}; above it, send the claim to admin.";
            }
            default:
            {
                var apps = await db.Policies.CountAsync(p => p.Status == PolicyStatus.Pending);
                var kyc = await db.Customers.CountAsync(c => c.KycStatus == VerificationStatus.Pending);
                var banks = await db.BankAccounts.CountAsync(b => !b.IsDeleted && b.Status == VerificationStatus.Pending);
                var nominees = await db.Nominees.CountAsync(n => !n.IsDeleted && n.Status == VerificationStatus.Pending);
                var newClaims = await db.Claims.CountAsync(c => c.Status == ClaimStatus.Submitted && c.AssignedOfficerId == null);
                var recommended = await db.Claims.CountAsync(c => c.Status == ClaimStatus.Recommended);
                var payouts = await db.ClaimPayments.CountAsync(x => x.Status == ClaimPaymentStatus.Pending || x.Status == ClaimPaymentStatus.Failed);
                var complaints = await db.Complaints.CountAsync(x => x.Status == ComplaintStatus.Open || x.Status == ComplaintStatus.InProgress);
                var overdue = await db.PremiumPayments.CountAsync(x => x.Status == PremiumStatus.Overdue);
                var commission = await db.Commissions.Where(c => c.Status == CommissionStatus.Pending).SumAsync(c => (decimal?)c.Amount) ?? 0;
                return bn
                    ? $"আপনার অপেক্ষায়: {apps}টি পলিসি আবেদন, {kyc}টি পরিচয় যাচাই, {banks}টি ব্যাংক অ্যাকাউন্ট, {nominees}টি নমিনি, {newClaims}টি নতুন দাবি (অফিসার নির্ধারণ), {recommended}টি সুপারিশকৃত দাবি, {payouts}টি দাবির পরিশোধ, {complaints}টি অভিযোগ। বকেয়া প্রিমিয়াম {overdue}টি; অপেক্ষমাণ কমিশন ৳{commission:N2}।"
                    : $"Waiting for you: {apps} policy applications, {kyc} identity checks, {banks} bank accounts, {nominees} nominees, {newClaims} new claims to assign, {recommended} recommended claims to decide, {payouts} claim payouts, {complaints} open complaints. Overdue premiums: {overdue}; pending agent commission BDT {commission:N2}.";
            }
        }
    }

    private static int AgeOn(DateTime dob, DateTime on)
    {
        var age = on.Year - dob.Year;
        if (on < dob.AddYears(age)) age--;
        return age;
    }

    private static string StatusText(string status, bool bn) => !bn ? status : status switch
    {
        "Active" => "সক্রিয়", "Pending" => "অপেক্ষমাণ", "Approved" => "অনুমোদিত", "Rejected" => "প্রত্যাখ্যাত", "Expired" => "মেয়াদোত্তীর্ণ",
        "Cancelled" => "বাতিল", "Lapsed" => "স্থগিত", "Submitted" => "জমা হয়েছে", "UnderReview" => "পর্যালোচনায়",
        "Recommended" => "সুপারিশকৃত", "Paid" => "পরিশোধিত", "Withdrawn" => "প্রত্যাহার", _ => status
    };
}

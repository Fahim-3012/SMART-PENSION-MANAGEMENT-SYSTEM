using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartPension.Api.Models;
using SmartPension.Api.Services;

namespace SmartPension.Api.Data;

/// <summary>
/// Creates/migrates the database and seeds roles, default settings, the 6 insurance types with their plans and the first
/// super admin. With Seed:DemoData = true (Development) it also creates a demo agent, claim officer and customer with a policy.
/// </summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();

        if (db.Database.GetMigrations().Any())
            await db.Database.MigrateAsync();
        else
        {
            await db.Database.EnsureCreatedAsync();
            await EnsurePensionTablesAsync(db);
        }

        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));

        foreach (var (key, (value, description, group)) in SettingsService.Defaults)
            if (!await db.SystemSettings.AnyAsync(s => s.Key == key))
                db.SystemSettings.Add(new SystemSetting { Key = key, Value = value, Description = description, Group = group });
        await db.SaveChangesAsync();

        if (!await db.InsuranceTypes.AnyAsync())
        {
            SeedCatalog(db);
            await db.SaveChangesAsync();
            logger.LogInformation("Seeded 6 insurance types and their plans.");
        }

        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();

        // The first super admin is created ONLY from configuration (user-secrets / environment variables).
        var email = config["Seed:AdminEmail"];
        var password = config["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            logger.LogWarning("Seed:AdminEmail / Seed:AdminPassword not configured – no admin account was seeded.");
        else if (await users.FindByEmailAsync(email) == null)
        {
            var admin = new ApplicationUser
            {
                UserName = email, Email = email, EmailConfirmed = true, FullName = config["Seed:AdminName"] ?? "System Administrator"
            };
            var result = await users.CreateAsync(admin, password);
            if (result.Succeeded)
            {
                await users.AddToRolesAsync(admin, new[] { Roles.SuperAdmin, Roles.Admin });
                logger.LogInformation("Seeded super admin {Email}", email);
            }
            else logger.LogError("Could not seed admin: {Errors}", string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        await SeedRegistryAsync(sp, db, config, logger);
        if (config.GetValue<bool>("Seed:DemoData")) await SeedDemoAsync(db, users, logger);
    }

    /// <summary>
    /// The pension ledger and withdrawal tables were added after the first release. EnsureCreated does not add tables to a
    /// database that already exists, so they are created here when missing (same structure EF Core creates).
    /// </summary>
    private static async Task EnsurePensionTablesAsync(AppDbContext db)
    {
        // EnsureCreated leaves an existing database alone. If that database came from an older version of the app
        // (e.g. the first Smart Pension build with a Pensioners table), the tables this version needs are missing.
        var found = await db.Database.SqlQueryRaw<long>(
            "SELECT COUNT(*) AS `Value` FROM information_schema.tables WHERE table_schema = DATABASE() " +
            "AND LOWER(table_name) IN ('customers', 'bankaccounts', 'policies')").SingleAsync();
        if (found < 3)
            throw new InvalidOperationException(
                "The database exists but was created by an older version of Smart Pension (the Customers / BankAccounts / Policies " +
                "tables are missing). Delete the database (phpMyAdmin → smart_pension → Operations → Drop the database) or import " +
                "database/smart_pension.sql, then start the API again. The API creates every table itself on an empty database.");

        await db.Database.ExecuteSqlRawAsync(@"
        CREATE TABLE IF NOT EXISTS `PensionWithdrawals` (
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
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci");
        await db.Database.ExecuteSqlRawAsync(@"
        CREATE TABLE IF NOT EXISTS `PensionTransactions` (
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
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci");
    }

    /// <summary>
    /// When Seed:RegistryCsv points to a CSV file and the pensioner registry is empty, the file is imported with the same
    /// validation as the admin "Import" button (database/DEMO_pensioner_registry_200.csv in this project).
    /// </summary>
    private static async Task SeedRegistryAsync(IServiceProvider sp, AppDbContext db, IConfiguration config, ILogger logger)
    {
        var relative = config["Seed:RegistryCsv"];
        if (string.IsNullOrWhiteSpace(relative) || await db.PensionRecords.AnyAsync()) return;
        var env = sp.GetRequiredService<IWebHostEnvironment>();
        var path = Path.GetFullPath(Path.Combine(env.ContentRootPath, relative));
        if (!File.Exists(path))
        {
            logger.LogWarning("Seed:RegistryCsv file not found: {Path}", path);
            return;
        }
        var registry = sp.GetRequiredService<RegistryService>();
        await using var stream = File.OpenRead(path);
        var result = await registry.ImportAsync(stream, dryRun: false, Path.GetFileName(path));
        logger.LogInformation("Registry seeded from {File}: {Created} records, {Errors} rows with problems",
            Path.GetFileName(path), result.Created, result.WithErrors);
    }

    private static InsurancePlan Plan(InsuranceType type, string code, string name, string nameBn, string description, decimal min, decimal max,
        decimal rate, decimal minPremium, int months, int minAge, int maxAge, bool ageRated, int waiting, decimal deductible, decimal coverPct,
        string frequencies, bool nominee, string covered, string exclusions, string eligibility) => new()
    {
        InsuranceType = type, Code = code, Name = name, NameBn = nameBn, Description = description, MinCoverage = min, MaxCoverage = max,
        BaseRatePercent = rate, MinAnnualPremium = minPremium, DurationMonths = months, MinAge = minAge, MaxAge = maxAge, AgeRated = ageRated,
        WaitingPeriodDays = waiting, GracePeriodDays = 30, LateFeePercent = 2, Deductible = deductible, ClaimCoveragePercent = coverPct,
        AllowedFrequencies = frequencies, RequiresNominee = nominee, CoverageDetails = covered, Exclusions = exclusions, Eligibility = eligibility,
        Terms = "Premiums must be paid by the due date; a late fee applies after it.\n" +
                "The policy lapses if a premium stays unpaid for more than 30 days after its due date and is reinstated when it is paid.\n" +
                "Claims must be submitted with supporting documents and are subject to verification.\n" +
                "The insurer pays the eligible loss up to the coverage amount, after the deductible and co-payment shown in this plan.\n" +
                "False or misleading information makes the policy void."
    };

    private static void SeedCatalog(AppDbContext db)
    {
        var life = new InsuranceType
        {
            Code = "LIFE", Name = "Life Insurance", NameBn = "জীবন বিমা", Icon = "HeartHandshake", SortOrder = 1,
            Description = "Financial protection for your family if something happens to you, with term and savings options.",
            DescriptionBn = "আপনার কিছু হলে পরিবারের আর্থিক সুরক্ষা — মেয়াদি ও সঞ্চয়ী বিকল্পসহ।",
            ClaimCategories = "Death,Terminal illness,Permanent disability,Maturity"
        };
        var health = new InsuranceType
        {
            Code = "HEALTH", Name = "Health Insurance", NameBn = "স্বাস্থ্য বিমা", Icon = "HeartPulse", SortOrder = 2,
            Description = "Hospital, surgery and treatment costs for you and your family.",
            DescriptionBn = "আপনার ও পরিবারের হাসপাতাল, অস্ত্রোপচার ও চিকিৎসার খরচ।",
            ClaimCategories = "Hospitalization,Surgery,Outpatient,Critical illness,Maternity"
        };
        var vehicle = new InsuranceType
        {
            Code = "VEHICLE", Name = "Vehicle Insurance", NameBn = "যানবাহন বিমা", Icon = "Car", SortOrder = 3,
            InsuredItemLabel = "Vehicle registration number",
            Description = "Cover for cars and motorbikes against accidents, theft, fire and third-party liability.",
            DescriptionBn = "গাড়ি ও মোটরসাইকেলের দুর্ঘটনা, চুরি, আগুন ও তৃতীয় পক্ষের দায় কভার।",
            ClaimCategories = "Accident damage,Theft,Fire,Third-party liability,Natural disaster"
        };
        var property = new InsuranceType
        {
            Code = "PROPERTY", Name = "Property Insurance", NameBn = "সম্পত্তি বিমা", Icon = "Home", SortOrder = 4,
            InsuredItemLabel = "Property address",
            Description = "Protects your home or building and its contents against fire, flood, storm and burglary.",
            DescriptionBn = "আগুন, বন্যা, ঝড় ও চুরি থেকে আপনার বাড়ি ও মালামালের সুরক্ষা।",
            ClaimCategories = "Fire,Flood,Storm,Burglary,Earthquake"
        };
        var travel = new InsuranceType
        {
            Code = "TRAVEL", Name = "Travel Insurance", NameBn = "ভ্রমণ বিমা", Icon = "Plane", SortOrder = 5,
            InsuredItemLabel = "Destination country",
            Description = "Medical emergencies, trip cancellation and lost baggage while travelling abroad.",
            DescriptionBn = "বিদেশ ভ্রমণে জরুরি চিকিৎসা, ভ্রমণ বাতিল ও হারানো লাগেজ।",
            ClaimCategories = "Medical emergency,Trip cancellation,Lost baggage,Flight delay,Passport loss"
        };
        var business = new InsuranceType
        {
            Code = "BUSINESS", Name = "Business Insurance", NameBn = "ব্যবসা বিমা", Icon = "Building2", SortOrder = 6,
            InsuredItemLabel = "Business name and address",
            Description = "Keeps small and medium businesses running after property damage, liability claims or interruption.",
            DescriptionBn = "সম্পত্তির ক্ষতি, দায় বা ব্যবসা বন্ধ থাকলে ক্ষুদ্র ও মাঝারি ব্যবসার সুরক্ষা।",
            ClaimCategories = "Property damage,Business interruption,Public liability,Employee injury,Theft"
        };
        db.InsuranceTypes.AddRange(life, health, vehicle, property, travel, business);

        db.InsurancePlans.AddRange(
            Plan(life, "LIFE-TERM-10", "Term Life Protect (10 years)", "টার্ম লাইফ প্রটেক্ট (১০ বছর)",
                "Pure protection: a lump sum for your nominees if you die during the term. Low premium, high cover.",
                500_000, 10_000_000, 0.6m, 3000, 120, 18, 60, true, 90, 0, 100, "Monthly,Quarterly,Yearly", true,
                "Death from any cause after the waiting period\nAccidental death from day one\nTerminal illness benefit (50% advance)",
                "Suicide in the first year\nDeath caused by war or riot\nUndisclosed pre-existing conditions",
                "Age 18–60 at entry. Nominee required."),
            Plan(life, "LIFE-SAVINGS-5", "Family Savings Life (5 years)", "ফ্যামিলি সেভিংস লাইফ (৫ বছর)",
                "Life cover plus a maturity benefit paid at the end of the term.",
                200_000, 5_000_000, 1.5m, 5000, 60, 18, 55, true, 180, 0, 100, "Monthly,Quarterly,Yearly", true,
                "Death benefit equal to the coverage amount\nMaturity benefit at the end of the term\nPermanent disability benefit",
                "Self-inflicted injury\nDangerous sports without disclosure\nWar and terrorism",
                "Age 18–55 at entry. Nominee required."),
            Plan(health, "HEALTH-BASIC", "Health Shield Basic", "হেলথ শিল্ড বেসিক",
                "Hospitalisation and surgery cover for one person in network hospitals across Bangladesh.",
                100_000, 1_000_000, 3.5m, 3500, 12, 18, 65, true, 30, 2000, 80, "Monthly,Quarterly,Yearly", false,
                "Hospital room and board\nSurgery and ICU\nDiagnostic tests during admission\nAmbulance up to BDT 3,000",
                "Cosmetic treatment\nDental and eye care unless due to an accident\nPre-existing conditions in the first year",
                "Age 18–65. 30-day waiting period except accidents."),
            Plan(health, "HEALTH-FAMILY", "Family Health Plus", "ফ্যামিলি হেলথ প্লাস",
                "One policy for the family: hospitalisation, surgery, maternity and outpatient care.",
                300_000, 3_000_000, 4m, 8000, 12, 18, 60, true, 30, 5000, 90, "Monthly,Quarterly,Yearly", false,
                "Hospitalisation and surgery for the family\nMaternity up to BDT 50,000\nOutpatient visits up to BDT 10,000\nCritical illness lump sum",
                "Infertility treatment\nCosmetic surgery\nSelf-inflicted injury",
                "Policyholder age 18–60; spouse and up to 3 children covered."),
            Plan(health, "HEALTH-SENIOR", "Senior Health Care (55+)", "সিনিয়র হেলথ কেয়ার (৫৫+)",
                "Hospital and surgery cover designed for pensioners and senior citizens, with a fixed premium (no age loading).",
                100_000, 1_000_000, 5m, 6000, 12, 55, 85, false, 60, 3000, 80, "Monthly,Quarterly,Yearly", false,
                "Hospital room and board\nSurgery and ICU\nDiagnostic tests during admission\nCataract and joint replacement after 1 year\nAmbulance up to BDT 3,000",
                "Cosmetic treatment\nPre-existing conditions in the first year\nLong-term nursing care",
                "Age 55–85 at entry. 60-day waiting period except accidents."),
            Plan(life, "LIFE-SENIOR-5", "Senior Life Protect (5 years)", "সিনিয়র লাইফ প্রটেক্ট (৫ বছর)",
                "Life cover for pensioners: a lump sum for the nominee to meet funeral and family costs.",
                100_000, 1_000_000, 4m, 4000, 60, 55, 80, false, 180, 0, 100, "Monthly,Quarterly,Yearly", true,
                "Death from any cause after the waiting period\nAccidental death from day one",
                "Death from a pre-existing illness in the first year\nSuicide in the first year\nWar and riot",
                "Age 55–80 at entry. Nominee required."),
            Plan(vehicle, "VEHICLE-COMP", "Car Comprehensive", "কার কমপ্রিহেনসিভ",
                "Own damage, theft, fire and third-party liability for private cars.",
                300_000, 10_000_000, 2.5m, 6000, 12, 18, 75, false, 0, 5000, 100, "Quarterly,Yearly", false,
                "Accident damage to your car\nTheft and fire\nThird-party injury and property damage\nFlood and storm damage",
                "Driving without a valid licence\nDriving under the influence\nNormal wear and tear\nRacing",
                "Private cars registered in Bangladesh. Owner age 18–75."),
            Plan(vehicle, "VEHICLE-BIKE", "Motorbike Cover", "মোটরবাইক কভার",
                "Affordable cover for motorbikes: accident damage, theft and third-party liability.",
                50_000, 500_000, 3m, 1500, 12, 18, 70, false, 0, 1000, 100, "Monthly,Yearly", false,
                "Accident damage\nTheft\nThird-party liability",
                "Riding without a helmet or licence\nRacing\nMechanical breakdown",
                "Registered motorbikes. Rider age 18–70."),
            Plan(property, "PROPERTY-HOME", "Home Protect", "হোম প্রটেক্ট",
                "Protects your home and household contents.",
                500_000, 20_000_000, 0.3m, 2000, 12, 18, 80, false, 15, 5000, 100, "Monthly,Quarterly,Yearly", false,
                "Fire and lightning\nFlood and storm\nBurglary of household contents\nTemporary accommodation after damage",
                "Gradual deterioration\nDamage while the home is empty for over 60 days\nWar and nuclear risks",
                "Owner or tenant of a residential property in Bangladesh."),
            Plan(property, "PROPERTY-FIRE", "Fire & Allied Perils", "ফায়ার অ্যান্ড অ্যালাইড পেরিলস",
                "Fire, explosion, earthquake and riot cover for buildings and stock.",
                1_000_000, 50_000_000, 0.2m, 3000, 12, 18, 80, false, 0, 10000, 100, "Quarterly,Yearly", false,
                "Fire and explosion\nEarthquake\nRiot and strike damage\nAircraft damage",
                "Theft without forced entry\nElectrical breakdown without fire\nWar",
                "Commercial or residential buildings."),
            Plan(travel, "TRAVEL-ASIA", "Travel Asia (30 days)", "ট্রাভেল এশিয়া (৩০ দিন)",
                "Medical and travel cover for trips in Asia up to 30 days.",
                100_000, 2_000_000, 1.2m, 500, 1, 18, 75, false, 0, 1000, 100, "Yearly", false,
                "Emergency medical treatment abroad\nTrip cancellation\nLost baggage up to BDT 30,000\nFlight delay over 12 hours",
                "Travel against medical advice\nPre-existing conditions\nAdventure sports",
                "Travellers age 18–75. Pay once for the trip."),
            Plan(travel, "TRAVEL-WORLD", "Worldwide Travel (30 days)", "ওয়ার্ল্ডওয়াইড ট্রাভেল (৩০ দিন)",
                "Worldwide medical and travel cover for trips up to 30 days, including the USA and Europe.",
                500_000, 5_000_000, 1.8m, 1000, 1, 18, 75, false, 0, 2000, 100, "Yearly", false,
                "Emergency medical treatment\nMedical evacuation\nTrip cancellation\nPassport loss assistance",
                "Pre-existing conditions\nTravel to sanctioned countries\nAdventure sports",
                "Travellers age 18–75. Pay once for the trip."),
            Plan(business, "BUSINESS-SME", "SME Business Shield", "এসএমই বিজনেস শিল্ড",
                "Package cover for small businesses: property, stock, business interruption and theft.",
                1_000_000, 50_000_000, 0.8m, 10000, 12, 18, 75, false, 0, 20000, 100, "Quarterly,Yearly", false,
                "Fire, flood and storm damage to premises and stock\nLoss of income during repairs (up to 3 months)\nBurglary and theft\nMoney in transit",
                "Losses from employee dishonesty\nCyber attacks\nGradual pollution",
                "Registered small and medium enterprises."),
            Plan(business, "BUSINESS-LIAB", "Public Liability", "পাবলিক লায়াবিলিটি",
                "Covers legal liability for injury or damage to customers and the public at your business premises.",
                500_000, 20_000_000, 0.5m, 5000, 12, 18, 75, false, 0, 10000, 100, "Quarterly,Yearly", false,
                "Injury to visitors and customers\nDamage to third-party property\nLegal defence costs",
                "Injury to your own employees\nProduct recall\nDeliberate acts",
                "Businesses with premises open to the public."));
    }

    private static async Task<ApplicationUser?> DemoUserAsync(UserManager<ApplicationUser> users, string email, string name, string password, string role, string phone)
    {
        if (await users.FindByEmailAsync(email) != null) return null;
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FullName = name, PhoneNumber = phone };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded) return null;
        await users.AddToRoleAsync(user, role);
        return user;
    }

    /// <summary>Development-only sample data so every portal has something to show. Passwords are in README.md.</summary>
    private static async Task SeedDemoAsync(AppDbContext db, UserManager<ApplicationUser> users, ILogger logger)
    {
        // Skip when data already exists (e.g. database/smart_pension.sql was imported).
        if (await db.Customers.AnyAsync() || await db.Agents.AnyAsync()) return;
        var now = DateTime.UtcNow;

        var agentUser = await DemoUserAsync(users, "agent@smartpension.local", "Karim Hossain", "Agent@12345", Roles.Agent, "01711000010");
        var officerUser = await DemoUserAsync(users, "officer@smartpension.local", "Nasrin Akter", "Officer@12345", Roles.ClaimOfficer, "01711000020");
        var customerUser = await DemoUserAsync(users, "customer@smartpension.local", "Rahim Uddin", "Customer@12345", Roles.Customer, "01711000001");
        if (agentUser == null || officerUser == null || customerUser == null) return;

        var agent = new Agent { UserId = agentUser.Id, FullName = agentUser.FullName, Phone = "01711000010", Region = "Dhaka North", LicenseNumber = "IDRA-AG-2291", CommissionRatePercent = 5 };
        var officer = new ClaimOfficer { UserId = officerUser.Id, FullName = officerUser.FullName, Phone = "01711000020", Department = "Health & Motor Claims", ApprovalLimit = 50000 };
        db.Agents.Add(agent);
        db.ClaimOfficers.Add(officer);
        var customer = new Customer
        {
            UserId = customerUser.Id, FullName = "Rahim Uddin", FullNameBn = "রহিম উদ্দিন", NidNumber = "1990123456789",
            DateOfBirth = new DateTime(1990, 5, 10), Gender = Gender.Male, Phone = "01711000001", Address = "House 12, Road 5, Mirpur 10, Dhaka",
            Occupation = "Software engineer", MonthlyIncome = 85000, Agent = agent, KycStatus = VerificationStatus.Verified,
            KycSubmittedAt = now.AddMonths(-4), KycReviewedAt = now.AddMonths(-4), CreatedAt = now.AddMonths(-4)
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        agent.AgentCode = Numbering.Code("AGT", agent.Id);
        officer.OfficerCode = Numbering.Code("CO", officer.Id);
        customer.CustomerCode = Numbering.Code("CUS", customer.Id);

        var bank = new BankAccount
        {
            CustomerId = customer.Id, BankName = "Dutch-Bangla Bank", BranchName = "Mirpur", AccountHolderName = "Rahim Uddin",
            AccountNumber = "1234567890123", RoutingNumber = "090261234", IsPrimary = true, Status = VerificationStatus.Verified, VerifiedAt = now.AddMonths(-4)
        };
        bank.Verifications.Add(new BankVerification { Action = "Submitted", StatusAfter = VerificationStatus.Pending, ActorName = "Rahim Uddin", CreatedAt = now.AddMonths(-4) });
        bank.Verifications.Add(new BankVerification { Action = "Verified", StatusAfter = VerificationStatus.Verified, ActorName = "System (demo)", CreatedAt = now.AddMonths(-4) });
        db.BankAccounts.Add(bank);
        db.Nominees.Add(new Nominee
        {
            CustomerId = customer.Id, FullName = "Fatema Begum", Relationship = "Spouse", Phone = "01711000002", SharePercentage = 100,
            DateOfBirth = new DateTime(1993, 2, 14), Status = VerificationStatus.Verified, ReviewedAt = now.AddMonths(-4)
        });

        var healthPlan = await db.InsurancePlans.Include(p => p.InsuranceType).FirstAsync(p => p.Code == "HEALTH-BASIC");
        var lifePlan = await db.InsurancePlans.Include(p => p.InsuranceType).FirstAsync(p => p.Code == "LIFE-TERM-10");

        // Active health policy started 3 months ago, first three monthly premiums paid.
        var health = new Policy
        {
            CustomerId = customer.Id, InsurancePlanId = healthPlan.Id, AgentId = agent.Id, CoverageAmount = 500_000,
            PaymentFrequency = PaymentFrequency.Monthly, AnnualPremium = 19_600, InstallmentAmount = 1_633.33m, DurationMonths = 12,
            Status = PolicyStatus.Active, AppliedAt = now.AddMonths(-3).AddDays(-3), ReviewedAt = now.AddMonths(-3).AddDays(-1),
            ActivatedAt = now.AddMonths(-3), CreatedByUserId = customerUser.Id
        };
        db.Policies.Add(health);
        // Pending life application (nominee present).
        var life = new Policy
        {
            CustomerId = customer.Id, InsurancePlanId = lifePlan.Id, AgentId = agent.Id, CoverageAmount = 2_000_000,
            PaymentFrequency = PaymentFrequency.Yearly, AnnualPremium = 12_768, InstallmentAmount = 12_768, DiscountPercent = 5,
            DurationMonths = 120, Status = PolicyStatus.Pending, AppliedAt = now.AddDays(-2), ApplicationNote = "Applied through agent Karim Hossain.",
            CreatedByUserId = agentUser.Id
        };
        db.Policies.Add(life);
        await db.SaveChangesAsync();
        health.PolicyNumber = $"POL-HEALTH-{health.AppliedAt.Year}-{health.Id:D6}";
        life.PolicyNumber = $"POL-LIFE-{life.AppliedAt.Year}-{life.Id:D6}";
        PolicyService.SetPeriod(health, now.Date.AddMonths(-3));
        PolicyService.GenerateSchedule(health);
        foreach (var p in health.Premiums.Where(p => p.InstallmentNumber <= 3))
        {
            p.Status = PremiumStatus.Paid;
            p.PaidAt = p.DueDate.AddHours(10);
            p.AmountPaid = p.Amount;
            p.Method = PaymentMethod.BKash;
            p.TransactionId = $"SBX-BKASH-DEMO-{p.InstallmentNumber}";
            p.RecordedById = customerUser.Id;
        }
        await db.SaveChangesAsync();
        foreach (var p in health.Premiums.Where(p => p.Status == PremiumStatus.Paid))
        {
            p.ReceiptNumber = $"RCPT-{p.PaidAt:yyyyMMdd}-{p.Id:D6}";
            db.Commissions.Add(new Commission
            {
                AgentId = agent.Id, PolicyId = health.Id, PremiumPaymentId = p.Id, PremiumAmount = p.Amount, RatePercent = 5,
                Amount = Math.Round(p.Amount * 0.05m, 2), CreatedAt = p.PaidAt!.Value,
                Status = p.InstallmentNumber == 1 ? CommissionStatus.Paid : CommissionStatus.Pending,
                PaidAt = p.InstallmentNumber == 1 ? p.PaidAt.Value.AddDays(5) : null, PayoutReference = p.InstallmentNumber == 1 ? "AGT-PAY-DEMO-1" : null
            });
        }

        // A new hospitalisation claim waiting in the claim officers' queue.
        var claim = new InsuranceClaim
        {
            PolicyId = health.Id, CustomerId = customer.Id, Category = "Hospitalization", IncidentDate = now.Date.AddDays(-10),
            ClaimAmount = 25_000, BankAccountId = bank.Id, SubmittedAt = now.AddDays(-5),
            Description = "Admitted to Square Hospital for 3 days with dengue fever. Bills for room, tests and medicine attached."
        };
        db.Claims.Add(claim);
        await db.SaveChangesAsync();
        claim.ClaimNumber = Numbering.Code("CLM", claim.Id);

        db.Notifications.Add(new Notification
        {
            UserId = customerUser.Id, Title = "Welcome to Smart Pension", TitleBn = "স্মার্ট পেনশনে স্বাগতম",
            Message = "This is a demo account with an active health policy, a pending life application and a claim under review.",
            MessageBn = "এটি একটি ডেমো অ্যাকাউন্ট: একটি সক্রিয় স্বাস্থ্য পলিসি, একটি অপেক্ষমাণ জীবন বিমা আবেদন ও একটি দাবি আছে।",
            Type = "info", Link = "/app/dashboard"
        });
        await db.SaveChangesAsync();
        logger.LogInformation("Seeded demo data: agent@ / officer@ / customer@smartpension.local");
    }
}

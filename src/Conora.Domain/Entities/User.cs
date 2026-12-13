using Conora.Domain;
using Conora.Domain.Catalog;
using Conora.Domain.Exceptions;

namespace Conora.Domain.Entities;

public class User : ModelBase
{
    public string Name { get; private set; } = default!;
    public string Email { get; private set; } = default!;
    public string? Phone { get; private set; }
    public string? Cep { get; private set; }
    public string? Logradouro { get; private set; }
    public string? Numero { get; private set; }
    public string? Bairro { get; private set; }
    public string? Municipio { get; private set; }
    public string? Uf { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public string? Cpf { get; private set; }
    public string? PasswordHash { get; private set; }
    public string? PasswordResetTokenHash { get; private set; }
    public DateTime? PasswordResetExpiresAtUtc { get; private set; }
    public string? EmailVerificationTokenHash { get; private set; }
    public DateTime? EmailVerificationExpiresAtUtc { get; private set; }
    public string? GoogleId { get; private set; }
    public string? AppleId { get; private set; }
    public bool EmailVerified { get; private set; }

    public bool OnboardingCompleted { get; private set; }

    /// <summary>Welcome clip shown once. Accounts that finished onboarding before the clip existed stay false until they watch it.</summary>
    public bool WelcomeVideoSeen { get; private set; }

    /// <summary>
    /// Training student (Leomar Campos course purchase): 90-day tasting.
    /// Everyone else gets 30 days. Not a store SKU — AccessPolicy resolves length.
    /// </summary>
    public bool IsTrainingStudent { get; private set; }

    /// <summary>Console override of the tasting end. Null keeps the profile length.</summary>
    public DateTime? TrialEndsAtUtc { get; private set; }

    /// <summary>Tasting end already covered by the 24-hour notice. A later end can be notified again.</summary>
    public DateTime? TrialEndingNoticeForUtc { get; private set; }

    /// <summary>Stable acquisition channel: meta, google, youtube, organic, unknown.</summary>
    public string? AcquisitionChannel { get; private set; }

    /// <summary>Raw install referrer / UTM (truncated). Set once.</summary>
    public string? AcquisitionDetail { get; private set; }

    /// <summary>When acquisition was first captured.</summary>
    public DateTime? AcquisitionCapturedAtUtc { get; private set; }

    /// <summary>Day-1 “monte o orçamento” nudge already sent.</summary>
    public DateTime? BudgetNudgeDay1SentAtUtc { get; private set; }

    /// <summary>Day-3 “monte o orçamento” nudge already sent.</summary>
    public DateTime? BudgetNudgeDay3SentAtUtc { get; private set; }

    /// <summary>Console grant with no end date. Duo and Família invites stay out.</summary>
    public bool ComplimentaryAccessIndefinite { get; private set; }

    /// <summary>Console grant that ends at this instant. Ignored when <see cref="ComplimentaryAccessIndefinite"/> is true.</summary>
    public DateTime? ComplimentaryAccessUntilUtc { get; private set; }
    public string ThemeId { get; private set; } = ThemeCatalog.Clareza;
    public bool QuietMode { get; private set; }
    /// <summary>When false, Conora system e-mails are not sent (user opt-out). On for new accounts.</summary>
    public bool EmailsEnabled { get; private set; } = true;

    /// <summary>How many of the six usage lessons were already sent.</summary>
    public int UsageEmailStep { get; private set; }

    /// <summary>When the last usage lesson went out.</summary>
    public DateTime? UsageEmailSentAt { get; private set; }

    /// <summary>Existing accounts receive the six lessons back to back. New accounts get one per day.</summary>
    public bool UsageEmailCatchUp { get; private set; }
    /// <summary>When true, Conora may send WhatsApp notices and invites to the paired number. On for new accounts.</summary>
    public bool WhatsAppNoticesEnabled { get; private set; } = true;
    public int ReserveTargetMonths { get; private set; } = 6;
    public int MonthCloseDay { get; private set; } = 1;
    public bool IncludeAbsoluteValuesInRetrospective { get; private set; }
    /// <summary>When true, Ian shows the spoken launch and waits for approval before saving.</summary>
    public bool VoiceEntryConfirm { get; private set; } = true;
    /// <summary>When true, Ian or Clara may talk to the user in the app. Off by default.</summary>
    public bool VoiceEnabled { get; private set; }
    /// <summary>When true, the home shows the spending tape. Off by default.</summary>
    public bool SpendingTickerEnabled { get; private set; }
    /// <summary>Percent at which a budget account enters Attention (yellow). Limit at 100% and Exceeded above stay fixed.</summary>
    public int BudgetAlertPercent { get; private set; } = 70;
    /// <summary>When true, Ian and Clara portraits and voice bands follow milestone age. When false, both stay at age 30 / adult.</summary>
    public bool PhotoEvolutionEnabled { get; private set; } = true;
    /// <summary>When true, the Raio-X journey is not closed. Hidden still counts as enabled.</summary>
    public bool HomeJourneyTimelineEnabled { get; private set; } = true;

    /// <summary>IANA or Windows timezone id from the phone. Null falls back to Brasília.</summary>
    public string? TimeZoneId { get; private set; }

    /// <summary>Last time the authenticated native/web app came to the foreground.</summary>
    public DateTime? LastOpenedAtUtc { get; private set; }

    /// <summary>Preferred local hour for the daily launch reminder (8–20). Default 18.</summary>
    public int DailyReminderHour { get; private set; } = 18;

    public bool PushDailyReminderEnabled { get; private set; } = true;
    public bool PushSummariesEnabled { get; private set; } = true;
    public bool PushTipsEnabled { get; private set; } = true;
    public bool PushNewsEnabled { get; private set; } = true;

    /// <summary>When set, streak and "catch up what you missed" count from this date.</summary>
    public DateTime? RestartFromUtc { get; private set; }

    /// <summary>Answer to the journey tip about prior tracking: spreadsheet, other_app, or none.</summary>
    public string? PriorTrackingAnswer { get; private set; }

    /// <summary>True after the permission explainer was shown (onboarding or catch-up).</summary>
    public bool PushPermissionExplained { get; private set; }

    /// <summary>Pending one-shot snooze of the daily reminder until local 21:00.</summary>
    public DateTime? DailyReminderSnoozeUntilUtc { get; private set; }

    /// <summary>shown, hidden (a reveal control stays) or closed (nothing on home).</summary>
    public string HomeJourneyDisplay { get; private set; } = HomeJourneyShown;

    public bool? JornadaRendaFixa { get; private set; }
    public bool? JornadaDivida { get; private set; }
    public bool? JornadaPatrimonio { get; private set; }
    public bool? JornadaProjetoVida { get; private set; }

    public const string HomeJourneyShown = "shown";
    public const string HomeJourneyHidden = "hidden";
    public const string HomeJourneyClosed = "closed";

    /// <summary>Object-store key for the profile photo (not the bytes).</summary>
    public string? PhotoObjectKey { get; private set; }
    /// <summary>SHA-256 hex of the stored photo bytes.</summary>
    public string? PhotoContentHash { get; private set; }
    /// <summary>MIME type of the stored photo (image/jpeg, image/png, image/webp).</summary>
    public string? PhotoContentType { get; private set; }

    /// <summary>Set when the user acknowledges the paid-plan contract and LGPD. Later subscriptions skip that screen.</summary>
    public DateTime? ContractAcknowledgedAt { get; private set; }

    private User()
    {
    }

    public static User Create(string name, string email, string? cpf = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Nome é obrigatório.", nameof(name));
        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Email é obrigatório.", nameof(email));

        string? normalizedCpf = null;
        if (!string.IsNullOrWhiteSpace(cpf))
        {
            if (!BrazilianCpf.TryNormalize(cpf, out var parsed))
                throw new ArgumentException("CPF inválido.", nameof(cpf));
            normalizedCpf = parsed;
        }

        return new User
        {
            Name = name.Trim(),
            Email = email.Trim().ToLowerInvariant(),
            Cpf = normalizedCpf
        };
    }

    public void SetPasswordHash(string passwordHash)
    {
        PasswordHash = passwordHash;
    }

    public void IssuePasswordReset(string tokenHash, DateTime expiresAtUtc)
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new ArgumentException("Token inválido.", nameof(tokenHash));
        if (expiresAtUtc <= DateTime.UtcNow)
            throw new ArgumentException("Prazo inválido.", nameof(expiresAtUtc));

        PasswordResetTokenHash = tokenHash;
        PasswordResetExpiresAtUtc = expiresAtUtc;
    }

    public bool PasswordResetIsActive(string tokenHash)
        => !string.IsNullOrEmpty(PasswordResetTokenHash)
           && string.Equals(PasswordResetTokenHash, tokenHash, StringComparison.Ordinal)
           && PasswordResetExpiresAtUtc > DateTime.UtcNow;

    /// <summary>
    /// True while a new reset e-mail must not be issued.
    /// The window starts when the current token was issued, even after that token has expired.
    /// </summary>
    public bool IsPasswordResetCoolingDown(TimeSpan tokenTtl, TimeSpan cooldown, DateTime utcNow)
    {
        if (PasswordResetExpiresAtUtc is not DateTime expiresAt)
            return false;

        var issuedAt = expiresAt - tokenTtl;
        return utcNow - issuedAt < cooldown;
    }

    /// <summary>Clears any outstanding password-reset token (e.g. security incident).</summary>
    public void ClearPasswordReset()
    {
        PasswordResetTokenHash = null;
        PasswordResetExpiresAtUtc = null;
    }

    /// <summary>
    /// Sets a local password and clears the reset token. Google and Apple ids stay,
    /// so the same account can sign in with e-mail and password afterwards.
    /// </summary>
    public void ApplyPassword(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new ArgumentException("Senha inválida.", nameof(passwordHash));

        PasswordHash = passwordHash;
        ClearPasswordReset();
    }

    public void SetGoogleId(string googleId) => GoogleId = googleId;

    public void SetAppleId(string appleId) => AppleId = appleId;

    public void IssueEmailVerification(string tokenHash, DateTime expiresAtUtc)
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new ArgumentException("Token inválido.", nameof(tokenHash));
        if (expiresAtUtc <= DateTime.UtcNow)
            throw new ArgumentException("Prazo inválido.", nameof(expiresAtUtc));

        EmailVerificationTokenHash = tokenHash;
        EmailVerificationExpiresAtUtc = expiresAtUtc;
    }

    public bool EmailVerificationIsActive(string tokenHash)
        => !string.IsNullOrEmpty(EmailVerificationTokenHash)
           && string.Equals(EmailVerificationTokenHash, tokenHash, StringComparison.Ordinal)
           && EmailVerificationExpiresAtUtc > DateTime.UtcNow;

    /// <summary>
    /// Marks the address verified. Keeps the hash until a new IssueEmailVerification
    /// so a second open of the same e-mail link (app cold start + appUrlOpen) stays idempotent.
    /// </summary>
    public void MarkEmailVerified()
    {
        EmailVerified = true;
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Nome é obrigatório.", nameof(name));
        Name = name.Trim();
    }

    public void UpdateContact(
        string? phone,
        string? cep,
        string? logradouro,
        string? numero,
        string? bairro,
        string? municipio,
        string? uf)
    {
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        var nextCep = string.IsNullOrWhiteSpace(cep) ? null : NormalizeCep(cep);
        var nextLogradouro = RequireText(logradouro, "logradouro", "Informe o logradouro.", 160);
        var nextNumero = string.IsNullOrWhiteSpace(numero) ? "S/N" : RequireText(numero, "numero", "Informe o número.", 20);
        var nextBairro = RequireText(bairro, "bairro", "Informe o bairro.", 120);
        var nextMunicipio = RequireText(municipio, "municipio", "Informe o município.", 120);
        var nextUf = RequireText(uf, "uf", "Informe a UF.", 2).ToUpperInvariant();
        if (nextUf.Length != 2 || nextUf.Any(c => !char.IsLetter(c)))
            throw new ArgumentException("Informe a UF.", nameof(uf));

        if (!string.Equals(Cep, nextCep, StringComparison.Ordinal)
            || !string.Equals(Logradouro, nextLogradouro, StringComparison.Ordinal)
            || !string.Equals(Numero, nextNumero, StringComparison.Ordinal)
            || !string.Equals(Bairro, nextBairro, StringComparison.Ordinal)
            || !string.Equals(Municipio, nextMunicipio, StringComparison.Ordinal)
            || !string.Equals(Uf, nextUf, StringComparison.Ordinal))
            ClearCoordinates();

        Cep = nextCep;
        Logradouro = nextLogradouro;
        Numero = nextNumero;
        Bairro = nextBairro;
        Municipio = nextMunicipio;
        Uf = nextUf;
    }

    private static string RequireText(string? value, string name, string message, int max)
    {
        var text = value?.Trim() ?? "";
        if (text.Length == 0)
            throw new ArgumentException(message, name);
        if (text.Length > max)
            throw new ArgumentException(message, name);
        return text;
    }

    public void ClearCoordinates()
    {
        Latitude = null;
        Longitude = null;
    }

    public void SetCoordinates(double latitude, double longitude)
    {
        if (latitude is < -90 or > 90 || longitude is < -180 or > 180)
            return;
        if (latitude == 0 && longitude == 0)
            return;
        Latitude = latitude;
        Longitude = longitude;
    }

    public void CompleteOnboarding()
    {
        OnboardingCompleted = true;
        WelcomeVideoSeen = true;
    }

    public void MarkWelcomeVideoSeen() => WelcomeVideoSeen = true;

    public void SetTrainingStudent(bool isTrainingStudent) => IsTrainingStudent = isTrainingStudent;

    public void SetTrialEndsAt(DateTime endsAtUtc) => TrialEndsAtUtc = endsAtUtc;

    public void MarkTrialEndingNotice(DateTime trialEndsAtUtc) => TrialEndingNoticeForUtc = trialEndsAtUtc;

    /// <summary>First capture wins. Empty raw counts as organic.</summary>
    public bool TrySetAcquisition(string channel, string? detail, DateTime utc)
    {
        if (AcquisitionCapturedAtUtc is not null)
            return false;
        var cleanChannel = (channel ?? string.Empty).Trim().ToLowerInvariant();
        if (cleanChannel.Length is 0 or > 32)
            cleanChannel = "unknown";
        AcquisitionChannel = cleanChannel;
        AcquisitionDetail = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim();
        if (AcquisitionDetail is { Length: > 500 })
            AcquisitionDetail = AcquisitionDetail[..500];
        AcquisitionCapturedAtUtc = utc;
        return true;
    }

    public void MarkBudgetNudgeDay1(DateTime utc) => BudgetNudgeDay1SentAtUtc = utc;

    public void MarkBudgetNudgeDay3(DateTime utc) => BudgetNudgeDay3SentAtUtc = utc;

    public void MarkUsageEmailSent(DateTime utc)
    {
        UsageEmailStep++;
        UsageEmailSentAt = utc;
        if (UsageEmailStep >= 6)
            UsageEmailCatchUp = false;
    }

    public void SkipUsageEmails()
    {
        UsageEmailStep = 6;
        UsageEmailCatchUp = false;
    }

    public void SetComplimentaryAccess(bool indefinite, DateTime? untilUtc)
    {
        ComplimentaryAccessIndefinite = indefinite;
        ComplimentaryAccessUntilUtc = indefinite ? null : untilUtc;
    }

    public void AcknowledgeContract() => ContractAcknowledgedAt ??= DateTime.UtcNow;

    private static string NormalizeCep(string cep)
    {
        var digits = new string(cep.Where(char.IsDigit).ToArray());
        if (digits.Length != 8)
            throw new ArgumentException("CEP deve ter 8 dígitos.", nameof(cep));
        return $"{digits[..5]}-{digits[5..]}";
    }

    public void UpdatePreferences(
        string themeId,
        bool quietMode,
        bool emailsEnabled,
        int reserveTargetMonths,
        int monthCloseDay,
        bool includeAbsoluteValuesInRetrospective,
        bool voiceEntryConfirm = true,
        int budgetAlertPercent = 70,
        bool photoEvolutionEnabled = true,
        bool homeJourneyTimelineEnabled = true,
        bool whatsAppNoticesEnabled = true,
        bool voiceEnabled = false,
        bool spendingTickerEnabled = false,
        int dailyReminderHour = 18,
        bool pushDailyReminderEnabled = true,
        bool pushSummariesEnabled = true,
        bool pushTipsEnabled = true,
        bool pushNewsEnabled = true)
    {
        var errors = new Dictionary<string, string[]>();
        var theme = ThemeCatalog.Normalize(themeId);
        if (!ThemeCatalog.IsKnown(theme))
            errors["themeId"] = ["Tema inválido."];
        if (reserveTargetMonths is < 1 or > 24)
            errors["reserveTargetMonths"] = ["Meta da reserva deve ter entre 1 e 24 meses."];
        if (monthCloseDay is < 1 or > 31)
            errors["monthCloseDay"] = ["Dia de fechamento deve ser entre 1 e 31."];
        if (budgetAlertPercent is < 1 or > 99)
            errors["budgetAlertPercent"] = ["Alerta do orçamento deve ser entre 1% e 99%."];
        if (dailyReminderHour is < 8 or > 20)
            errors["dailyReminderHour"] = ["Horário do lembrete deve ser entre 8h e 20h."];
        if (errors.Count > 0)
            throw new ValidationException(errors);

        ThemeId = theme;
        QuietMode = quietMode;
        EmailsEnabled = emailsEnabled;
        ReserveTargetMonths = reserveTargetMonths;
        MonthCloseDay = monthCloseDay;
        IncludeAbsoluteValuesInRetrospective = includeAbsoluteValuesInRetrospective;
        VoiceEntryConfirm = voiceEntryConfirm;
        BudgetAlertPercent = budgetAlertPercent;
        PhotoEvolutionEnabled = photoEvolutionEnabled;
        WhatsAppNoticesEnabled = whatsAppNoticesEnabled;
        VoiceEnabled = voiceEnabled;
        SpendingTickerEnabled = spendingTickerEnabled;
        DailyReminderHour = dailyReminderHour;
        PushDailyReminderEnabled = pushDailyReminderEnabled;
        PushSummariesEnabled = pushSummariesEnabled;
        PushTipsEnabled = pushTipsEnabled;
        PushNewsEnabled = pushNewsEnabled;
        if (!homeJourneyTimelineEnabled)
        {
            HomeJourneyDisplay = HomeJourneyClosed;
            HomeJourneyTimelineEnabled = false;
            return;
        }

        HomeJourneyTimelineEnabled = true;
        if (HomeJourneyDisplay == HomeJourneyClosed)
            HomeJourneyDisplay = HomeJourneyShown;
    }

    public void TouchOpened(DateTime utcNow, string? timeZoneId)
    {
        LastOpenedAtUtc = utcNow;
        if (!string.IsNullOrWhiteSpace(timeZoneId))
            TimeZoneId = timeZoneId.Trim();
    }

    public void MarkPushPermissionExplained() => PushPermissionExplained = true;

    public void SetPriorTrackingAnswer(string answer)
    {
        var value = (answer ?? string.Empty).Trim().ToLowerInvariant();
        if (value is not ("spreadsheet" or "other_app" or "none"))
            throw new ValidationException("priorTrackingAnswer", "Informe planilha, outro app ou nada.");
        PriorTrackingAnswer = value;
    }

    public void RestartFromZero(DateTime utcNow)
    {
        RestartFromUtc = utcNow;
        DailyReminderSnoozeUntilUtc = null;
    }

    public void SnoozeDailyReminderUntil(DateTime untilUtc) => DailyReminderSnoozeUntilUtc = untilUtc;

    public void ClearDailyReminderSnooze() => DailyReminderSnoozeUntilUtc = null;

    public void SetHomeJourneyDisplay(string display)
    {
        var value = display.Trim().ToLowerInvariant();
        if (value is not (HomeJourneyShown or HomeJourneyHidden or HomeJourneyClosed))
            throw new ValidationException("display", "Estado da jornada inválido.");

        HomeJourneyDisplay = value;
        HomeJourneyTimelineEnabled = value != HomeJourneyClosed;
    }

    public void SetJornadaAnswers(bool? rendaFixa, bool? divida, bool? patrimonio, bool? projetoVida)
    {
        JornadaRendaFixa = rendaFixa;
        JornadaDivida = divida;
        JornadaPatrimonio = patrimonio;
        JornadaProjetoVida = projetoVida;
    }

    public void RequestDeletion()
    {
        ClearCoordinates();
        DeletedAt = DateTime.UtcNow;
        Version += 1;
    }

    public void SetPhoto(string objectKey, string contentHash, string contentType)
    {
        if (string.IsNullOrWhiteSpace(objectKey))
            throw new ArgumentException("Chave da foto inválida.", nameof(objectKey));
        if (string.IsNullOrWhiteSpace(contentHash) || contentHash.Length != 64)
            throw new ArgumentException("Hash da foto inválido.", nameof(contentHash));
        if (string.IsNullOrWhiteSpace(contentType) || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Tipo da foto inválido.", nameof(contentType));

        PhotoObjectKey = objectKey.Trim();
        PhotoContentHash = contentHash.Trim().ToLowerInvariant();
        PhotoContentType = contentType.Trim().ToLowerInvariant();
    }

    public void ClearPhoto()
    {
        PhotoObjectKey = null;
        PhotoContentHash = null;
        PhotoContentType = null;
    }
}

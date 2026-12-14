using System.Security.Cryptography;
using Conora.Domain;
using Conora.Domain.Catalog;
using Conora.Domain.Entities;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Infrastructure.Billing;
using Conora.Repository.Interface;
using Conora.Services.Common;
using Conora.Services.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Conora.Services;

public sealed class AuthService
{
    private static readonly TimeSpan PreRegistrationTtl = TimeSpan.FromDays(7);
    private const int MaxConfirmationClicks = 5;
    private static readonly TimeSpan PasswordResetTokenTtl = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan PasswordResetCoolDown = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan OperatorPasswordResetCoolDown = TimeSpan.FromHours(24);
    private const string GoogleAccountUsesPasswordMessage =
        "Esta conta já tem senha. Entre com o e-mail e a senha, ou escolha outra conta Google.";
    private const string GoogleAccountAlreadyExistsMessage =
        "Essa conta já existe. Escolha outra conta Google.";

    private readonly IUserRepository _users;
    private readonly IPreRegistrationRepository _preRegistrations;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IAuditEventRepository _audits;
    private readonly IUnitOfWork _uow;
    private readonly ITenantContext _tenant;
    private readonly ICorrelationContext _correlation;
    private readonly IPasswordHasher _passwords;
    private readonly ITokenService _tokens;
    private readonly IGoogleTokenValidator _google;
    private readonly IAppleTokenValidator _apple;
    private readonly IEmailSender _email;
    private readonly IEmailSuppressionStore _suppressions;
    private readonly IWhatsAppMessenger _whatsApp;
    private readonly IConfiguration _config;
    private readonly IHostEnvironment _env;
    private readonly IHotmartCourseStore _hotmart;
    private readonly HotmartOptions _hotmartOptions;
    private readonly RegistrationAccessOptions _access;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUserRepository users,
        IPreRegistrationRepository preRegistrations,
        IRefreshTokenRepository refreshTokens,
        IAuditEventRepository audits,
        IUnitOfWork uow,
        ITenantContext tenant,
        ICorrelationContext correlation,
        IPasswordHasher passwords,
        ITokenService tokens,
        IGoogleTokenValidator google,
        IAppleTokenValidator apple,
        IEmailSender email,
        IEmailSuppressionStore suppressions,
        IWhatsAppMessenger whatsApp,
        IConfiguration config,
        IHostEnvironment env,
        IHotmartCourseStore hotmart,
        IOptions<HotmartOptions> hotmartOptions,
        IOptions<RegistrationAccessOptions> access,
        ILogger<AuthService> logger)
    {
        _users = users;
        _preRegistrations = preRegistrations;
        _refreshTokens = refreshTokens;
        _audits = audits;
        _uow = uow;
        _tenant = tenant;
        _correlation = correlation;
        _passwords = passwords;
        _tokens = tokens;
        _google = google;
        _apple = apple;
        _email = email;
        _suppressions = suppressions;
        _whatsApp = whatsApp;
        _config = config;
        _env = env;
        _hotmart = hotmart;
        _hotmartOptions = hotmartOptions.Value;
        _access = access.Value;
        _logger = logger;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
            throw new ValidationException("password", "Senha deve ter no mínimo 8 caracteres.");

        if (!BrazilianCpf.TryNormalize(request.Cpf, out var cpf))
            throw new ValidationException("cpf", "Informe um CPF válido.");

        var email = request.Email.Trim().ToLowerInvariant();
        EnsureCanAccess(email);
        if (await _users.FindByEmailAsync(email, ct) is not null)
            throw new DuplicateEmailException(email);
        if (await _users.FindByCpfAsync(cpf, ct) is not null)
            throw new DuplicateCpfException();

        if (_env.IsEnvironment("Testing"))
        {
            var user = User.Create(request.Name, email, cpf);
            user.SetPasswordHash(_passwords.Hash(request.Password));
            await ApplyTrainingFlagAsync(user, ct);
            return await CreateVerifiedUserAsync(user, "UserRegistered", notifyWelcome: false, ct);
        }

        await EnsurePreRegistrationSlotAsync(email, googleId: null, appleId: null, ct);

        var useWhatsApp = IsWhatsAppChannel(request.Channel);
        var phone = useWhatsApp ? NormalizeSignupWhatsApp(request.WhatsApp) : null;

        var token = useWhatsApp ? NewSignupCode() : NewRawToken();
        var pending = PreRegistration.CreatePassword(
            request.Name,
            email,
            cpf,
            _passwords.Hash(request.Password),
            _tokens.HashRefreshToken(token),
            DateTime.UtcNow.Add(PreRegistrationTtl),
            await IsTrainingStudentAsync(email, ct));
        if (_env.IsDevelopment() && !useWhatsApp)
            return await ConsumeLocalConfirmationAsync(pending, token, ct);

        _preRegistrations.Add(pending);
        await _uow.SaveChangesAsync(ct);
        if (useWhatsApp)
        {
            await SendSignupWhatsAppAsync(phone!, token, ct);
            throw new ValidationException("whatsapp", PreRegistrationWhatsAppSentMessage(phone!));
        }

        await SendPreRegistrationEmailAsync(email, token, ct);
        throw new ValidationException("email", PreRegistrationEmailSentMessage(email));
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var loginId = request.Usuario ?? request.Email;
        var user = await FindByLoginIdentifierAsync(loginId, ct);
        if (user is null)
        {
            if (LoginIdentifier.IsEmail(loginId ?? ""))
            {
                EnsureCanAccess(loginId);
                await EnsureHotmartCarenciaAsync(loginId, ct);
            }
            throw new AccountNotFoundException();
        }

        EnsureCanAccess(user.Email);
        await EnsureHotmartCarenciaAsync(user.Email, ct);

        if (string.IsNullOrEmpty(user.PasswordHash))
        {
            if (!string.IsNullOrEmpty(user.GoogleId) || !string.IsNullOrEmpty(user.AppleId))
                throw new ValidationException(
                    "usuario",
                    "Esta conta ainda não tem senha. Use Esqueci a senha para criar uma, ou entre com Google ou Apple.");
            throw new InvalidCredentialsException();
        }

        if (!_passwords.Verify(request.Password, user.PasswordHash))
            throw new InvalidCredentialsException();

        return await IssueForExistingUserAsync(user, "UserLoggedIn", ct);
    }

    public async Task<AuthResponse> GoogleAsync(GoogleLoginRequest request, CancellationToken ct)
    {
        var identity = await _google.ValidateAsync(request.IdToken, ct);
        var user = await _users.FindByGoogleIdAsync(identity.GoogleId, ct);
        var register = IsRegisterIntent(request.Intent);

        if (register)
        {
            if (user is not null)
                throw new ValidationException("email", GoogleAccountAlreadyExistsMessage);

            var email = identity.Email.Trim().ToLowerInvariant();
            EnsureCanAccess(email);
            if (await _users.FindByEmailAsync(email, ct) is not null)
                throw new ValidationException("email", GoogleAccountAlreadyExistsMessage);

            if (_env.IsEnvironment("Testing"))
            {
                var created = User.Create(identity.Name, email);
                created.SetGoogleId(identity.GoogleId);
                await ApplyTrainingFlagAsync(created, ct);
                return await CreateVerifiedUserAsync(created, "UserGoogleRegistered", notifyWelcome: false, ct);
            }

            await EnsurePreRegistrationSlotAsync(email, identity.GoogleId, appleId: null, ct);

            var token = NewRawToken();
            var pending = PreRegistration.CreateGoogle(
                identity.Name,
                email,
                identity.GoogleId,
                _tokens.HashRefreshToken(token),
                DateTime.UtcNow.Add(PreRegistrationTtl),
                await IsTrainingStudentAsync(email, ct));
            if (_env.IsDevelopment())
                return await ConsumeLocalConfirmationAsync(pending, token, ct);

            _preRegistrations.Add(pending);
            await _uow.SaveChangesAsync(ct);
            await SendPreRegistrationEmailAsync(email, token, ct);
            throw new ValidationException("email", PreRegistrationEmailSentMessage(email));
        }

        if (user is null)
        {
            var byEmail = await _users.FindByEmailAsync(identity.Email, ct);
            if (byEmail is not null)
            {
                if (!string.IsNullOrWhiteSpace(byEmail.PasswordHash))
                    throw new ValidationException("email", GoogleAccountUsesPasswordMessage);

                throw new ValidationException("email", GoogleAccountAlreadyExistsMessage);
            }

            EnsureCanAccess(identity.Email);
            await EnsureHotmartCarenciaAsync(identity.Email, ct);
            throw new AccountNotFoundException();
        }

        return await IssueForExistingUserAsync(user, "UserGoogleLoggedIn", ct);
    }

    public async Task<AuthResponse> AppleAsync(AppleLoginRequest request, CancellationToken ct)
    {
        var identity = await _apple.ValidateAsync(request.IdentityToken, ct);
        var email = !string.IsNullOrWhiteSpace(identity.Email)
            ? identity.Email
            : request.Email?.Trim().ToLowerInvariant();

        if (!string.IsNullOrWhiteSpace(identity.Email) && !identity.EmailVerified)
            throw new InvalidTokenException();

        var user = await _users.FindByAppleIdAsync(identity.AppleId, ct);
        var register = IsRegisterIntent(request.Intent);

        if (register)
        {
            if (user is not null)
                throw new SocialAccountExistsException("Apple");

            if (string.IsNullOrWhiteSpace(email))
                throw new ValidationException("email", "Não foi possível obter o e-mail da Apple. Autorize o compartilhamento de e-mail.");

            email = email.Trim().ToLowerInvariant();
            EnsureCanAccess(email);
            if (await _users.FindByEmailAsync(email, ct) is not null)
                throw new DuplicateEmailException(email);

            var name = string.IsNullOrWhiteSpace(request.Name) ? email : request.Name.Trim();

            if (_env.IsEnvironment("Testing"))
            {
                var created = User.Create(name, email);
                created.SetAppleId(identity.AppleId);
                await ApplyTrainingFlagAsync(created, ct);
                return await CreateVerifiedUserAsync(created, "UserAppleRegistered", notifyWelcome: false, ct);
            }

            await EnsurePreRegistrationSlotAsync(email, googleId: null, identity.AppleId, ct);

            var token = NewRawToken();
            var pending = PreRegistration.CreateApple(
                name,
                email,
                identity.AppleId,
                _tokens.HashRefreshToken(token),
                DateTime.UtcNow.Add(PreRegistrationTtl),
                await IsTrainingStudentAsync(email, ct));
            if (_env.IsDevelopment())
                return await ConsumeLocalConfirmationAsync(pending, token, ct);

            _preRegistrations.Add(pending);
            await _uow.SaveChangesAsync(ct);
            await SendPreRegistrationEmailAsync(email, token, ct);
            throw new ValidationException("email", PreRegistrationEmailSentMessage(email));
        }

        if (user is null)
        {
            if (!string.IsNullOrWhiteSpace(email))
            {
                EnsureCanAccess(email);
                await EnsureHotmartCarenciaAsync(email, ct);
            }
            throw new AccountNotFoundException();
        }

        return await IssueForExistingUserAsync(user, "UserAppleLoggedIn", ct);
    }

    /// <summary>
    /// Development only. Saves the confirmation link and consumes it at once, so localhost
    /// creates the account without an inbox. Production still sends the e-mail.
    /// </summary>
    private async Task<AuthResponse> ConsumeLocalConfirmationAsync(
        PreRegistration pending,
        string rawToken,
        CancellationToken ct)
    {
        _preRegistrations.Add(pending);
        await _uow.SaveChangesAsync(ct);
        return await VerifyEmailAsync(new VerifyEmailRequest(rawToken), ct);
    }

    private static string PreRegistrationEmailSentMessage(string email)
        => $"Enviamos um e-mail de validação para {email}. Abra a mensagem e clique no link em até 7 dias para criar sua conta.";

    private static string PreRegistrationWhatsAppSentMessage(string phone)
        => $"Enviamos uma mensagem no WhatsApp {phone}. Digite o código de 6 dígitos. Ele vale 7 dias.";

    private async Task<AuthResponse> ReuseConfirmedAccountAsync(
        PreRegistration pending,
        User? user,
        CancellationToken ct)
    {
        if (user is null)
            throw new ValidationException("token", "Link inválido ou expirado. Cadastre-se de novo para receber outro.");

        if (pending.ConfirmationCount >= MaxConfirmationClicks)
            throw new ValidationException("token", AlreadyUsedLinkMessage(pending));

        pending.MarkConsumed(user.Id, DateTime.UtcNow);
        pending.RecordConfirmation();
        await _uow.SaveChangesAsync(ct);
        return await PersistSessionAsync(user, "EmailVerifiedReuse", notifyWelcome: false, ct);
    }

    private static string AlreadyUsedLinkMessage(PreRegistration pending)
        => string.IsNullOrEmpty(pending.GoogleId)
            ? "Este link já foi usado. Entre com seu e-mail e senha."
            : "Este link já foi usado. Entre com o Google.";

    private static bool IsRegisterIntent(string? intent)
        => string.Equals(intent?.Trim(), "register", StringComparison.OrdinalIgnoreCase);

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        var hash = _tokens.HashRefreshToken(request.RefreshToken);
        var stored = await _refreshTokens.FindActiveByHashAsync(hash, ct);
        if (stored is null)
            throw new InvalidTokenException();

        stored.Revoke();
        _tenant.Set(stored.UsuarioId);
        var user = await _users.GetByIdAsync(stored.UsuarioId, ct) ?? throw new InvalidTokenException();
        EnsureCanAccess(user.Email);
        if (!user.EmailVerified)
            throw new ValidationException(
                "email",
                "Confirme seu e-mail pelo link que enviamos (válido por 7 dias) para entrar.");
        return await PersistSessionAsync(user, "TokenRefreshed", notifyWelcome: false, ct);
    }

    public async Task<AuthResponse> VerifyEmailAsync(VerifyEmailRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
            throw new ValidationException("token", "Link inválido ou expirado. Cadastre-se de novo para receber outro.");

        var tokenHash = _tokens.HashRefreshToken(request.Token.Trim());

        var pending = await _preRegistrations.FindByTokenHashAsync(tokenHash, ct);
        if (pending is not null)
        {
            if (pending.PromotedUserId is Guid promotedId)
            {
                var promoted = await _users.GetByIdAsync(promotedId, ct)
                    ?? await _users.FindByEmailAsync(pending.Email, ct);
                return await ReuseConfirmedAccountAsync(pending, promoted, ct);
            }

            if (!pending.IsActive(tokenHash))
            {
                _preRegistrations.Remove(pending);
                await _uow.SaveChangesAsync(ct);
                throw new ValidationException("token", "Link expirado. Cadastre-se de novo — o link vale por 7 dias.");
            }

            return await PromotePreRegistrationAsync(pending, ct);
        }

        // Legacy path: user created before pre-registration (e-mail hash on users).
        var user = await _users.FindByEmailVerificationHashAsync(tokenHash, ct);
        if (user is null || !user.EmailVerificationIsActive(tokenHash))
            throw new ValidationException("token", "Link inválido ou expirado. Cadastre-se de novo para receber outro.");

        _tenant.Set(user.Id);
        if (!user.EmailVerified)
        {
            user.MarkEmailVerified();
            AuditRecorder.Record(_audits, _correlation, "User", user.Id, "EmailVerified", new { user.Email });
        }

        return await PersistSessionAsync(user, "EmailVerifiedLogin", notifyWelcome: true, ct);
    }

    public async Task<int> PurgeExpiredPreRegistrationsAsync(CancellationToken ct)
        => await _preRegistrations.DeleteExpiredAsync(DateTime.UtcNow, ct);

    public async Task<ForgotPasswordResponse> RequestPasswordResetAsync(ForgotPasswordRequest request, CancellationToken ct)
    {
        var user = await FindByLoginIdentifierAsync(request.Usuario, ct);
        if (user is null || !_access.Allows(user.Email))
            return new ForgotPasswordResponse(null);

        var cooldown = ConsoleAccess.IsAllowed(user.Email)
            ? OperatorPasswordResetCoolDown
            : PasswordResetCoolDown;

        string? token = null;
        await _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            await _users.LockPasswordResetAsync(user.Id, innerCt);
            _tenant.Set(user.Id);
            await _users.ReloadAsync(user, innerCt);

            if (user.IsPasswordResetCoolingDown(PasswordResetTokenTtl, cooldown, DateTime.UtcNow))
            {
                AuditRecorder.Record(
                    _audits,
                    _correlation,
                    "User",
                    user.Id,
                    "PasswordResetThrottled",
                    new { user.Email, ip = _correlation.ClientIp });
                await _uow.SaveChangesAsync(innerCt);
                return;
            }

            token = NewRawToken();
            user.IssuePasswordReset(_tokens.HashRefreshToken(token), DateTime.UtcNow.Add(PasswordResetTokenTtl));
            AuditRecorder.Record(
                _audits,
                _correlation,
                "User",
                user.Id,
                "PasswordResetRequested",
                new { user.Email, ip = _correlation.ClientIp });
            await _uow.SaveChangesAsync(innerCt);
        }, ct);

        if (token is not null)
        {
            var link = AuthLink("redefinir-senha", token);
            try
            {
                var reset = ConoraEmailCatalog.Reset(link);
                await _email.SendAsync(user.Email, reset.Subject, reset.Content, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Password reset email failed for {Email}.", user.Email);
                throw new ValidationException("usuario", "Não foi possível enviar o e-mail. Tente de novo.");
            }
        }

        return new ForgotPasswordResponse(MaskEmail(user.Email));
    }

    /// <summary>
    /// Local part keeps the first two characters and the last one. Domain keeps only the first character.
    /// </summary>
    internal static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at < 1 || at >= email.Length - 1)
            return "***";

        var local = email[..at];
        var domain = email[(at + 1)..];
        var maskedLocal = local.Length <= 3
            ? local
            : local[..2] + new string('*', local.Length - 3) + local[^1];
        var maskedDomain = domain.Length <= 1
            ? domain
            : domain[0] + new string('*', domain.Length - 1);
        return maskedLocal + "@" + maskedDomain;
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
            throw new ValidationException("password", "Senha deve ter no mínimo 8 caracteres.");

        if (string.IsNullOrWhiteSpace(request.Token))
            throw new ValidationException("token", "Link inválido ou expirado. Peça outro em Esqueci a senha.");

        var tokenHash = _tokens.HashRefreshToken(request.Token.Trim());
        var user = await _users.FindByPasswordResetHashAsync(tokenHash, ct);
        if (user is null || !user.PasswordResetIsActive(tokenHash))
            throw new ValidationException("token", "Link inválido ou expirado. Peça outro em Esqueci a senha.");

        EnsureCanAccess(user.Email);
        user.ApplyPassword(_passwords.Hash(request.Password));
        _tenant.Set(user.Id);
        await _refreshTokens.RevokeAllForUserAsync(ct);
        AuditRecorder.Record(_audits, _correlation, "User", user.Id, "PasswordResetCompleted", new { user.Email });
        await _uow.SaveChangesAsync(ct);
    }

    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct)
    {
        if (_tenant.UsuarioId is not Guid userId)
            throw new ValidationException("password", "Entre de novo para alterar a senha.");

        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
            throw new ValidationException("password", "Senha deve ter no mínimo 8 caracteres.");

        var user = await _users.GetByIdAsync(userId, ct)
            ?? throw new ValidationException("password", "Conta não encontrada.");

        var hasPassword = !string.IsNullOrEmpty(user.PasswordHash);
        if (hasPassword)
        {
            if (string.IsNullOrWhiteSpace(request.CurrentPassword))
                throw new ValidationException("currentPassword", "Informe a senha atual.");
            if (!_passwords.Verify(request.CurrentPassword, user.PasswordHash!))
                throw new ValidationException("currentPassword", "Senha atual não confere.");
            if (_passwords.Verify(request.Password, user.PasswordHash!))
                throw new ValidationException("password", "Escolha uma senha diferente da atual.");
        }

        user.ApplyPassword(_passwords.Hash(request.Password));
        await _refreshTokens.RevokeAllForUserAsync(ct);
        AuditRecorder.Record(_audits, _correlation, "User", user.Id, "PasswordChanged", new { user.Email });
        await _uow.SaveChangesAsync(ct);
    }

    private async Task<User?> FindByLoginIdentifierAsync(string? rawValue, CancellationToken ct)
    {
        var raw = (rawValue ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(raw))
            throw new ValidationException("usuario", "Informe CPF ou e-mail.");

        if (LoginIdentifier.IsEmail(raw))
            return await _users.FindByEmailAsync(raw.ToLowerInvariant(), ct);

        if (BrazilianCpf.TryNormalize(raw, out var cpf))
            return await _users.FindByCpfAsync(cpf, ct);

        throw new ValidationException("usuario", "Informe um CPF ou e-mail válido.");
    }

    public async Task LogoutAsync(CancellationToken ct)
    {
        if (!_tenant.IsAuthenticated)
            return;

        await _refreshTokens.RevokeAllForUserAsync(ct);
        await _uow.SaveChangesAsync(ct);
    }

    private async Task EnsurePreRegistrationSlotAsync(
        string email,
        string? googleId,
        string? appleId,
        CancellationToken ct)
    {
        var removed = new HashSet<Guid>();
        void Drop(PreRegistration? row)
        {
            if (row is null || !removed.Add(row.Id))
                return;
            _preRegistrations.Remove(row);
        }

        Drop(await _preRegistrations.FindByEmailAsync(email, ct));
        if (!string.IsNullOrEmpty(googleId))
            Drop(await _preRegistrations.FindByGoogleIdAsync(googleId, ct));
        if (!string.IsNullOrEmpty(appleId))
            Drop(await _preRegistrations.FindByAppleIdAsync(appleId, ct));

        if (removed.Count > 0)
            await _uow.SaveChangesAsync(ct);
    }

    private void EnsureCanAccess(string? email)
    {
        if (_access.Allows(email))
            return;
        throw new ValidationException("email", RegistrationAccessOptions.ClosedMessage);
    }

    /// <summary>
    /// Hotmart students cannot sign in until 98 days after the purchase.
    /// A non-revoked purchase already past that date allows login.
    /// </summary>
    private async Task EnsureHotmartCarenciaAsync(string? email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email) || _hotmartOptions.ProductId <= 0)
            return;

        var rows = await _hotmart.ListByEmailAsync(
            email.Trim().ToLowerInvariant(),
            _hotmartOptions.ProductId,
            ct);
        var active = rows.Where(p => !p.IsRevoked).ToList();
        if (active.Count == 0)
            return;

        var now = DateTime.UtcNow;
        var openings = active
            .Select(p => HotmartCoursePurchase.AccessAvailableAtUtc(p.AcquiredAt))
            .ToList();
        if (openings.Any(at => at <= now))
            return;

        throw new ValidationException("email", HotmartCoursePurchase.AccessAvailableMessage(openings.Min()));
    }

    private async Task<AuthResponse> PromotePreRegistrationAsync(PreRegistration pending, CancellationToken ct)
    {
        EnsureCanAccess(pending.Email);
        // Race: another device already created this e-mail — sign in without a second account.
        var existing = await _users.FindByEmailAsync(pending.Email, ct);
        if (existing is not null)
            return await ReuseConfirmedAccountAsync(pending, existing, ct);

        if (!string.IsNullOrEmpty(pending.GoogleId)
            && await _users.FindByGoogleIdAsync(pending.GoogleId, ct) is not null)
        {
            _preRegistrations.Remove(pending);
            await _uow.SaveChangesAsync(ct);
            throw new SocialAccountExistsException("Google");
        }

        if (!string.IsNullOrEmpty(pending.AppleId)
            && await _users.FindByAppleIdAsync(pending.AppleId, ct) is not null)
        {
            _preRegistrations.Remove(pending);
            await _uow.SaveChangesAsync(ct);
            throw new SocialAccountExistsException("Apple");
        }

        if (!string.IsNullOrEmpty(pending.Cpf)
            && await _users.FindByCpfAsync(pending.Cpf, ct) is not null)
        {
            _preRegistrations.Remove(pending);
            await _uow.SaveChangesAsync(ct);
            throw new DuplicateCpfException();
        }

        var user = User.Create(pending.Name, pending.Email, pending.Cpf);
        if (!string.IsNullOrEmpty(pending.PasswordHash))
            user.SetPasswordHash(pending.PasswordHash);
        if (!string.IsNullOrEmpty(pending.GoogleId))
            user.SetGoogleId(pending.GoogleId);
        if (!string.IsNullOrEmpty(pending.AppleId))
            user.SetAppleId(pending.AppleId);
        if (pending.IsTrainingStudent)
            user.SetTrainingStudent(true);
        user.MarkEmailVerified();

        var action = !string.IsNullOrEmpty(pending.GoogleId) ? "UserGoogleRegistered"
            : !string.IsNullOrEmpty(pending.AppleId) ? "UserAppleRegistered"
            : "UserRegistered";

        var auth = await CreateVerifiedUserAsync(user, action, notifyWelcome: true, ct);
        pending.MarkConsumed(user.Id, DateTime.UtcNow);
        pending.RecordConfirmation();
        await _uow.SaveChangesAsync(ct);
        return auth;
    }

    private async Task<AuthResponse> CreateVerifiedUserAsync(
        User user,
        string action,
        bool notifyWelcome,
        CancellationToken ct)
    {
        EnsureCanAccess(user.Email);
        user.MarkEmailVerified();
        _users.Add(user);
        _tenant.Set(user.Id);
        AuditRecorder.Record(_audits, _correlation, "User", user.Id, action, new { user.Email, ip = _correlation.ClientIp });
        try
        {
            await _uow.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintViolationException ex) when (ex.ConstraintName.Contains("Email", StringComparison.OrdinalIgnoreCase))
        {
            throw new DuplicateEmailException(user.Email);
        }
        catch (UniqueConstraintViolationException ex) when (ex.ConstraintName.Contains("Cpf", StringComparison.OrdinalIgnoreCase))
        {
            throw new DuplicateCpfException();
        }
        catch (UniqueConstraintViolationException ex) when (ex.ConstraintName.Contains("GoogleId", StringComparison.OrdinalIgnoreCase))
        {
            throw new SocialAccountExistsException("Google");
        }
        catch (UniqueConstraintViolationException ex) when (ex.ConstraintName.Contains("AppleId", StringComparison.OrdinalIgnoreCase))
        {
            throw new SocialAccountExistsException("Apple");
        }

        return await PersistSessionAsync(user, "EmailVerifiedLogin", notifyWelcome, ct);
    }

    private Task<AuthResponse> IssueForExistingUserAsync(User user, string action, CancellationToken ct)
    {
        EnsureCanAccess(user.Email);
        _tenant.Set(user.Id);
        if (!user.EmailVerified)
        {
            // Legacy unverified user rows: ask them to register again under the new flow.
            throw new ValidationException(
                "email",
                "Esta conta ainda não confirmou o e-mail. Cadastre-se de novo para receber um link válido por 7 dias.");
        }

        return PersistSessionAsync(user, action, notifyWelcome: false, ct);
    }

    private static bool IsWhatsAppChannel(string? channel)
    {
        var value = (channel ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(value) || value is "email" or "e-mail")
            return false;
        if (value is "whatsapp")
            return true;
        throw new ValidationException("channel", "Escolha e-mail ou WhatsApp.");
    }

    private static string NormalizeSignupWhatsApp(string? raw)
    {
        var digits = new string((raw ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length is 10 or 11)
            digits = "55" + digits;
        try
        {
            return WhatsAppLink.NormalizePhone(digits);
        }
        catch (ValidationException)
        {
            throw new ValidationException("whatsapp", "Informe o WhatsApp com DDD.");
        }
    }

    private async Task SendSignupWhatsAppAsync(string phone, string code, CancellationToken ct)
    {
        // Authentication template: the same short code fills {{1}} and the copy-code button.
        // The pre-registration still stores the hash of this code and expires in 7 days.
        var result = await _whatsApp.SendTemplateAsync(phone, "conora_validar_conta", [code], code, ct);
        if (!result.Sent)
        {
            _logger.LogWarning("Signup WhatsApp Cloud API failed for {Phone}: {Error}", phone, result.Error);
            throw new ValidationException(
                "whatsapp",
                "Não foi possível enviar a mensagem no WhatsApp. Confira o número e tente de novo.");
        }
    }

    private async Task SendPreRegistrationEmailAsync(string email, string rawToken, CancellationToken ct)
    {
        var link = AuthLink("validar-email", rawToken);
        try
        {
            var verify = ConoraEmailCatalog.Verify(link);
            await _email.SendAsync(email, verify.Subject, verify.Content, ct);
        }
        catch (Exception ex) when (IsMailboxDeliveryFailure(ex))
        {
            _logger.LogWarning(ex, "Pre-registration email bounced for {Email}.", email);
            throw new ValidationException("email", MailboxFullMessage, EmailSuppression.ReasonMailboxFull);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Pre-registration email failed for {Email}.", email);
            throw new ValidationException("email", "Não foi possível enviar o e-mail de validação. Tente de novo.");
        }
    }

    public async Task<SignupDeliveryResponse> SignupDeliveryAsync(string? email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email))
            return new SignupDeliveryResponse(null, null);

        var normalized = email.Trim().ToLowerInvariant();
        var pending = await _preRegistrations.FindByEmailAsync(normalized, ct);
        if (pending is null || pending.ExpiresAtUtc <= DateTime.UtcNow || pending.FirstConsumedAtUtc is not null)
            return new SignupDeliveryResponse(null, null);

        var reason = await _suppressions.FindReasonAsync(normalized, ct);
        if (!string.Equals(reason, EmailSuppression.ReasonMailboxFull, StringComparison.OrdinalIgnoreCase))
            return new SignupDeliveryResponse(null, null);

        return new SignupDeliveryResponse(EmailSuppression.ReasonMailboxFull, MailboxFullMessage);
    }

    private const string MailboxFullMessage =
        "Não foi possível enviar o e-mail porque a caixa postal está cheia ou com problema.";

    private static bool IsMailboxDeliveryFailure(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is System.Net.Mail.SmtpException smtp && smtp.StatusCode is
                System.Net.Mail.SmtpStatusCode.MailboxBusy or
                System.Net.Mail.SmtpStatusCode.MailboxUnavailable or
                System.Net.Mail.SmtpStatusCode.InsufficientStorage)
                return true;

            var text = current.Message;
            if (text.Contains("mailbox full", StringComparison.OrdinalIgnoreCase)
                || text.Contains("over quota", StringComparison.OrdinalIgnoreCase)
                || text.Contains("quota exceeded", StringComparison.OrdinalIgnoreCase)
                || text.Contains("5.2.2", StringComparison.Ordinal)
                || text.Contains("4.2.2", StringComparison.Ordinal)
                || text.Contains("inbox full", StringComparison.OrdinalIgnoreCase)
                || text.Contains("mailbox unavailable", StringComparison.OrdinalIgnoreCase)
                || text.Contains("user unknown", StringComparison.OrdinalIgnoreCase)
                || text.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
                || text.Contains("suppression list", StringComparison.OrdinalIgnoreCase)
                || text.Contains("bounce", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private async Task ApplyTrainingFlagAsync(User user, CancellationToken ct)
    {
        if (await IsTrainingStudentAsync(user.Email, ct))
            user.SetTrainingStudent(true);
    }

    private async Task<bool> IsTrainingStudentAsync(string email, CancellationToken ct)
        => _hotmartOptions.ProductId > 0
           && await _hotmart.HasApprovedAsync(email, _hotmartOptions.ProductId, ct);

    private static string NewRawToken()
        => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static string NewSignupCode()
        => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    private async Task<AuthResponse> PersistSessionAsync(User user, string action, bool notifyWelcome, CancellationToken ct)
    {
        EnsureCanAccess(user.Email);
        await EnsureHotmartCarenciaAsync(user.Email, ct);
        var pair = _tokens.Issue(user.Id, user.Email);
        _refreshTokens.Add(RefreshToken.Create(_tokens.HashRefreshToken(pair.RefreshToken), DateTime.UtcNow.AddDays(14)));
        AuditRecorder.Record(_audits, _correlation, "User", user.Id, action, new { user.Email, ip = _correlation.ClientIp });
        await _uow.SaveChangesAsync(ct);

        if (notifyWelcome)
        {
            try
            {
                var welcome = ConoraEmailCatalog.Welcome(user.Name, $"{PublicWebBase()}/app/");
                await _email.SendAsync(user.Email, welcome.Subject, welcome.Content, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Welcome email failed for {Email}; account created anyway.", user.Email);
            }
        }

        return new AuthResponse(user.Id, user.Email, pair.AccessToken, pair.RefreshToken, pair.AccessExpiresAtUtc);
    }

    private string AuthLink(string page, string token)
        => $"{PublicWebBase()}/app/{page}?token={token}&app=1";

    private string PublicWebBase()
    {
        var configured = _config["App:PublicWebUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
            return configured.TrimEnd('/');
        var cors = _config["Cors:Origins:0"];
        if (!string.IsNullOrWhiteSpace(cors))
            return cors.TrimEnd('/');
        return "https://conora.com.br";
    }
}

using System.Globalization;
using System.Text.Json;
using Conora.Domain;
using Conora.Domain.Catalog;
using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Domain.Services;
using Conora.Repository.Interface;
using Conora.Services.Common;
using Conora.Services.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

public sealed class ReceiptIntakeService
{
    private static readonly TimeSpan DefaultImageTtl = TimeSpan.FromHours(24);
    private static readonly TimeSpan DedupWindow = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The API reads the photo right after the upload. The worker only takes over a reading that has been
    /// stuck for this long (the API stopped in the middle), so the two never read the same photo at once.
    /// </summary>
    internal static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(3);

    private readonly IFinanceRepository _repo;
    private readonly ISupplierStore _suppliers;
    private readonly IReceiptImageStore _images;
    private readonly IUnitOfWork _uow;
    private readonly ITenantContext _tenant;
    private readonly ICorrelationContext _correlation;
    private readonly IAuditEventRepository _audits;
    private readonly ReceiptReader _reader;
    private readonly PlanService _plan;
    private readonly CategoryService _categories;
    private readonly EntryService _entries;
    private readonly AccountService _accounts;
    private readonly BudgetService _budgets;
    private readonly IReceiptOcrQueue _ocrQueue;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ReceiptIntakeService> _logger;
    private readonly TimeSpan _imageTtl;

    public ReceiptIntakeService(
        IFinanceRepository repo,
        ISupplierStore suppliers,
        IReceiptImageStore images,
        IUnitOfWork uow,
        ITenantContext tenant,
        ICorrelationContext correlation,
        IAuditEventRepository audits,
        ReceiptReader reader,
        PlanService plan,
        CategoryService categories,
        EntryService entries,
        AccountService accounts,
        BudgetService budgets,
        IReceiptOcrQueue ocrQueue,
        IServiceScopeFactory scopes,
        IConfiguration configuration,
        ILogger<ReceiptIntakeService> logger)
    {
        _repo = repo;
        _suppliers = suppliers;
        _images = images;
        _uow = uow;
        _tenant = tenant;
        _correlation = correlation;
        _audits = audits;
        _reader = reader;
        _plan = plan;
        _categories = categories;
        _entries = entries;
        _accounts = accounts;
        _budgets = budgets;
        _ocrQueue = ocrQueue;
        _scopes = scopes;
        _logger = logger;
        _imageTtl = TimeSpan.TryParse(configuration["Receipts:ImageTtl"], out var ttl) && ttl > TimeSpan.Zero
            ? ttl
            : DefaultImageTtl;
    }

    public async Task<ReceiptIntakeResponse> CreateAsync(
        Stream image,
        string contentType,
        ReceiptChannel channel,
        CancellationToken ct,
        string? phoneE164 = null,
        ReceiptPurpose purpose = ReceiptPurpose.Expense)
    {
        await _plan.EnsureWritableAsync(ct);

        // The file is judged by its bytes: phones label HEIC photos as JPEG and shares arrive without a type.
        await using var buffer = new MemoryStream();
        await image.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var kind = ReceiptFile.Sniff(bytes);
        if (kind == ReceiptFileKind.Unknown)
            throw new ValidationException("file", "Envie uma foto (JPEG, PNG, WebP ou HEIC) ou um PDF.");
        var limit = kind is ReceiptFileKind.Pdf or ReceiptFileKind.Heic
            ? ReceiptFile.MaxPassThroughBytes
            : ReceiptFile.MaxImageBytes;
        if (bytes.Length > limit)
            throw new ValidationException("file", $"Arquivo muito grande. Envie até {limit / (1024 * 1024)} MB.");

        var mime = ReceiptFile.MimeType(kind);
        buffer.Position = 0;
        var key = await _images.SaveAsync(buffer, mime, ct);
        var intake = ReceiptIntake.Create(channel, key, _imageTtl, phoneE164, purpose);
        _repo.Add(intake);
        AuditRecorder.Record(_audits, _correlation, "ReceiptIntake", intake.Id, "ReceiptIntakeCreated",
            new { channel, purpose, key, mime, declared = contentType, size = bytes.Length });
        await _uow.SaveChangesAsync(ct);

        EnqueueProcess(intake.Id, _tenant.UsuarioId
            ?? throw new UnauthorizedAccessException("Tenant não autenticado."));

        return await ToResponseAsync(intake, ct);
    }

    public async Task<ReceiptIntakeResponse> CreateFromBytesAsync(
        byte[] bytes,
        string contentType,
        ReceiptChannel channel,
        CancellationToken ct,
        string? phoneE164 = null,
        ReceiptPurpose purpose = ReceiptPurpose.Expense)
    {
        await using var stream = new MemoryStream(bytes);
        return await CreateAsync(stream, contentType, channel, ct, phoneE164, purpose);
    }

    public async Task<ReceiptIntakeResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var intake = await _repo.GetAsync<ReceiptIntake>(id, ct)
                     ?? throw new NotFoundException("Recibo", id);
        return await ToResponseAsync(intake, ct);
    }

    public async Task<ReceiptIntakeResponse> ClassifyAsync(Guid id, ClassifyReceiptRequest request, CancellationToken ct)
    {
        await _plan.EnsureWritableAsync(ct);
        var intake = await _repo.GetAsync<ReceiptIntake>(id, ct)
                     ?? throw new NotFoundException("Recibo", id);

        var code = request.CategoryCode.Trim().ToUpperInvariant();
        await _categories.GetByCodeAsync(code, ct);

        Guid? supplierId = null;
        string? cnpj = null;
        var userId = _tenant.UsuarioId
                     ?? throw new UnauthorizedAccessException("Tenant não autenticado.");
        // Prefer CNPJ when present; otherwise remember by normalized supplier name for the next receipt.
        if (!string.IsNullOrWhiteSpace(intake.ExtractedCnpj)
            && BrazilianCnpj.TryNormalize(intake.ExtractedCnpj, out var normalized))
        {
            var supplier = await EnsureSupplierAsync(intake, ct);
            supplier.TrySetClassification(code, userId);
            await _suppliers.UpsertUserCategoryAsync(supplier.Id, userId, code, ct);
            supplierId = supplier.Id;
            cnpj = supplier.Cnpj;
        }
        else if (!string.IsNullOrWhiteSpace(intake.ExtractedName))
        {
            var supplier = await EnsureSupplierByNameAsync(intake.ExtractedName, ct);
            supplier.TrySetClassification(code, userId);
            await _suppliers.UpsertUserCategoryAsync(supplier.Id, userId, code, ct);
            supplierId = supplier.Id;
        }

        intake.SetClassification(code, supplierId);
        AuditRecorder.Record(_audits, _correlation, "ReceiptIntake", intake.Id, "ReceiptClassified",
            new { code, supplierId, cnpj });
        await _uow.SaveChangesAsync(ct);

        await TryAutoPersistAsync(intake, ct);
        intake = await _repo.GetAsync<ReceiptIntake>(id, ct) ?? intake;
        return await ToResponseAsync(intake, ct);
    }

    public async Task<ReceiptIntakeResponse> LinkSupplierAsync(Guid id, LinkSupplierRequest request, CancellationToken ct)
    {
        await _plan.EnsureWritableAsync(ct);
        var intake = await _repo.GetAsync<ReceiptIntake>(id, ct)
                     ?? throw new NotFoundException("Recibo", id);

        var supplier = await _suppliers.GetAsync(request.SupplierId, ct)
                       ?? throw new NotFoundException("Fornecedor", request.SupplierId);

        var userId = _tenant.UsuarioId
                     ?? throw new UnauthorizedAccessException("Tenant não autenticado.");
        var proposed = await _suppliers.GetUserCategoryCodeAsync(supplier.Id, userId, ct)
                       ?? supplier.DefaultCategoryCode;

        intake.AttachSupplier(supplier.Id, proposed);
        await ApplyPreferredBankAccountAsync(intake, supplier.Id, userId, ct);
        if (!string.IsNullOrWhiteSpace(intake.ExtractedName))
            supplier.UpdateName(intake.ExtractedName);

        AuditRecorder.Record(_audits, _correlation, "ReceiptIntake", intake.Id, "ReceiptSupplierLinked",
            new { supplier.Id, supplier.Cnpj, proposed });
        await _uow.SaveChangesAsync(ct);

        await TryAutoPersistAsync(intake, ct);
        intake = await _repo.GetAsync<ReceiptIntake>(id, ct) ?? intake;
        return await ToResponseAsync(intake, ct);
    }

    public async Task<EntryResponse> ConfirmAsync(Guid id, ConfirmReceiptRequest request, CancellationToken ct)
    {
        await _plan.EnsureWritableAsync(ct);
        var intake = await _repo.GetAsync<ReceiptIntake>(id, ct)
                     ?? throw new NotFoundException("Recibo", id);

        if (intake.Purpose == ReceiptPurpose.BudgetBoleto)
            throw new ValidationException("purpose", "Use a confirmação de boleto do orçamento para este recibo.");

        EnsureConfirmable(intake);

        if (intake.SupplierId is null
            && !string.IsNullOrWhiteSpace(intake.ProposedCategoryCode)
            && !string.IsNullOrWhiteSpace(intake.ExtractedCnpj)
            && BrazilianCnpj.TryNormalize(intake.ExtractedCnpj, out _))
        {
            var supplier = await EnsureSupplierAsync(intake, ct);
            intake.AttachSupplier(supplier.Id, intake.ProposedCategoryCode);
        }

        var amount = request.Amount ?? intake.ExtractedAmount
                     ?? throw new ValidationException("amount", "Informe o valor do lançamento.");
        var occurredAt = request.OccurredAt ?? intake.ExtractedOccurredAt
                         ?? throw new ValidationException("occurredAt", "Informe a data.");
        var requestedName = request.Description?.Trim();
        var description = IsPlaceholderDescription(requestedName)
            ? intake.ExtractedName?.Trim()
            : requestedName;
        if (string.IsNullOrWhiteSpace(description))
            throw new ValidationException("description", "Informe o fornecedor.");

        Guid? categoryId = request.CategoryId;
        if (categoryId is null && !string.IsNullOrWhiteSpace(intake.ProposedCategoryCode))
        {
            var category = await _categories.GetByCodeAsync(intake.ProposedCategoryCode, ct);
            categoryId = category.Id;
        }
        if (categoryId is null)
            throw new ValidationException("categoryId", "Informe a categoria.");

        var accountId = request.AccountId
                        ?? intake.SelectedBankAccountId
                        ?? await ResolveFallbackBankAccountAsync(intake, ct)
                        ?? throw new ValidationException("accountId", "Informe a conta bancária.");
        if (intake.SelectedBankAccountId is null)
            intake.SetBankAccount(accountId);

        if (await IsDuplicateAsync(description, amount, occurredAt, ct) && !request.ConfirmDuplicate)
            throw new ValidationException("duplicate",
                "Já existe um lançamento parecido nos últimos minutos. Confirme a duplicata se for intencional.");

        IReadOnlyList<EntryResponse> created = [];
        await _uow.ExecuteInTransactionAsync(async token =>
        {
            created = await _entries.CreateAsync(new CreateEntryRequest(
                EntryType.Expense,
                amount,
                occurredAt,
                description,
                AccountId: accountId,
                CategoryId: categoryId,
                ConfirmDuplicate: request.ConfirmDuplicate,
                PendingDebtIds: request.PendingDebtIds), token);

            if (accountId is Guid usedAccount && intake.SupplierId is Guid supplierId)
            {
                var userId = _tenant.UsuarioId
                             ?? throw new UnauthorizedAccessException("Tenant não autenticado.");
                await _suppliers.UpsertUserBankAccountAsync(supplierId, userId, usedAccount, token);
            }

            intake.Confirm();
            await ClearImageAsync(intake, token);

            AuditRecorder.Record(_audits, _correlation, "ReceiptIntake", intake.Id, "ReceiptConfirmed",
                new { EntryId = created[0].Id, description });
            await _uow.SaveChangesAsync(token);
        }, ct);

        return created[0];
    }

    public async Task<BudgetBoletoConfirmResponse> ConfirmBudgetAsync(
        Guid id,
        ConfirmReceiptRequest request,
        CancellationToken ct)
    {
        await _plan.EnsureWritableAsync(ct);
        var intake = await _repo.GetAsync<ReceiptIntake>(id, ct)
                     ?? throw new NotFoundException("Recibo", id);

        if (intake.Purpose != ReceiptPurpose.BudgetBoleto)
            throw new ValidationException("purpose", "Este recibo não é um boleto de orçamento.");

        EnsureConfirmable(intake);

        var amount = request.Amount ?? intake.ExtractedAmount
                     ?? throw new ValidationException("amount", "Informe o valor do boleto.");
        var dueDate = request.OccurredAt ?? intake.ExtractedOccurredAt
                      ?? throw new ValidationException("occurredAt", "Informe o vencimento do boleto.");

        Guid categoryId;
        if (request.CategoryId is Guid explicitId)
        {
            categoryId = explicitId;
        }
        else if (!string.IsNullOrWhiteSpace(intake.ProposedCategoryCode))
        {
            categoryId = (await _categories.GetByCodeAsync(intake.ProposedCategoryCode, ct)).Id;
        }
        else
        {
            throw new ValidationException("categoryId", "Classifique o fornecedor antes de confirmar o boleto.");
        }

        var category = await _repo.GetAsync<Category>(categoryId, ct)
                       ?? throw new NotFoundException("Conta do plano", categoryId);

        var (ym, planned, expenseDay) = await _budgets.AddPayableFromBoletoAsync(categoryId, amount, dueDate, ct);

        intake.Confirm();
        await ClearImageAsync(intake, ct);
        AuditRecorder.Record(_audits, _correlation, "ReceiptIntake", intake.Id, "BudgetBoletoConfirmed",
            new { ym, categoryId, amount, expenseDay });
        await _uow.SaveChangesAsync(ct);

        return new BudgetBoletoConfirmResponse(intake.Id, ym, categoryId, category.Name, planned, expenseDay);
    }

    /// <summary>Processes OCR for intakes still in Processing (worker / background).</summary>
    public async Task ProcessAsync(Guid intakeId, CancellationToken ct)
    {
        var intake = await _repo.GetAsync<ReceiptIntake>(intakeId, ct);
        if (intake is null || intake.Status != ReceiptIntakeStatus.Processing)
            return;

        try
        {
            var bytes = await _images.ReadAsync(intake.ImageObjectKey, ct);
            if (bytes is null || bytes.Length == 0)
            {
                _logger.LogError("Receipt file {Key} is gone for intake {Id}", intake.ImageObjectKey, intakeId);
                intake.MarkFailed(ReceiptPhotoCopy.SendAgain);
                RecordReading(intake, null, "file missing");
                await _uow.SaveChangesAsync(ct);
                return;
            }

            var reading = await _reader.ReadAsync(bytes, ct);
            if (reading.Outcome is ReceiptReadOutcome.Unavailable or ReceiptReadOutcome.Unsupported)
            {
                // The reader did not answer: say so, instead of blaming the photo.
                _logger.LogError(
                    "Receipt reading {Outcome} for intake {Id}: {Detail}", reading.Outcome, intakeId, reading.Detail);
                intake.MarkFailed(reading.Outcome == ReceiptReadOutcome.Unsupported
                    ? ReceiptPhotoCopy.UnsupportedFile
                    : ReceiptPhotoCopy.ReaderUnavailable);
                RecordReading(intake, reading, null);
                await _uow.SaveChangesAsync(ct);
                return;
            }

            // A missing or unreadable CNPJ is a gap the user can fill. It does not discard the photo.
            // Cupom = has valor pago → expense; boleto = no valor pago → budget. Independent of which screen opened the camera.
            var purposeRerouted = intake.AlignPurposeFromPaidAmount(reading.Paid);

            string? cnpj = reading.Cnpj;
            string? name = reading.Name;
            decimal? amount = reading.Amount;
            DateTime? occurredAt = reading.OccurredAt;

            Guid? supplierId = null;
            string? proposedCode = null;
            Guid? preferredBankAccountId = null;

            if (!string.IsNullOrWhiteSpace(cnpj) && BrazilianCnpj.TryNormalize(cnpj, out var normalized))
            {
                cnpj = normalized;
                var supplier = await _suppliers.FindByCnpjAsync(normalized, ct);
                if (supplier is not null)
                {
                    if (!string.IsNullOrWhiteSpace(name))
                        supplier.UpdateName(name);

                    supplierId = supplier.Id;
                    name ??= supplier.Name;
                    var userId = _tenant.UsuarioId;
                    if (userId is Guid uid)
                    {
                        proposedCode = await _suppliers.GetUserCategoryCodeAsync(supplier.Id, uid, ct)
                                       ?? supplier.DefaultCategoryCode;
                        preferredBankAccountId = await ResolvePreferredBankAccountAsync(supplier.Id, uid, ct);
                    }
                    else
                    {
                        proposedCode = supplier.DefaultCategoryCode;
                    }
                }
                // New valid CNPJ: do not create yet — similar matches are offered on the response.
            }
            else if (string.IsNullOrWhiteSpace(cnpj) && !string.IsNullOrWhiteSpace(name))
            {
                var byName = await _suppliers.FindByNormalizedNameAsync(Supplier.NormalizeName(name), ct);
                if (byName is not null)
                {
                    supplierId = byName.Id;
                    name = byName.Name;
                    var userId = _tenant.UsuarioId;
                    if (userId is Guid uid)
                    {
                        proposedCode = await _suppliers.GetUserCategoryCodeAsync(byName.Id, uid, ct)
                                       ?? byName.DefaultCategoryCode;
                        preferredBankAccountId = await ResolvePreferredBankAccountAsync(byName.Id, uid, ct);
                    }
                    else
                    {
                        proposedCode = byName.DefaultCategoryCode;
                    }
                }
            }
            else
            {
                cnpj = null;
                proposedCode = null;
            }

            intake.ApplyOcr(cnpj, name, amount, occurredAt, supplierId, proposedCode);
            if (!intake.HasRequiredPhotoFields())
                intake.AskManualFill();
            if (preferredBankAccountId is Guid bankId)
                intake.SetBankAccount(bankId);

            // Wrong screen: never auto-save — user must pick account/category on the correct destination.
            if (purposeRerouted)
                intake.RequireUserClassification();

            RecordReading(intake, reading, null);
            _logger.LogInformation(
                "Receipt {Id} read as {Type} by {Model} in {ElapsedMs} ms ({Passes} pass, {Attempts} calls); missing: {Missing}",
                intakeId, reading.DocumentType, reading.Model, reading.ElapsedMs, reading.Passes, reading.Attempts,
                string.Join(",", MissingPhotoFields(intake)));
            await _uow.SaveChangesAsync(ct);

            if (!purposeRerouted)
                await TryAutoPersistAsync(intake, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "OCR failed for intake {Id}", intakeId);
            intake.MarkFailed(ReceiptPhotoCopy.ReaderUnavailable);
            RecordReading(intake, null, ex.GetType().Name);
            await _uow.SaveChangesAsync(ct);
        }
    }

    public async Task<int> ProcessPendingBatchAsync(int take, CancellationToken ct)
    {
        var batch = await _ocrQueue.ListProcessingAsync(take, DateTime.UtcNow.Subtract(StaleAfter), ct);
        var count = 0;
        foreach (var (id, usuarioId) in batch)
        {
            using var scope = _scopes.CreateScope();
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenant.Set(usuarioId);
            var service = scope.ServiceProvider.GetRequiredService<ReceiptIntakeService>();
            await service.ProcessAsync(id, ct);
            try
            {
                // A photo that came by WhatsApp still gets its answer when the worker finishes the reading.
                var whatsapp = scope.ServiceProvider.GetRequiredService<WhatsAppService>();
                await whatsapp.SendReceiptOutcomeAsync(id, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Receipt outcome was not sent for {Id}", id);
            }

            count++;
        }

        return count;
    }

    public async Task<int> PurgeExpiredImagesAsync(CancellationToken ct)
    {
        var expired = await _ocrQueue.ListExpiredImagesAsync(200, ct);
        var count = 0;
        foreach (var (id, usuarioId, key) in expired)
        {
            using var scope = _scopes.CreateScope();
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenant.Set(usuarioId);
            var repo = scope.ServiceProvider.GetRequiredService<IFinanceRepository>();
            var images = scope.ServiceProvider.GetRequiredService<IReceiptImageStore>();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var intake = await repo.GetAsync<ReceiptIntake>(id, ct);
            if (intake is null)
                continue;
            if (!string.IsNullOrWhiteSpace(key))
                await images.DeleteAsync(key, ct);
            intake.ClearImageKey();
            await uow.SaveChangesAsync(ct);
            count++;
        }

        return count;
    }

    public async Task<IReadOnlyList<CategoryResponse>> ListClassifiableCategoriesAsync(CancellationToken ct)
    {
        // ListAsync already hides paid categories on the free tier.
        var all = await _categories.ListAsync(null, false, true, ct);
        return all
            .Where(c => c.AcceptsPosting
                        && c.Code is not null
                        && SystemCategories.IsCashFlowSection(c.Section)
                        && c.Section != CategorySection.Income)
            .ToList();
    }

    public async Task ReopenClassificationAsync(Guid id, CancellationToken ct)
    {
        var intake = await _repo.GetAsync<ReceiptIntake>(id, ct)
                     ?? throw new NotFoundException("Recibo", id);
        intake.ReopenClassification();
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<ReceiptIntake?> FindActiveWhatsAppAsync(string phoneE164, CancellationToken ct)
    {
        var phone = WhatsAppLink.NormalizePhone(phoneE164);
        var items = await _repo.ListAsync<ReceiptIntake>(
            i => i.PhoneE164 == phone
                 && i.WhatsAppAwaiting != WhatsAppReceiptAwaiting.None
                 && (i.Status == ReceiptIntakeStatus.NeedsClassification || i.Status == ReceiptIntakeStatus.Ready),
            ct,
            track: true);
        return items.OrderByDescending(i => i.CreatedAt).FirstOrDefault();
    }

    private async Task TryAutoPersistAsync(ReceiptIntake intake, CancellationToken ct)
    {
        if (intake.Status != ReceiptIntakeStatus.Ready)
            return;
        if (string.IsNullOrWhiteSpace(intake.ProposedCategoryCode))
            return;
        if (!intake.HasRequiredPhotoFields())
            return;
        if (intake.ExtractedAmount is null or <= 0)
            return;

        try
        {
            if (intake.SelectedBankAccountId is null && intake.Purpose != ReceiptPurpose.BudgetBoleto)
            {
                var fallback = await ResolveFallbackBankAccountAsync(intake, ct);
                if (fallback is Guid bankId)
                    intake.SetBankAccount(bankId);
            }

            if (intake.Purpose == ReceiptPurpose.BudgetBoleto)
            {
                if (intake.ExtractedOccurredAt is null)
                    return;
                await ConfirmBudgetAsync(intake.Id, new ConfirmReceiptRequest(), ct);
            }
            else
            {
                await ConfirmAsync(intake.Id, new ConfirmReceiptRequest(), ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Auto-persist skipped for intake {Id}", intake.Id);
        }
    }

    /// <summary>The camera names the file "recibo". That is not the supplier.</summary>
    private static bool IsPlaceholderDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
            return true;
        var stem = Path.GetFileNameWithoutExtension(description.Trim());
        return stem.Equals("recibo", StringComparison.OrdinalIgnoreCase)
               || stem.Equals("foto", StringComparison.OrdinalIgnoreCase)
               || stem.Equals("imagem", StringComparison.OrdinalIgnoreCase)
               || stem.Equals("image", StringComparison.OrdinalIgnoreCase)
               || stem.Equals("img", StringComparison.OrdinalIgnoreCase)
               || stem.Equals("photo", StringComparison.OrdinalIgnoreCase);
    }

    private static void EnsureConfirmable(ReceiptIntake intake)
    {
        if (intake.Status == ReceiptIntakeStatus.NeedsClassification)
            throw new ValidationException("status", "Classifique o fornecedor antes de confirmar.");
        if (intake.Status == ReceiptIntakeStatus.Processing)
            throw new ValidationException("status", "Aguarde o processamento do recibo.");
        if (intake.Status == ReceiptIntakeStatus.Failed)
            throw new ValidationException("status", intake.FailureReason ?? "Falha ao ler o recibo.");
        if (intake.Status == ReceiptIntakeStatus.Confirmed)
            throw new ValidationException("status", "Este recibo já foi lançado.");
    }

    private async Task ClearImageAsync(ReceiptIntake intake, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(intake.ImageObjectKey))
        {
            await _images.DeleteAsync(intake.ImageObjectKey, ct);
            intake.ClearImageKey();
        }
    }

    private async Task ApplyPreferredBankAccountAsync(
        ReceiptIntake intake, Guid supplierId, Guid usuarioId, CancellationToken ct)
    {
        var accountId = await ResolvePreferredBankAccountAsync(supplierId, usuarioId, ct);
        if (accountId is Guid id)
            intake.SetBankAccount(id);
    }

    private async Task<Guid?> ResolveFallbackBankAccountAsync(ReceiptIntake intake, CancellationToken ct)
    {
        var userId = _tenant.UsuarioId
                     ?? throw new UnauthorizedAccessException("Tenant não autenticado.");
        if (intake.SupplierId is Guid supplierId)
        {
            var preferred = await ResolvePreferredBankAccountAsync(supplierId, userId, ct);
            if (preferred is Guid id)
                return id;
        }

        return await ResolveDefaultBankAccountAsync(userId, ct);
    }

    private async Task<Guid?> ResolveDefaultBankAccountAsync(Guid usuarioId, CancellationToken ct)
    {
        var accounts = await _repo.ListAsync<Account>(
            a => a.UsuarioId == usuarioId && !a.IsArchived && a.DeletedAt == null,
            ct);
        if (accounts.Count == 0)
            return null;
        if (accounts.Count == 1)
            return accounts[0].Id;
        return accounts.OrderByDescending(a => a.CreatedAt).Select(a => a.Id).First();
    }

    private async Task<Guid?> ResolvePreferredBankAccountAsync(
        Guid supplierId, Guid usuarioId, CancellationToken ct)
    {
        var preferred = await _suppliers.GetUserBankAccountIdAsync(supplierId, usuarioId, ct);
        if (preferred is null)
            return null;

        var account = await _repo.GetAsync<Account>(preferred.Value, ct);
        if (account is null || account.UsuarioId != usuarioId || account.IsArchived)
            return null;

        return preferred;
    }

    private async Task<Supplier> EnsureSupplierAsync(ReceiptIntake intake, CancellationToken ct)
    {
        if (intake.SupplierId is Guid sid)
        {
            var existing = await _suppliers.GetAsync(sid, ct);
            if (existing is not null)
                return existing;
        }

        if (string.IsNullOrWhiteSpace(intake.ExtractedCnpj)
            || !BrazilianCnpj.TryNormalize(intake.ExtractedCnpj, out var cnpj))
            throw new ValidationException("cnpj", "CNPJ inválido para cadastro global.");

        var supplier = await _suppliers.FindByCnpjAsync(cnpj, ct);
        if (supplier is null)
        {
            supplier = Supplier.Create(intake.ExtractedName ?? $"CNPJ {cnpj}", cnpj);
            _suppliers.Add(supplier);
            await _uow.SaveChangesAsync(ct);
        }

        return supplier;
    }

    private async Task<Supplier> EnsureSupplierByNameAsync(string name, CancellationToken ct)
    {
        var normalized = Supplier.NormalizeName(name);
        var supplier = await _suppliers.FindByNormalizedNameAsync(normalized, ct);
        if (supplier is not null)
            return supplier;

        supplier = Supplier.Create(name, cnpj: null);
        _suppliers.Add(supplier);
        await _uow.SaveChangesAsync(ct);
        return supplier;
    }

    private async Task<bool> IsDuplicateAsync(string description, decimal amount, DateTime occurredAt, CancellationToken ct)
    {
        var from = DateTime.UtcNow.Subtract(DedupWindow);
        var day = occurredAt.Date;
        return await _repo.AnyAsync<Entry>(
            e => e.CreatedAt >= from
                 && e.Amount == amount
                 && e.Description == description
                 && e.OccurredAt.Date == day,
            ct);
    }

    /// <summary>Keeps a trail of every reading, good or bad, so a failed photo can be explained later.</summary>
    private void RecordReading(ReceiptIntake intake, ReceiptReading? reading, string? note)
        => AuditRecorder.Record(_audits, _correlation, "ReceiptIntake", intake.Id, "ReceiptRead", new
        {
            outcome = reading?.Outcome.ToString() ?? "Failed",
            status = intake.Status.ToString(),
            reading?.DocumentType,
            reading?.Paid,
            reading?.Legibility,
            reading?.Model,
            reading?.Passes,
            reading?.Attempts,
            reading?.ElapsedMs,
            missing = MissingPhotoFields(intake),
            hasCnpj = reading?.Cnpj is not null,
            detail = note ?? reading?.Detail
        });

    private void EnqueueProcess(Guid intakeId, Guid usuarioId)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
                tenant.Set(usuarioId);
                var service = scope.ServiceProvider.GetRequiredService<ReceiptIntakeService>();
                await service.ProcessAsync(intakeId, CancellationToken.None);
                var whatsapp = scope.ServiceProvider.GetRequiredService<WhatsAppService>();
                await whatsapp.SendReceiptOutcomeAsync(intakeId, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Background OCR failed for {Id}", intakeId);
            }
        });
    }

    private async Task<ReceiptIntakeResponse> ToResponseAsync(ReceiptIntake intake, CancellationToken ct)
    {
        Guid? categoryId = null;
        string? categoryName = null;
        if (!string.IsNullOrWhiteSpace(intake.ProposedCategoryCode))
        {
            try
            {
                var category = await _categories.GetByCodeAsync(intake.ProposedCategoryCode, ct);
                categoryId = category.Id;
                categoryName = category.Name;
            }
            catch (NotFoundException)
            {
                // code may be stale
            }
        }

        var similar = await BuildSimilarAsync(intake, ct);
        string? budgetYm = null;
        if (intake.Purpose == ReceiptPurpose.BudgetBoleto && intake.ExtractedOccurredAt is DateTime due)
            budgetYm = Competence.From(due);

        return new ReceiptIntakeResponse(
            intake.Id,
            intake.Channel,
            intake.Purpose,
            intake.Status,
            intake.ExtractedCnpj,
            intake.ExtractedName,
            intake.ExtractedAmount,
            intake.ExtractedOccurredAt,
            intake.SupplierId,
            intake.ProposedCategoryCode,
            categoryId,
            categoryName,
            intake.SelectedBankAccountId,
            intake.FailureReason,
            intake.Status == ReceiptIntakeStatus.NeedsClassification,
            similar,
            budgetYm,
            MissingPhotoFields(intake));
    }

    internal static IReadOnlyList<string> MissingPhotoFields(ReceiptIntake intake)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(intake.ExtractedName))
            missing.Add("fornecedor");
        if (intake.ExtractedOccurredAt is null)
            missing.Add("data");
        if (intake.ExtractedAmount is null or <= 0)
            missing.Add("valor");
        return missing;
    }

    public async Task<ReceiptIntakeResponse> AcceptManualFillAsync(Guid id, CancellationToken ct)
    {
        var intake = await _repo.GetAsync<ReceiptIntake>(id, ct)
                     ?? throw new NotFoundException("Recibo", id);
        intake.AcceptManualFill();
        await _uow.SaveChangesAsync(ct);
        return await ToResponseAsync(intake, ct);
    }

    public async Task DeclineManualFillAsync(Guid id, CancellationToken ct)
    {
        var intake = await _repo.GetAsync<ReceiptIntake>(id, ct)
                     ?? throw new NotFoundException("Recibo", id);
        intake.MarkFailed(ReceiptPhotoCopy.ClearerPhoto);
        await _uow.SaveChangesAsync(ct);
    }

    private async Task<IReadOnlyList<SimilarSupplierResponse>> BuildSimilarAsync(
        ReceiptIntake intake,
        CancellationToken ct)
    {
        if (intake.SupplierId is not null || intake.Status == ReceiptIntakeStatus.Confirmed)
            return [];

        var byId = new Dictionary<Guid, SimilarSupplierResponse>();

        if (!string.IsNullOrWhiteSpace(intake.ExtractedCnpj)
            && BrazilianCnpj.TryNormalize(intake.ExtractedCnpj, out var cnpj))
        {
            foreach (var s in await _suppliers.FindSimilarByCnpjAsync(cnpj, 5, ct))
            {
                byId[s.Id] = new SimilarSupplierResponse(
                    s.Id, s.Cnpj, s.Name, s.DefaultCategoryCode, "cnpj");
            }
        }

        if (!string.IsNullOrWhiteSpace(intake.ExtractedName))
        {
            foreach (var s in await _suppliers.FindSimilarByNameAsync(intake.ExtractedName, 5, ct))
            {
                if (byId.ContainsKey(s.Id))
                    continue;
                byId[s.Id] = new SimilarSupplierResponse(
                    s.Id, s.Cnpj, s.Name, s.DefaultCategoryCode, "name");
            }
        }

        return byId.Values.Take(8).ToList();
    }
}

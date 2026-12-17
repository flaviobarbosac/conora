using Conora.Domain.Ports;
using Conora.Services.Billing;
using Conora.Services.CategoryAccess;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Conora.Services;

public static class DependencyInjection
{
    public static IServiceCollection AddServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RegistrationAccessOptions>(configuration.GetSection(RegistrationAccessOptions.SectionName));
        services.AddScoped<UserService>();
        services.AddScoped<AuditService>();
        services.AddScoped<ConsoleService>();
        services.AddScoped<ConsoleGeoService>();
        services.AddScoped<ConsoleAccessAdminService>();
        services.AddScoped<WhatsAppLiveBroadcastService>();
        services.AddScoped<WhatsAppInboundWindowService>();
        services.AddScoped<LiveSessionService>();
        services.AddScoped<ConsoleEmailSendService>();
        services.AddScoped<ConsoleWhatsAppManualService>();
        services.AddScoped<JourneyService>();
        services.AddScoped<AuthService>();
        services.AddScoped<LgpdService>();

        // Finance domain
        services.AddScoped<PlanService>();
        services.AddScoped<HotmartCourseService>();
        services.AddScoped<TrialEndingNoticeService>();
        services.AddScoped<TrialBudgetNudgeService>();
        services.AddScoped<MilestoneNoticeService>();
        services.AddScoped<UsageEmailService>();
        services.AddScoped<EmailPreviewService>();
        services.AddScoped<IStoreSubscriptionBilling, StoreSubscriptionBilling>();
        services.AddScoped<MonthService>();
        services.AddScoped<PendingDebtService>();
        services.AddScoped<MonthCloseCoachService>();
        services.AddScoped<MonthShareService>();
        services.AddScoped<ConsultantAccessService>();
        services.AddScoped<CategoryService>();
        services.AddSingleton<ICategoryAccessPolicyFactory, CategoryAccessPolicyFactory>();
        services.AddScoped<MemberService>();
        services.AddScoped<FamilyGroupService>();
        services.AddHttpClient<ICepLookup, ViaCepLookup>(client =>
        {
            client.BaseAddress = new Uri("https://viacep.com.br/");
            client.Timeout = TimeSpan.FromSeconds(8);
        });
        services.AddScoped<EntryService>();
        services.AddScoped<AccountService>();
        services.AddScoped<CreditCardService>();
        services.AddScoped<BudgetService>();
        services.AddScoped<DiagnosisService>();
        services.AddScoped<ImportService>();
        services.AddScoped<LifeProjectService>();
        services.AddScoped<PatrimonyService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<GamificationService>();
        services.AddScoped<MilestoneEvaluationService>();
        services.AddScoped<GeminiService>();
        services.AddScoped<VoiceCommandService>();
        services.AddScoped<WhatsAppService>();
        services.AddScoped<PushNotificationService>();
        services.AddScoped<Engagement.EngagementDispatchService>();
        services.AddScoped<Engagement.EngagementOrchestrator>();
        services.AddScoped<Engagement.EngagementUserService>();
        services.AddSingleton<Engagement.EngagementPeerDispatch>();
        services.AddScoped<Engagement.FamilyActivityNotifier>();
        services.AddScoped<BudgetAttentionNotifier>();
        services.AddScoped<BillsDueTodayService>();
        services.AddScoped<ReceiptReader>();
        services.AddScoped<ReceiptIntakeService>();
        services.Configure<SesFeedbackOptions>(configuration.GetSection(SesFeedbackOptions.SectionName));
        services.AddSingleton<SnsMessageVerifier>();
        services.AddScoped<SesFeedbackService>();
        services.AddScoped<FeedbackService>();
        services.AddSingleton<HelpService>();
        return services;
    }
}

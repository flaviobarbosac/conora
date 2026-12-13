using Conora.Domain.Ports;
using Conora.Infrastructure;
using Conora.Repository;
using Conora.Services;
using Conora.Worker;
using Conora.Worker.Jobs;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddRepositories();
builder.Services.AddServices(builder.Configuration);
builder.Services.AddScoped<ICorrelationContext, SystemCorrelationContext>();
builder.Services.AddHostedService<LgpdRetentionWorker>();
builder.Services.AddHostedService<LgpdExportNightlyWorker>();
builder.Services.AddHostedService<LgpdExportPurgeWorker>();
builder.Services.AddHostedService<PreRegistrationPurgeWorker>();
builder.Services.AddHostedService<ReceiptOcrWorker>();
builder.Services.AddHostedService<ReceiptImagePurgeWorker>();
builder.Services.AddHostedService<MilestoneNightlyWorker>();
builder.Services.AddHostedService<MilestoneNoticeWorker>();
builder.Services.AddHostedService<HotmartCourseReleaseWorker>();
builder.Services.AddHostedService<TrialEndingNoticeWorker>();
builder.Services.AddHostedService<TrialBudgetNudgeWorker>();
builder.Services.AddHostedService<UsageEmailWorker>();
builder.Services.AddHostedService<BillsDueTodayWorker>();
builder.Services.AddHostedService<WhatsAppLiveBroadcastWorker>();
builder.Services.AddHostedService<WhatsAppInboundWindowPurgeWorker>();

var host = builder.Build();
await host.RunAsync();

using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Exceptions;
using Xunit;

namespace Conora.UnitTests;

public class WhatsAppLiveBroadcastScheduleTests
{
    [Fact]
    public void Cancel_only_works_while_scheduled()
    {
        var job = WhatsAppLiveBroadcastJob.Schedule(
            "[\"convite\"]",
            "[\"00000000-0000-0000-0000-000000000001\"]",
            "[\"subscribed\"]",
            "Live teste",
            "05/12/2026",
            "19h",
            "https://youtu.be/abc",
            DateTime.UtcNow.AddHours(2),
            1);

        job.Cancel();
        Assert.Equal(WhatsAppLiveBroadcastStatus.Cancelled, job.Status);
        Assert.Throws<ValidationException>(() => job.Cancel());
    }

    [Fact]
    public void MarkSent_becomes_failed_when_nothing_went_out()
    {
        var job = WhatsAppLiveBroadcastJob.Schedule(
            "[\"agora\"]",
            "[\"00000000-0000-0000-0000-000000000001\"]",
            "[\"trial\"]",
            "Live agora",
            "",
            "",
            "https://youtu.be/abc",
            DateTime.UtcNow.AddMinutes(30),
            1);

        job.MarkSending();
        job.MarkSent(0, 1, 2, "falha meta");
        Assert.Equal(WhatsAppLiveBroadcastStatus.Failed, job.Status);
        Assert.Equal(2, job.Failed);
    }
}

using Microsoft.Extensions.DependencyInjection;
using WolfWare.MailBridge.Core;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.AiClients;
using WolfWare.MailBridge.Core.Autodiscover;
using WolfWare.MailBridge.Core.Mail;
using WolfWare.MailBridge.Core.Security;
using Xunit;

namespace WolfWare.MailBridge.Tests;

public sealed class BootstrapSmokeTests
{
    [Fact]
    public void Metadata_MatchesOfficialBrandIdentity()
    {
        Assert.Equal("WolfWare Mail Bridge", MailBridgeMetadata.ProductName);
        Assert.Equal("wolfware-mail-bridge", MailBridgeMetadata.Slug);
        Assert.StartsWith("https://", MailBridgeMetadata.OfficialWebsiteUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void ServiceCollection_ResolvesAllCoreBoundedContextsWithoutErrors()
    {
        ServiceCollection services = new();
        services.AddMailBridgeCore();
        using ServiceProvider provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<AccountStore>());
        Assert.NotNull(provider.GetRequiredService<ActivityLogStore>());
        Assert.NotNull(provider.GetRequiredService<MailAutodiscoverService>());
        Assert.NotNull(provider.GetRequiredService<AiClientConfigManager>());
        Assert.NotNull(provider.GetRequiredService<IMailReadService>());
        Assert.NotNull(provider.GetRequiredService<IMailOrganizeService>());
        Assert.NotNull(provider.GetRequiredService<IMailComposeService>());
    }
}

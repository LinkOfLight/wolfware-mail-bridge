using Microsoft.Extensions.DependencyInjection;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.AiClients;
using WolfWare.MailBridge.Core.Autodiscover;
using WolfWare.MailBridge.Core.Mail;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddMailBridgeCore(
        this IServiceCollection services,
        AppDataPaths? paths = null,
        MailExecutionOrigin executionOrigin = MailExecutionOrigin.DesktopApp)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(paths ?? new AppDataPaths());
        services.AddSingleton(new MailExecutionContext(executionOrigin));
        services.AddSingleton<ICredentialProtector, DpapiCredentialProtector>();
        services.AddSingleton<AppPreferencesStore>();
        services.AddSingleton<WebMcpTokenStore>();
        services.AddSingleton<WebMcpClientProfileStore>();
        services.AddSingleton<SendRateLimiter>();
        services.AddSingleton<AccountStore>();
        services.AddSingleton<ActivityLogStore>();

        services.AddSingleton<IDnsLookupClient, DnsLookupClient>();
        services.AddSingleton<IAutoconfigHttpClient, HttpAutoconfigClient>();
        services.AddSingleton<IMailConnectionProbe, MailKitConnectionProbe>();
        services.AddSingleton<MailAutodiscoverService>();

        services.AddSingleton<ImapSessionHelper>();
        services.AddSingleton<IMailReadService, ImapReadService>();
        services.AddSingleton<IMailOrganizeService, ImapOrganizeService>();
        services.AddSingleton<IMailComposeService, ImapSmtpComposeService>();

        services.AddSingleton<AiClientEnvironmentPaths>();
        services.AddSingleton<AiClientConfigManager>();

        return services;
    }
}

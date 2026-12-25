namespace WolfWare.MailBridge.Core.Security;

public enum MailExecutionOrigin
{
    DesktopApp = 0,
    McpAi = 1,
}

public sealed class MailExecutionContext
{
    public MailExecutionContext(MailExecutionOrigin origin = MailExecutionOrigin.DesktopApp)
    {
        Origin = origin;
    }

    public MailExecutionOrigin Origin { get; }

    public bool IsMcpAi => Origin == MailExecutionOrigin.McpAi;
}

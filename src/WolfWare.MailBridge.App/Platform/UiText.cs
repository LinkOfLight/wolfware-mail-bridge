using CommunityToolkit.Mvvm.ComponentModel;
using WolfWare.MailBridge.Core;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App.Platform;

public sealed class UiText : ObservableObject, IDisposable
{
    private readonly AppDataPaths _paths;
    private AppLanguage _language = AppLocalization.CurrentLanguage;
    private bool _disposed;

    public UiText(AppDataPaths paths)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        AppLocalization.LanguageChanged += OnLanguageChanged;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        AppLocalization.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        _language = AppLocalization.CurrentLanguage;
        OnPropertyChanged(string.Empty);
    }

    private string G(string key) => AppLocalization.Get(key, _language);

    // Navegación
    public string NavAccounts => G("Nav_Accounts");
    public string NavMailbox => G("Nav_Mailbox");
    public string NavAiClients => G("Nav_AiClients");
    public string NavPermissions => G("Nav_Permissions");
    public string NavGuide => G("Nav_Guide");
    public string NavAbout => G("Nav_About");
    public string NavA11yName => G("Nav_A11y_Name");

    // Mis cuentas
    public string AccountsTitle => G("Accounts_Title");
    public string AccountsSubtitle => G("Accounts_Subtitle");
    public string AccountsRefreshAll => G("Accounts_RefreshAll");
    public string AccountsAddAccount => G("Accounts_AddAccount");
    public string AccountsEmptyHeader => G("Accounts_EmptyHeader");
    public string AccountsEmptyDesc => G("Accounts_EmptyDesc");
    public string AccountsEmptyAction => G("Accounts_EmptyAction");
    public string AccountsOpenWebmail => G("Accounts_OpenWebmail");
    public string AccountsEdit => G("Accounts_Edit");
    public string AccountsMoreActions => G("Accounts_MoreActions");
    public string AccountsMenuTest => G("Accounts_MenuTest");
    public string AccountsMenuDefault => G("Accounts_MenuDefault");
    public string AccountsMenuDelete => G("Accounts_MenuDelete");
    public string AccountsLiveCountsHeader => G("Accounts_LiveCountsHeader");
    public string AccountsStatTotal => G("Accounts_StatTotal");
    public string AccountsStatInbox => G("Accounts_StatInbox");
    public string AccountsStatUnread => G("Accounts_StatUnread");
    public string AccountsStatDrafts => G("Accounts_StatDrafts");
    public string AccountsStatSent => G("Accounts_StatSent");
    public string AccountsStatTrash => G("Accounts_StatTrash");
    public string AccountsStatJunk => G("Accounts_StatJunk");
    public string AccountsPermHeader => G("Accounts_PermHeader");
    public string AccountsCustomFoldersHeader => G("Accounts_CustomFoldersHeader");
    public string AccountsCustomFoldersDesc => G("Accounts_CustomFoldersDesc");
    public string AccountsGuideBannerTitle => G("Accounts_GuideBannerTitle");
    public string AccountsGuideStep1 => G("Accounts_GuideStep1");
    public string AccountsGuideStep2 => G("Accounts_GuideStep2");
    public string AccountsGuideStep3 => G("Accounts_GuideStep3");
    public string Cancel => G("Accounts_Cancel");

    // Asistente de cuentas
    public string WizardSaveButton => G("Wizard_SaveButton");
    public string WizardStep1Guide => G("Wizard_Step1Guide");
    public string WizardEmailHeader => G("Wizard_EmailHeader");
    public string WizardEmailPlaceholder => G("Wizard_EmailPlaceholder");
    public string WizardPasswordHeader => G("Wizard_PasswordHeader");
    public string WizardPasswordPlaceholder => G("Wizard_PasswordPlaceholder");
    public string WizardDisplayNameHeader => G("Wizard_DisplayNameHeader");
    public string WizardDisplayNamePlaceholder => G("Wizard_DisplayNamePlaceholder");
    public string WizardDetectButton => G("Wizard_DetectButton");
    public string WizardManualExpander => G("Wizard_ManualExpander");
    public string WizardManualGuide => G("Wizard_ManualGuide");
    public string WizardDomainHeader => G("Wizard_DomainHeader");
    public string WizardDomainPlaceholder => G("Wizard_DomainPlaceholder");
    public string WizardUsernameHeader => G("Wizard_UsernameHeader");
    public string WizardUsernamePlaceholder => G("Wizard_UsernamePlaceholder");
    public string WizardIncomingTitle => G("Wizard_IncomingTitle");
    public string WizardOutgoingTitle => G("Wizard_OutgoingTitle");
    public string WizardServerHeader => G("Wizard_ServerHeader");
    public string WizardPortHeader => G("Wizard_PortHeader");
    public string WizardSecurityHeader => G("Wizard_SecurityHeader");
    public string WizardSecuritySsl => G("Wizard_SecuritySsl");
    public string WizardWebmailHeader => G("Wizard_WebmailHeader");
    public string WizardWebmailPlaceholder => G("Wizard_WebmailPlaceholder");
    public string WizardTestManualButton => G("Wizard_TestManualButton");
    public string WizardImapServerA11y => G("Wizard_ImapServerA11y");
    public string WizardImapPortA11y => G("Wizard_ImapPortA11y");
    public string WizardImapSecurityA11y => G("Wizard_ImapSecurityA11y");
    public string WizardSmtpServerA11y => G("Wizard_SmtpServerA11y");
    public string WizardSmtpPortA11y => G("Wizard_SmtpPortA11y");
    public string WizardSmtpSecurityA11y => G("Wizard_SmtpSecurityA11y");

    // Bandeja y borradores (100 % en RAM)
    public string MailboxTitle => G("Mailbox_Title");
    public string MailboxSubtitle => G("Mailbox_Subtitle");
    public string MailboxRamGuideBanner => G("Mailbox_RamGuideBanner");
    public string MailboxEmptyAccountsHeader => G("Mailbox_EmptyAccountsHeader");
    public string MailboxEmptyAccountsDesc => G("Mailbox_EmptyAccountsDesc");
    public string MailboxAccountPlaceholder => G("Mailbox_AccountPlaceholder");
    public string MailboxFolderPlaceholder => G("Mailbox_FolderPlaceholder");
    public string MailboxRefresh => G("Mailbox_Refresh");
    public string MailboxNewDraft => G("Mailbox_NewDraft");
    public string MailboxClearRam => G("Mailbox_ClearRam");
    public string MailboxClearRamTip => G("Mailbox_ClearRamTip");
    public string MailboxSearchPlaceholder => G("Mailbox_SearchPlaceholder");
    public string MailboxSearchButton => G("Mailbox_SearchButton");
    public string MailboxPrevPage => G("Mailbox_PrevPage");
    public string MailboxNextPage => G("Mailbox_NextPage");
    public string MailboxEmptyDetailTitle => G("Mailbox_EmptyDetailTitle");
    public string MailboxEmptyDetailDesc => G("Mailbox_EmptyDetailDesc");
    public string MailboxFromPrefix => G("Mailbox_FromPrefix");
    public string MailboxDatePrefix => G("Mailbox_DatePrefix");
    public string MailboxToPrefix => G("Mailbox_ToPrefix");
    public string MailboxCcPrefix => G("Mailbox_CcPrefix");
    public string MailboxMoveTrash => G("Mailbox_MoveTrash");
    public string MailboxAttachmentsTitle => G("Mailbox_AttachmentsTitle");
    public string MailboxDownloadAttachment => G("Mailbox_DownloadAttachment");
    public string MailboxDraftToHeader => G("Mailbox_DraftToHeader");
    public string MailboxDraftToPlaceholder => G("Mailbox_DraftToPlaceholder");
    public string MailboxDraftCcHeader => G("Mailbox_DraftCcHeader");
    public string MailboxDraftBccHeader => G("Mailbox_DraftBccHeader");
    public string MailboxDraftSubjectHeader => G("Mailbox_DraftSubjectHeader");
    public string MailboxDraftSubjectPlaceholder => G("Mailbox_DraftSubjectPlaceholder");
    public string MailboxDraftBodyHeader => G("Mailbox_DraftBodyHeader");
    public string MailboxSaveDraft => G("Mailbox_SaveDraft");
    public string MailboxSendNow => G("Mailbox_SendNow");
    public string MailboxDeleteDraft => G("Mailbox_DeleteDraft");
    public string MailboxMessagesListA11y => G("Mailbox_MessagesListA11y");

    // Conectar con tus IAs
    public string AiPageTitle => G("AiPage_Title");
    public string AiPageSubtitle => G("AiPage_Subtitle");
    public string AiPageRedetect => G("AiPage_Redetect");
    public string AiPageSupportedTitle => G("AiPage_SupportedTitle");
    public string AiPageOtherTitle => G("AiPage_OtherTitle");
    public string AiPageUniversalHeader => G("AiPage_UniversalHeader");
    public string AiPageUniversalDesc => G("AiPage_UniversalDesc");
    public string AiPageCopyJson => G("AiPage_CopyJson");
    public string AiPageCopyToml => G("AiPage_CopyToml");
    public string AiPageCopyStdio => G("AiPage_CopyStdio");
    public string AiPageJsonCardHeader => G("AiPage_JsonCardHeader");
    public string AiPageJsonCardDesc => G("AiPage_JsonCardDesc");
    public string AiPageTomlCardHeader => G("AiPage_TomlCardHeader");
    public string AiPageTomlCardDesc => G("AiPage_TomlCardDesc");
    public string AiPageStdioCardHeader => G("AiPage_StdioCardHeader");
    public string AiPageStdioCardDesc => G("AiPage_StdioCardDesc");
    public string AiPagePromptsHeader => G("AiPage_PromptsHeader");
    public string AiPagePromptsDesc => G("AiPage_PromptsDesc");
    public string AiPageCopySupervised => G("AiPage_CopySupervised");
    public string AiPageCopyAutonomous => G("AiPage_CopyAutonomous");
    public string AiPageSupervisedCardHeader => G("AiPage_SupervisedCardHeader");
    public string AiPageSupervisedCardDesc => G("AiPage_SupervisedCardDesc");
    public string AiPageAutonomousCardHeader => G("AiPage_AutonomousCardHeader");
    public string AiPageAutonomousCardDesc => G("AiPage_AutonomousCardDesc");
    public string AiPageJsonTextBoxA11y => G("AiPage_JsonTextBoxA11y");
    public string AiPageTomlTextBoxA11y => G("AiPage_TomlTextBoxA11y");
    public string AiPageStdioTextBoxA11y => G("AiPage_StdioTextBoxA11y");
    public string AiPageSupervisedPromptA11y => G("AiPage_SupervisedPromptA11y");
    public string AiPageAutonomousPromptA11y => G("AiPage_AutonomousPromptA11y");

    // Permisos y actividad
    public string PermPageTitle => G("PermPage_Title");
    public string PermPageSubtitle => G("PermPage_Subtitle");
    public string PermPageWindowsSection => G("PermPage_WindowsSection");
    public string PermPageLanguageHeader => G("PermPage_LanguageHeader");
    public string PermPageLanguageDesc => G("PermPage_LanguageDesc");
    public string PermPageLanguageAuto => G("PermPage_LanguageAuto");
    public string PermPageLanguageEs => G("PermPage_LanguageEs");
    public string PermPageLanguageEn => G("PermPage_LanguageEn");
    public string PermPageBackdropHeader => G("PermPage_BackdropHeader");
    public string PermPageBackdropDesc => G("PermPage_BackdropDesc");
    public string PermPageBackdropMicaAlt => G("PermPage_BackdropMicaAlt");
    public string PermPageBackdropMica => G("PermPage_BackdropMica");
    public string PermPageBackdropAcrylic => G("PermPage_BackdropAcrylic");
    public string PermPageThemeHeader => G("PermPage_ThemeHeader");
    public string PermPageThemeDesc => G("PermPage_ThemeDesc");
    public string PermPageThemeSystem => G("PermPage_ThemeSystem");
    public string PermPageThemeLight => G("PermPage_ThemeLight");
    public string PermPageThemeDark => G("PermPage_ThemeDark");
    public string PermPageStartupHeader => G("PermPage_StartupHeader");
    public string PermPageStartupOpenSettings => G("PermPage_StartupOpenSettings");
    public string PermPageTrayHeader => G("PermPage_TrayHeader");
    public string PermPageTrayDesc => G("PermPage_TrayDesc");
    public string PermPageOn => G("PermPage_On");
    public string PermPageOff => G("PermPage_Off");
    public string PermPageAccountsSection => G("PermPage_AccountsSection");
    public string PermPageNoAccountsHeader => G("PermPage_NoAccountsHeader");
    public string PermPageNoAccountsDesc => G("PermPage_NoAccountsDesc");
    public string PermPageAccountCardDesc => G("PermPage_AccountCardDesc");
    public string PermPageAutonomousBtn => G("PermPage_AutonomousBtn");
    public string PermPageAutonomousTip => G("PermPage_AutonomousTip");
    public string PermPageSaveBtn => G("PermPage_SaveBtn");
    public string PermPageLevelHeader => G("PermPage_LevelHeader");
    public string PermPageLevelDesc => G("PermPage_LevelDesc");
    public string PermPageLevel0 => G("PermPage_Level0");
    public string PermPageLevel1 => G("PermPage_Level1");
    public string PermPageLevel2 => G("PermPage_Level2");
    public string PermPageConfirmHeader => G("PermPage_ConfirmHeader");
    public string PermPageConfirmDesc => G("PermPage_ConfirmDesc");
    public string PermPageProtected => G("PermPage_Protected");
    public string PermPageDirect => G("PermPage_Direct");
    public string PermPageActivitySection => G("PermPage_ActivitySection");
    public string PermPageClearHistory => G("PermPage_ClearHistory");
    public string PermPageNoActivityHeader => G("PermPage_NoActivityHeader");
    public string PermPageNoActivityDesc => G("PermPage_NoActivityDesc");

    // Guía visual
    public string GuideTitle => G("Guide_Title");
    public string GuideSubtitle => G("Guide_Subtitle");
    public string GuideDiagramTitle => G("Guide_DiagramTitle");
    public string GuideNode1Title => G("Guide_Node1Title");
    public string GuideNode1Desc => G("Guide_Node1Desc");
    public string GuideNode2Title => G("Guide_Node2Title");
    public string GuideNode2Desc => G("Guide_Node2Desc");
    public string GuideNode3Title => G("Guide_Node3Title");
    public string GuideNode3Desc => G("Guide_Node3Desc");
    public string GuideStepsTitle => G("Guide_StepsTitle");
    public string GuideStep1Header => G("Guide_Step1Header");
    public string GuideStep1Desc => G("Guide_Step1Desc");
    public string GuideStep1Btn => G("Guide_Step1Btn");
    public string GuideStep2Header => G("Guide_Step2Header");
    public string GuideStep2Desc => G("Guide_Step2Desc");
    public string GuideStep2Btn => G("Guide_Step2Btn");
    public string GuideStep3Header => G("Guide_Step3Header");
    public string GuideStep3Desc => G("Guide_Step3Desc");
    public string GuideStep3Btn => G("Guide_Step3Btn");
    public string GuideStep4Header => G("Guide_Step4Header");
    public string GuideStep4Desc => G("Guide_Step4Desc");
    public string GuideStep4Btn => G("Guide_Step4Btn");
    public string GuideModesTitle => G("Guide_ModesTitle");
    public string GuideModeSupervisedTitle => G("Guide_ModeSupervisedTitle");
    public string GuideModeSupervisedDesc => G("Guide_ModeSupervisedDesc");
    public string GuideModeAutoTitle => G("Guide_ModeAutoTitle");
    public string GuideModeAutoDesc => G("Guide_ModeAutoDesc");
    public string GuideFaqTitle => G("Guide_FaqTitle");
    public string GuideFaq1Header => G("Guide_Faq1Header");
    public string GuideFaq1Desc => G("Guide_Faq1Desc");
    public string GuideFaq2Header => G("Guide_Faq2Header");
    public string GuideFaq2Desc => G("Guide_Faq2Desc");
    public string GuideFaq3Header => G("Guide_Faq3Header");
    public string GuideFaq3Desc => G("Guide_Faq3Desc");
    public string GuideStep5Header => G("Guide_Step5Header");
    public string GuideStep5Desc => G("Guide_Step5Desc");
    public string GuideStep5Btn => G("Guide_Step5Btn");
    public string GuideFaq4Header => G("Guide_Faq4Header");
    public string GuideFaq4Desc => G("Guide_Faq4Desc");
    public string GuideFaq5Header => G("Guide_Faq5Header");
    public string GuideFaq5Desc => G("Guide_Faq5Desc");
    public string GuideFaq6Header => G("Guide_Faq6Header");
    public string GuideFaq6Desc => G("Guide_Faq6Desc");

    // Acerca de
    public string AboutSubtitle => G("About_Subtitle");
    public string AboutVersionHeader => G("About_VersionHeader");
    public string AboutVersionDesc => AppLocalization.Format("About_VersionDesc", _language, MailBridgeMetadata.Version);
    public string AboutWebsiteHeader => G("About_WebsiteHeader");
    public string AboutOpenWebsite => G("About_OpenWebsite");
    public string AboutRepoHeader => G("About_RepoHeader");
    public string AboutOpenRepo => G("About_OpenRepo");
    public string AboutStorageHeader => G("About_StorageHeader");
    public string AboutStorageDesc => AppLocalization.Format("About_StorageDesc", _language, FormatDisplayVaultPath(_paths.RootDirectory));
    public string AboutLicenseHeader => G("About_LicenseHeader");
    public string AboutTermsHeader => G("About_TermsHeader");
    public string AboutTermsDesc => G("About_TermsDesc");

    // Botón de emergencia, carpetas ocultas, límites y puente Web MCP
    public string ShellAiPausedBannerTitle => G("Shell_AiPausedBannerTitle");
    public string ShellAiPausedBannerMsg => G("Shell_AiPausedBannerMsg");
    public string ShellAiPausedResumeBtn => G("Shell_AiPausedResumeBtn");
    public string PermPageKillSwitchSection => G("PermPage_KillSwitchSection");
    public string PermPageKillSwitchHeader => G("PermPage_KillSwitchHeader");
    public string PermPageKillSwitchDesc => G("PermPage_KillSwitchDesc");
    public string PermPageKillSwitchStopBtn => G("PermPage_KillSwitchStopBtn");
    public string PermPageKillSwitchResumeBtn => G("PermPage_KillSwitchResumeBtn");
    public string PermPageOutboxHeader => G("PermPage_OutboxHeader");
    public string PermPageOutboxDesc => G("PermPage_OutboxDesc");
    public string PermPageOutboxFolderHeader => G("PermPage_OutboxFolderHeader");
    public string PermPageOutboxFolderDesc => G("PermPage_OutboxFolderDesc");
    public string PermPageOutboxOpenFolderBtn => G("PermPage_OutboxOpenFolderBtn");
    public string PermPageOutboxSaveBtn => G("PermPage_OutboxSaveBtn");
    public string PermPageBlockSpamHeader => G("PermPage_BlockSpamHeader");
    public string PermPageBlockSpamDesc => G("PermPage_BlockSpamDesc");
    public string PermPageHiddenFoldersHeader => G("PermPage_HiddenFoldersHeader");
    public string PermPageHiddenFoldersDesc => G("PermPage_HiddenFoldersDesc");
    public string PermPageHiddenFoldersPlaceholder => G("PermPage_HiddenFoldersPlaceholder");
    public string PermPageRateLimitHeader => G("PermPage_RateLimitHeader");
    public string PermPageRateLimitDesc => G("PermPage_RateLimitDesc");
    public string PermPageAttachConfirmHeader => G("PermPage_AttachConfirmHeader");
    public string PermPageAttachConfirmDesc => G("PermPage_AttachConfirmDesc");
    public string AiPageWebTitle => G("AiPage_WebTitle");
    public string AiPageWebCardHeader => G("AiPage_WebCardHeader");
    public string AiPageWebCardDesc => G("AiPage_WebCardDesc");
    public string AiPageWebPortHeader => G("AiPage_WebPortHeader");
    public string AiPageWebPortDesc => G("AiPage_WebPortDesc");
    public string AiPageWebTokenHeader => G("AiPage_WebTokenHeader");
    public string AiPageWebTokenDesc => G("AiPage_WebTokenDesc");
    public string AiPageWebCopyEndpoint => G("AiPage_WebCopyEndpoint");
    public string AiPageWebCopyToken => G("AiPage_WebCopyToken");
    public string AiPageWebRotateToken => G("AiPage_WebRotateToken");
    public string AiPageWebChatGptHeader => G("AiPage_WebChatGptHeader");
    public string AiPageWebChatGptDesc => G("AiPage_WebChatGptDesc");
    public string AiPageWebClaudeHeader => G("AiPage_WebClaudeHeader");
    public string AiPageWebClaudeDesc => G("AiPage_WebClaudeDesc");
    public string AiPageWebHttpJsonHeader => G("AiPage_WebHttpJsonHeader");
    public string AiPageWebHttpJsonDesc => G("AiPage_WebHttpJsonDesc");
    public string AiPageWebCopyOpenAiCmd => G("AiPage_WebCopyOpenAiCmd");
    public string AiPageWebCopyCloudflareCmd => G("AiPage_WebCopyCloudflareCmd");
    public string AiPageWebCopyHttpJson => G("AiPage_WebCopyHttpJson");
    public string AiPageWebPublicUrlHeader => G("AiPage_WebPublicUrlHeader");
    public string AiPageWebPublicUrlDesc => G("AiPage_WebPublicUrlDesc");
    public string AiPageWebPublicUrlPlaceholder => G("AiPage_WebPublicUrlPlaceholder");
    public string AiPageWebPublicUrlSaveBtn => G("AiPage_WebPublicUrlSaveBtn");
    public string AiPageWebUsersHeader => G("AiPage_WebUsersHeader");
    public string AiPageWebUsersDesc => G("AiPage_WebUsersDesc");
    public string AiPageWebUserNamePlaceholder => G("AiPage_WebUserNamePlaceholder");
    public string AiPageWebUserCreateBtn => G("AiPage_WebUserCreateBtn");
    public string AiPageWebUserCopyCodeBtn => G("AiPage_WebUserCopyCodeBtn");
    public string AiPageWebUserRotateBtn => G("AiPage_WebUserRotateBtn");
    public string AiPageWebUserDeleteBtn => G("AiPage_WebUserDeleteBtn");
    public string AiPageWebUserNoProfiles => G("AiPage_WebUserNoProfiles");

    private static string FormatDisplayVaultPath(string fullPath)
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData)
            && fullPath.StartsWith(localAppData, StringComparison.OrdinalIgnoreCase))
        {
            return "%LOCALAPPDATA%" + fullPath[localAppData.Length..];
        }

        return fullPath;
    }
}

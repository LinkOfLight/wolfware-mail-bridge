using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.AiClients;
using WolfWare.MailBridge.Core.Mail;
using WolfWare.MailBridge.Core.Security;
using WolfWare.MailBridge.McpServer;
using WolfWare.MailBridge.McpServer.Tools;
using Xunit;

namespace WolfWare.MailBridge.Tests;

public sealed class HardeningAndWebMcpTests : IDisposable
{
    private static readonly string[] ExpectedParsedFolders = ["Bancos", "Nóminas", "Privado"];
    private static readonly string[] HttpPortArgs = ["--http", "--port", "40123"];
    private static readonly string[] PinnedAccountArgs = ["--account", "maria@example.org"];
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"wwmb-hard-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public void FolderAccessPolicy_BlocksSpamAndHiddenFoldersForAiWhileAllowingDesktopApp()
    {
        MailAccount account = CreateAccount(new AccountPermissions(
            AccountPermissionLevel.FullAccess,
            RequireConfirmationBeforeSendOrDelete: false,
            BlockSpamFolder: true,
            HiddenFolders: ["Bancos", "Nóminas/2026"]));

        Assert.False(FolderAccessPolicy.Evaluate(account, FolderRole.Junk, "Spam", "Spam", MailExecutionOrigin.McpAi).IsAllowed);
        Assert.True(FolderAccessPolicy.Evaluate(account, FolderRole.Junk, "Spam", "Spam", MailExecutionOrigin.DesktopApp).IsAllowed);

        Assert.False(FolderAccessPolicy.Evaluate(account, FolderRole.Custom, "Bancos", "Bancos", MailExecutionOrigin.McpAi).IsAllowed);
        Assert.False(FolderAccessPolicy.Evaluate(account, FolderRole.Custom, "Bancos/Extractos", "Extractos", MailExecutionOrigin.McpAi).IsAllowed);
        Assert.False(FolderAccessPolicy.Evaluate(account, FolderRole.Custom, "INBOX.Bancos.Extractos", "Extractos", MailExecutionOrigin.McpAi).IsAllowed);
        Assert.False(FolderAccessPolicy.Evaluate(account, FolderRole.Custom, "Trabajo/Bancos/2026", "2026", MailExecutionOrigin.McpAi).IsAllowed);
        Assert.False(FolderAccessPolicy.Evaluate(account, FolderRole.Custom, "Nóminas/2026", "2026", MailExecutionOrigin.McpAi).IsAllowed);
        Assert.False(FolderAccessPolicy.Evaluate(account, FolderRole.Custom, "INBOX.Nóminas.2026", "2026", MailExecutionOrigin.McpAi).IsAllowed);
        Assert.True(FolderAccessPolicy.Evaluate(account, FolderRole.Inbox, "INBOX", "INBOX", MailExecutionOrigin.McpAi).IsAllowed);
        Assert.True(FolderAccessPolicy.Evaluate(account, FolderRole.Custom, "Proyectos", "Proyectos", MailExecutionOrigin.McpAi).IsAllowed);

        MailAccount spamAllowed = CreateAccount(new AccountPermissions(
            AccountPermissionLevel.FullAccess,
            BlockSpamFolder: false));
        Assert.True(FolderAccessPolicy.Evaluate(spamAllowed, FolderRole.Junk, "Spam", "Spam", MailExecutionOrigin.McpAi).IsAllowed);

        IReadOnlyList<string> parsed = FolderAccessPolicy.ParseHiddenFoldersInput(" Bancos ; Nóminas , bancos \n Privado ");
        Assert.Equal(ExpectedParsedFolders, parsed);
        Assert.Equal("Bancos, Nóminas, Privado", FolderAccessPolicy.FormatHiddenFolders(parsed));
    }

    [Fact]
    public void PermissionGuard_RequiresDraftReviewForAttachmentsEvenInAutonomousModeWhenEnabled()
    {
        MailAccount autonomousProtectedAttach = CreateAccount(AccountPermissions.FullAutonomousPreset);

        Assert.True(PermissionGuard.Evaluate(
            autonomousProtectedAttach,
            MailOperationKind.Send,
            userConfirmed: false,
            hasAttachments: false).IsAllowed);

        Assert.Equal(
            PermissionOutcome.CreateDraftInsteadOfSend,
            PermissionGuard.Evaluate(
                autonomousProtectedAttach,
                MailOperationKind.Send,
                userConfirmed: false,
                hasAttachments: true).Outcome);

        MailAccount autonomousUnrestricted = CreateAccount(
            AccountPermissions.FullAutonomousPreset with { RequireConfirmationForAttachments = false });
        Assert.True(PermissionGuard.Evaluate(
            autonomousUnrestricted,
            MailOperationKind.Send,
            userConfirmed: false,
            hasAttachments: true).IsAllowed);
    }

    [Fact]
    public void SendRateLimiter_EnforcesSlidingOneHourWindowAndRecoversAfterExpiry()
    {
        AppDataPaths paths = new(_tempRoot);
        AdjustableTimeProvider clock = new(new DateTimeOffset(2026, 12, 25, 10, 0, 0, TimeSpan.Zero));
        SendRateLimiter limiter = new(paths, clock);

        Assert.True(limiter.TryAcquireSlot("acc-1", maxSendsPerHour: 2, out Guid slot1).IsAllowed);
        Assert.NotEqual(Guid.Empty, slot1);
        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True(limiter.TryAcquireSlot("acc-1", maxSendsPerHour: 2, out Guid slot2).IsAllowed);

        PermissionDecision blocked = limiter.TryAcquireSlot("acc-1", maxSendsPerHour: 2, out Guid deniedSlot);
        Assert.Equal(PermissionOutcome.Denied, blocked.Outcome);
        Assert.Equal(Guid.Empty, deniedSlot);
        Assert.Equal(2, limiter.GetRecentSendCount("acc-1"));

        // Liberar slot tras error previo a SMTP devuelve el cupo inmediatamente
        limiter.ReleaseSlot("acc-1", slot2);
        Assert.Equal(1, limiter.GetRecentSendCount("acc-1"));
        Assert.True(limiter.TryAcquireSlot("acc-1", maxSendsPerHour: 2, out _).IsAllowed);
        Assert.Equal(PermissionOutcome.Denied, limiter.Evaluate("acc-1", maxSendsPerHour: 2).Outcome);

        // Otras cuentas y cuentas sin límite (0) no quedan afectadas
        Assert.True(limiter.Evaluate("acc-2", maxSendsPerHour: 2).IsAllowed);
        Assert.True(limiter.Evaluate("acc-1", maxSendsPerHour: 0).IsAllowed);

        // Tras expirar el primer envío (+51 min desde el segundo = 61 min desde el primero), vuelve a permitir
        clock.Advance(TimeSpan.FromMinutes(51));
        Assert.True(limiter.Evaluate("acc-1", maxSendsPerHour: 2).IsAllowed);
    }

    [Fact]
    public void AttachmentPathGuard_RestrictsUploadsToApprovedOutboxDirectoryWhenConfigured()
    {
        string outboxDir = Path.Combine(_tempRoot, "Outbox");
        string otherDir = Path.Combine(_tempRoot, "Other");
        Directory.CreateDirectory(outboxDir);
        Directory.CreateDirectory(otherDir);

        string allowedFile = Path.Combine(outboxDir, "presupuesto.txt");
        string outsideFile = Path.Combine(otherDir, "privado.txt");
        File.WriteAllText(allowedFile, "ok", Encoding.UTF8);
        File.WriteAllText(outsideFile, "fuera", Encoding.UTF8);

        string validated = AttachmentPathGuard.ValidateLocalUploadAttachmentPath(
            allowedFile,
            protectedRootDirectory: null,
            maxSizeBytes: AttachmentPathGuard.DefaultMaxAttachmentBytes,
            allowedUploadDirectory: outboxDir);
        Assert.Equal(Path.GetFullPath(allowedFile), validated);

        Assert.Throws<InvalidOperationException>(() =>
            AttachmentPathGuard.ValidateLocalUploadAttachmentPath(
                outsideFile,
                protectedRootDirectory: null,
                maxSizeBytes: AttachmentPathGuard.DefaultMaxAttachmentBytes,
                allowedUploadDirectory: outboxDir));
    }

    [Fact]
    public void AttachmentContentExtractor_ExtractsTextDocxXlsxImagesAndRejectsXxeAndSvg()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;

        // 1. Texto plano con truncado
        string longText = new('A', 1200);
        ReadAttachmentResultDto txt = AttachmentContentExtractor.Extract("notas.txt", "text/plain", Encoding.UTF8.GetBytes(longText), maxChars: 600, cancellationToken: ct);
        Assert.Equal(AttachmentContentKind.Text, txt.Kind);
        Assert.True(txt.WasTruncated);
        Assert.Equal(600, txt.ExtractedText?.Length);

        // 2. DOCX nativo en RAM (incluye nodos <w:t> adyacentes sin espacios para verificar máquina de estados XML)
        byte[] docxBytes = BuildZip(new Dictionary<string, string>
        {
            ["word/document.xml"] = """
                <?xml version="1.0" encoding="UTF-8"?>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                  <w:body>
                    <w:p><w:r><w:t>Factura </w:t><w:t>2026-001</w:t></w:r></w:p>
                    <w:p><w:r><w:t>Importe total: 450 EUR</w:t></w:r></w:p>
                  </w:body>
                </w:document>
                """,
        });
        ReadAttachmentResultDto docx = AttachmentContentExtractor.Extract(
            "factura.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            docxBytes,
            cancellationToken: ct);
        Assert.Equal(AttachmentContentKind.Text, docx.Kind);
        Assert.Contains("Factura 2026-001", docx.ExtractedText, StringComparison.Ordinal);
        Assert.Contains("450 EUR", docx.ExtractedText, StringComparison.Ordinal);

        // 3. DOCX con XXE debe fallar cerrado (nunca resolver DTD)
        byte[] xxeDocxBytes = BuildZip(new Dictionary<string, string>
        {
            ["word/document.xml"] = """
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE foo [ <!ENTITY xxe SYSTEM "file:///C:/Windows/win.ini"> ]>
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                  <w:body><w:p><w:r><w:t>&xxe;</w:t></w:r></w:p></w:body>
                </w:document>
                """,
        });
        ReadAttachmentResultDto xxe = AttachmentContentExtractor.Extract(
            "evil.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            xxeDocxBytes,
            cancellationToken: ct);
        Assert.Equal(AttachmentContentKind.Unsupported, xxe.Kind);
        Assert.Null(xxe.ExtractedText);

        // 4. XLSX nativo en RAM con sharedStrings + inline numbers
        byte[] xlsxBytes = BuildZip(new Dictionary<string, string>
        {
            ["xl/sharedStrings.xml"] = """
                <?xml version="1.0" encoding="UTF-8"?>
                <sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                  <si><t>Concepto</t></si>
                  <si><t>Soporte Anual</t></si>
                </sst>
                """,
            ["xl/worksheets/sheet1.xml"] = """
                <?xml version="1.0" encoding="UTF-8"?>
                <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                  <sheetData>
                    <row r="1"><c r="A1" t="s"><v>0</v></c></row>
                    <row r="2"><c r="A2" t="s"><v>1</v></c><c r="B2"><v>1200</v></c></row>
                  </sheetData>
                </worksheet>
                """,
        });
        ReadAttachmentResultDto xlsx = AttachmentContentExtractor.Extract(
            "presupuesto.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            xlsxBytes,
            cancellationToken: ct);
        Assert.Equal(AttachmentContentKind.Text, xlsx.Kind);
        Assert.Contains("Soporte Anual | 1200", xlsx.ExtractedText, StringComparison.Ordinal);

        // 5. PNG válido detectado por magic bytes; SVG nunca se devuelve como imagen ejecutable
        byte[] pngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x00];
        ReadAttachmentResultDto png = AttachmentContentExtractor.Extract("captura.png", "image/png", pngHeader, cancellationToken: ct);
        Assert.Equal(AttachmentContentKind.Image, png.Kind);
        Assert.Equal("image/png", png.ImageMimeType);
        Assert.Equal(pngHeader, png.ImageBytes);

        byte[] svgBytes = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>");
        ReadAttachmentResultDto svg = AttachmentContentExtractor.Extract("vector.svg", "image/svg+xml", svgBytes, cancellationToken: ct);
        Assert.Equal(AttachmentContentKind.Unsupported, svg.Kind);
        Assert.Null(svg.ImageBytes);
    }

    [Fact]
    public void ContactEnvelopeAggregator_RanksByFrequencyExcludesOwnAddressAndFiltersByQuery()
    {
        ContactEnvelopeAggregator agg = new("yo@example.org");
        DateTimeOffset t1 = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
        DateTimeOffset t2 = new(2026, 12, 25, 11, 0, 0, TimeSpan.Zero);

        agg.AddAddress("Yo Mismo", "yo@example.org", t2);
        agg.AddAddress("Marta López", "marta@example.net", t1);
        agg.AddAddress("Marta López", "marta@example.net", t2);
        agg.AddAddress("Carlos Ruiz", "carlos@example.com", t2);

        IReadOnlyList<ContactEntryDto> all = agg.BuildTopContacts(query: null, limit: 10);
        Assert.Equal(2, all.Count);
        Assert.Equal("marta@example.net", all[0].EmailAddress);
        Assert.Equal(2, all[0].MessageCount);

        IReadOnlyList<ContactEntryDto> filtered = agg.BuildTopContacts(query: "carlos", limit: 10);
        ContactEntryDto single = Assert.Single(filtered);
        Assert.Equal("carlos@example.com", single.EmailAddress);
    }

    [Fact]
    public async Task WebMcpTokenStoreAndSecurityGate_EnforceTokenOriginAndKillSwitchFailClosed()
    {
        AppDataPaths paths = new(_tempRoot);
        ICredentialProtector protector = OperatingSystem.IsWindows()
            ? new DpapiCredentialProtector()
            : new SimpleTestProtector();
        WebMcpTokenStore tokenStore = new(paths, protector);
        WebMcpClientProfileStore profileStore = new(paths, protector);
        OAuth21SessionStore oauthStore = new(paths, protector);
        AppPreferencesStore prefsStore = new(paths);

        string token1 = tokenStore.GetOrCreateToken();
        Assert.StartsWith("wwmb_", token1, StringComparison.Ordinal);
        Assert.Equal(token1, tokenStore.GetOrCreateToken());
        Assert.True(tokenStore.VerifyToken(token1));
        Assert.False(tokenStore.VerifyToken("wwmb_wrongtoken"));
        Assert.False(tokenStore.VerifyToken(null));

        // LogScrubber redacta tokens wwmb_, wwmb_u_, wwmb_at_ y wwmb_rt_ incluso con guion final o prefijo _
        string scrubbed = LogScrubber.Scrub($"Fallo conectando con {token1} y tok_wwmb_u_abcdefghijklmnop- fin");
        Assert.DoesNotContain(token1, scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("abcdefghijklmnop", scrubbed, StringComparison.Ordinal);
        Assert.Contains(LogScrubber.RedactedPlaceholder, scrubbed, StringComparison.Ordinal);

        // Validación de Origin (anti-DNS-rebinding, incluyendo loopback IPv6 [::1])
        Assert.True(StreamableHttpSecurityGate.IsOriginAllowed(null));
        Assert.True(StreamableHttpSecurityGate.IsOriginAllowed("https://chatgpt.com"));
        Assert.True(StreamableHttpSecurityGate.IsOriginAllowed("https://claude.ai"));
        Assert.True(StreamableHttpSecurityGate.IsOriginAllowed("http://127.0.0.1:38421"));
        Assert.True(StreamableHttpSecurityGate.IsOriginAllowed("http://[::1]:38421"));
        Assert.False(StreamableHttpSecurityGate.IsOriginAllowed("https://evil.example.com"));
        Assert.False(StreamableHttpSecurityGate.IsOriginAllowed("null"));

        // 1. Petición sin Authorization -> 401 con RFC 9728 resource_metadata
        DefaultHttpContext unauthCtx = new();
        unauthCtx.Request.Scheme = "https";
        unauthCtx.Request.Host = new HostString("mail-mcp.example.org");
        unauthCtx.Response.Body = new MemoryStream();
        Assert.Null(await StreamableHttpSecurityGate.ValidateMcpRequestAsync(unauthCtx, tokenStore, profileStore, oauthStore, prefsStore));
        Assert.Equal(StatusCodes.Status401Unauthorized, unauthCtx.Response.StatusCode);
        Assert.Contains("resource_metadata=\"https://mail-mcp.example.org/.well-known/oauth-protected-resource\"", unauthCtx.Response.Headers.WWWAuthenticate.ToString(), StringComparison.Ordinal);

        // 2. Petición con Origin malicioso -> 403 aunque lleve token válido
        DefaultHttpContext evilOriginCtx = new();
        evilOriginCtx.Response.Body = new MemoryStream();
        evilOriginCtx.Request.Headers.Origin = "https://attacker.example.net";
        evilOriginCtx.Request.Headers.Authorization = $"Bearer {token1}";
        Assert.Null(await StreamableHttpSecurityGate.ValidateMcpRequestAsync(evilOriginCtx, tokenStore, profileStore, oauthStore, prefsStore));
        Assert.Equal(StatusCodes.Status403Forbidden, evilOriginCtx.Response.StatusCode);

        // 3. Petición válida -> permitida con cabeceras no-store
        DefaultHttpContext validCtx = new();
        validCtx.Response.Body = new MemoryStream();
        validCtx.Request.Headers.Authorization = $"Bearer {token1}";
        McpCallerScope? validScope = await StreamableHttpSecurityGate.ValidateMcpRequestAsync(validCtx, tokenStore, profileStore, oauthStore, prefsStore);
        Assert.NotNull(validScope);
        Assert.Equal("private, no-store", validCtx.Response.Headers.CacheControl.ToString());

        // 4. Con Kill-Switch activo -> 403 incluso con token válido
        prefsStore.Save(new AppPreferences(IsAiAccessPaused: true));
        DefaultHttpContext pausedCtx = new();
        pausedCtx.Response.Body = new MemoryStream();
        pausedCtx.Request.Headers.Authorization = $"Bearer {token1}";
        Assert.Null(await StreamableHttpSecurityGate.ValidateMcpRequestAsync(pausedCtx, tokenStore, profileStore, oauthStore, prefsStore));
        Assert.Equal(StatusCodes.Status403Forbidden, pausedCtx.Response.StatusCode);

        // 5. Rotación de token invalida el anterior
        string token2 = tokenStore.RotateToken();
        Assert.NotEqual(token1, token2);
        Assert.False(tokenStore.VerifyToken(token1));
        Assert.True(tokenStore.VerifyToken(token2));

        // 6. CLI & Builders para ChatGPT Web y Claude.ai
        Assert.True(WebMcpHostRunner.TryParseHttpOptions(HttpPortArgs, out int parsedPort));
        Assert.Equal(40123, parsedPort);
        Assert.False(WebMcpHostRunner.TryParseHttpOptions([], out _));
        Assert.Equal("maria@example.org", WebMcpHostRunner.TryParsePinnedAccountSelector(PinnedAccountArgs));
        Assert.Contains("127.0.0.1:40123/mcp", WebMcpCommandBuilder.BuildOpenAiTunnelCommand(40123), StringComparison.Ordinal);
        Assert.Contains("cloudflared tunnel --url http://127.0.0.1:40123", WebMcpCommandBuilder.BuildCloudflareTunnelCommand(40123), StringComparison.Ordinal);
        Assert.Contains($"Bearer {token2}", WebMcpCommandBuilder.BuildStreamableHttpJsonSnippet(40123, token2), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MultiUserOAuth21Flow_IsolatesMariaAndVictorMailboxesAndRevokesInstantly()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        AppDataPaths paths = new(_tempRoot);
        ICredentialProtector protector = OperatingSystem.IsWindows()
            ? new DpapiCredentialProtector()
            : new SimpleTestProtector();
        AdjustableTimeProvider clock = new(new DateTimeOffset(2026, 12, 25, 16, 0, 0, TimeSpan.Zero));

        AccountStore accountStore = new(paths, protector, clock);
        AppPreferencesStore prefsStore = new(paths);
        WebMcpTokenStore masterTokenStore = new(paths, protector);
        WebMcpClientProfileStore profileStore = new(paths, protector, clock);
        OAuth21SessionStore oauthStore = new(paths, protector, clock);

        MailAccount maria = new(
            Id: "acc-maria",
            DisplayName: "María",
            EmailAddress: "maria@example.org",
            Domain: "example.org",
            Username: "maria@example.org",
            Imap: new ServerEndpoint("imap.example.org", 993, MailSecurityMode.SslTls),
            Smtp: new ServerEndpoint("smtp.example.org", 465, MailSecurityMode.SslTls),
            IsDefault: true);

        MailAccount victor = new(
            Id: "acc-victor",
            DisplayName: "Víctor",
            EmailAddress: "victor@example.net",
            Domain: "example.net",
            Username: "victor@example.net",
            Imap: new ServerEndpoint("imap.example.net", 993, MailSecurityMode.SslTls),
            Smtp: new ServerEndpoint("smtp.example.net", 465, MailSecurityMode.SslTls),
            IsDefault: false);

        await accountStore.SaveAsync(maria, "ClaveMaria#1", ct);
        await accountStore.SaveAsync(victor, "ClaveVictor#1", ct);

        // Crear perfiles aislados por usuario
        (WebMcpAccessProfile victorProfile, string victorCode) = profileStore.CreateProfile("Víctor — Móvil", ["acc-victor"]);
        (WebMcpAccessProfile mariaProfile, string mariaCode) = profileStore.CreateProfile("María — Web", ["acc-maria"]);
        Assert.StartsWith("wwmb_u_", victorCode, StringComparison.Ordinal);
        Assert.StartsWith("wwmb_u_", mariaCode, StringComparison.Ordinal);

        // Registro dinámico OAuth 2.1 (RFC 7591) + PKCE S256 para Víctor en móvil
        OAuthRegisteredClient client = oauthStore.RegisterClient("ChatGPT Mobile", ["https://chatgpt.com/connector_platform_oauth_redirect"]);
        Assert.True(oauthStore.ValidateClientRedirect(client.ClientId, "https://chatgpt.com/connector_platform_oauth_redirect"));
        Assert.False(oauthStore.ValidateClientRedirect(client.ClientId, "https://evil.example.com/steal"));

        string pkceVerifier = "verifier_abcdefghijklmnopqrstuvwxyz_0123456789_ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        string pkceChallenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(pkceVerifier)))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        WebMcpResolvedCaller? resolvedVictor = profileStore.ResolveByAccessCode(victorCode, masterTokenStore);
        Assert.NotNull(resolvedVictor);

        string authCode = oauthStore.CreateAuthorizationCode(
            client.ClientId,
            "https://chatgpt.com/connector_platform_oauth_redirect",
            pkceChallenge,
            "https://mail-mcp.example.org/mcp",
            resolvedVictor);

        // Un code_verifier erróneo falla (y el código de un solo uso ya se consumió)
        Assert.Null(oauthStore.ExchangeAuthorizationCode(
            authCode,
            client.ClientId,
            "https://chatgpt.com/connector_platform_oauth_redirect",
            "wrong_verifier_0123456789012345678901234567890123456789"));

        // Nuevo código con verifier correcto emite tokens OAuth 2.1 opacos wwmb_at_ / wwmb_rt_
        string validAuthCode = oauthStore.CreateAuthorizationCode(
            client.ClientId,
            "https://chatgpt.com/connector_platform_oauth_redirect",
            pkceChallenge,
            "https://mail-mcp.example.org/mcp",
            resolvedVictor);

        OAuthIssuedTokens? issued = oauthStore.ExchangeAuthorizationCode(
            validAuthCode,
            client.ClientId,
            "https://chatgpt.com/connector_platform_oauth_redirect",
            pkceVerifier);
        Assert.NotNull(issued);
        Assert.StartsWith("wwmb_at_", issued.AccessToken, StringComparison.Ordinal);
        Assert.StartsWith("wwmb_rt_", issued.RefreshToken, StringComparison.Ordinal);

        // Validar petición HTTP con el token OAuth de Víctor -> alcance estrictamente limitado a acc-victor
        DefaultHttpContext victorHttp = new();
        victorHttp.Response.Body = new MemoryStream();
        victorHttp.Request.Headers.Authorization = $"Bearer {issued.AccessToken}";
        McpCallerScope? victorScope = await StreamableHttpSecurityGate.ValidateMcpRequestAsync(
            victorHttp,
            masterTokenStore,
            profileStore,
            oauthStore,
            prefsStore);
        Assert.NotNull(victorScope);

        using (McpCallerScopeAmbient.BeginScope(victorScope))
        {
            // list_accounts solo devuelve a Víctor (María es 100 % invisible)
            AccountTools accountTools = new(accountStore, new NoOpReadService(), prefsStore);
            string listJson = await accountTools.ListAccountsAsync(ct);
            JsonArray arr = JsonNode.Parse(listJson)!["accounts"]!.AsArray();
            Assert.Single(arr);
            Assert.Equal("acc-victor", arr[0]!["id"]!.GetValue<string>());
            Assert.DoesNotContain("maria@example.org", listJson, StringComparison.OrdinalIgnoreCase);

            // Sin selector, resuelve la cuenta de Víctor (NO la predeterminada global de María)
            MailAccount? defaultForVictor = await accountStore.ResolveAccountAsync(null, victorScope.AllowedAccountIds, ct);
            Assert.Equal("acc-victor", defaultForVictor?.Id);

            // Intentar acceder explícitamente a María -> null (anti-IDOR fail-closed)
            Assert.Null(await accountStore.ResolveAccountAsync("acc-maria", victorScope.AllowedAccountIds, ct));
            Assert.Null(await accountStore.ResolveAccountAsync("maria@example.org", victorScope.AllowedAccountIds, ct));
        }

        // Refresh token rota correctamente mientras Víctor está activo
        OAuthIssuedTokens? refreshed = oauthStore.RefreshAccessToken(issued.RefreshToken, client.ClientId, profileStore);
        Assert.NotNull(refreshed);
        Assert.NotEqual(issued.AccessToken, refreshed.AccessToken);

        // Pausar a Víctor revoca al instante su token OAuth y su refresh token sin afectar a María
        Assert.True(profileStore.SetEnabled(victorProfile.Id, false));
        DefaultHttpContext revokedHttp = new();
        revokedHttp.Response.Body = new MemoryStream();
        revokedHttp.Request.Headers.Authorization = $"Bearer {refreshed.AccessToken}";
        Assert.Null(await StreamableHttpSecurityGate.ValidateMcpRequestAsync(
            revokedHttp,
            masterTokenStore,
            profileStore,
            oauthStore,
            prefsStore));
        Assert.Equal(StatusCodes.Status401Unauthorized, revokedHttp.Response.StatusCode);
        Assert.Null(oauthStore.RefreshAccessToken(refreshed.RefreshToken, client.ClientId, profileStore));

        // María sigue 100 % operativa con su propio código
        WebMcpResolvedCaller? resolvedMaria = profileStore.ResolveByAccessCode(mariaCode, masterTokenStore);
        Assert.NotNull(resolvedMaria);
        Assert.Equal(mariaProfile.Id, resolvedMaria.ProfileId);
        Assert.True(resolvedMaria.ToCallerScope().IsAccountAllowed("acc-maria"));
        Assert.False(resolvedMaria.ToCallerScope().IsAccountAllowed("acc-victor"));
    }

    private sealed class NoOpReadService : IMailReadService
    {
        public Task<MailboxStats> GetMailboxStatsAsync(string? accountSelector = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(string? accountSelector = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<EmailSearchResult> SearchEmailsAsync(EmailSearchQuery query, string? accountSelector = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<EmailDetailDto> GetEmailAsync(string folder, uint uid, string? accountSelector = null, int? maxChars = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<EmailThreadDto> GetThreadAsync(string folder, uint uid, string? accountSelector = null, int? maxMessages = null, int? maxCharsPerMessage = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<AttachmentInfoDto>> ListAttachmentsAsync(string folder, uint uid, string? accountSelector = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<ReadAttachmentResultDto> ReadAttachmentAsync(string folder, uint uid, string attachmentNameOrPartId, int? maxChars = null, string? accountSelector = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<DownloadedAttachmentDto> DownloadAttachmentAsync(string folder, uint uid, string attachmentNameOrPartId, string? destinationDirectory = null, string? accountSelector = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<ContactSearchResult> SearchContactsAsync(string? query = null, int limit = 25, string? accountSelector = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private static MailAccount CreateAccount(AccountPermissions permissions) =>
        new(
            Id: "acc-test",
            DisplayName: "Prueba",
            EmailAddress: "usuario@example.org",
            Domain: "example.org",
            Username: "usuario@example.org",
            Imap: new ServerEndpoint("imap.example.org", 993, MailSecurityMode.SslTls),
            Smtp: new ServerEndpoint("smtp.example.org", 465, MailSecurityMode.SslTls),
            Permissions: permissions);

    private static byte[] BuildZip(Dictionary<string, string> entries)
    {
        using MemoryStream ms = new();
        using (ZipArchive archive = new(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string path, string content) in entries)
            {
                ZipArchiveEntry entry = archive.CreateEntry(path);
                using StreamWriter writer = new(entry.Open(), Encoding.UTF8);
                writer.Write(content);
            }
        }

        return ms.ToArray();
    }

    private sealed class AdjustableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _currentUtc = initialUtc;

        public override DateTimeOffset GetUtcNow() => _currentUtc;

        public void Advance(TimeSpan delta) => _currentUtc = _currentUtc.Add(delta);
    }

    private sealed class SimpleTestProtector : ICredentialProtector
    {
        public byte[] Protect(string secret, string purposeKey) =>
            Encoding.UTF8.GetBytes($"T[{purposeKey}]:{secret}");

        public string Unprotect(byte[] protectedBytes, string purposeKey)
        {
            string raw = Encoding.UTF8.GetString(protectedBytes);
            string prefix = $"T[{purposeKey}]:";
            return raw.StartsWith(prefix, StringComparison.Ordinal)
                ? raw[prefix.Length..]
                : throw new InvalidOperationException("Mismatch");
        }
    }
}

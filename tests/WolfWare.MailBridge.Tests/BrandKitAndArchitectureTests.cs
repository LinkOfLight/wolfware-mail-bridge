using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WolfWare.MailBridge.Core;
using WolfWare.MailBridge.Core.Security;
using Xunit;

namespace WolfWare.MailBridge.Tests;

public sealed partial class BrandKitAndArchitectureTests
{
    private static readonly string[] ExpectedAhriPolygons =
    [
        "10,0 149,151 31,151",
        "373,0 352,151 234,151",
        "74,167 309,167 191.5,257",
        "34,173 191.5,281 349,173 191.5,485",
        "30,208 103,392 0,268",
        "353,208 383,268 280,392",
    ];

    private static readonly string[] ExpectedMicroAhriPolygons =
    [
        "4.46,1.92 10.23,8.2 5.33,8.2",
        "19.54,1.92 18.67,8.2 13.77,8.2",
        "7.12,8.86 16.88,8.86 12,12.6",
        "5.45,9.11 12,13.6 18.55,9.11 12,22.08",
        "5.29,10.57 8.32,18.21 4.04,13.06",
        "18.71,10.57 19.96,13.06 15.68,18.21",
    ];

    [GeneratedRegex(@"#(1FDE82|2563EB|38BDF8|2EA3F2|5F45EA)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ForbiddenColorsRegex();

    [GeneratedRegex(@"\bWebView2?\b", RegexOptions.IgnoreCase)]
    private static partial Regex WebViewRegex();

    private static string RepoRoot => FindRepoRoot();

    [Fact]
    public void BrandSvgs_PreserveExactSixAhriPolygons()
    {
        string brandDir = Path.Combine(RepoRoot, "assets", "brand");

        string[] standardSvgs =
        [
            "wolfware-isotipo-ahri-currentcolor.svg",
            "wolfware-mail-bridge-icon-obsidian.svg",
            "wolfware-mail-bridge-horizontal-1line-light.svg",
            "wolfware-mail-bridge-horizontal-1line-obsidian.svg",
        ];

        foreach (string fileName in standardSvgs)
        {
            string fullPath = Path.Combine(brandDir, fileName);
            Assert.True(File.Exists(fullPath), $"Falta activo oficial del Brand Kit v3.1: {fileName}");

            XDocument doc = XDocument.Load(fullPath);
            string[] polygons = doc
                .Descendants()
                .Where(e => e.Name.LocalName == "polygon")
                .Select(e => e.Attribute("points")?.Value ?? string.Empty)
                .ToArray();

            foreach (string expected in ExpectedAhriPolygons)
            {
                Assert.Contains(expected, polygons);
            }
        }
    }

    [Fact]
    public void MicroSvg_UsesPureAhriCurrentColorWithoutBadge()
    {
        string microPath = Path.Combine(RepoRoot, "assets", "brand", "wolfware-mail-bridge-micro-currentcolor.svg");
        Assert.True(File.Exists(microPath));

        XDocument doc = XDocument.Load(microPath);
        XElement root = doc.Root!;

        Assert.Equal("0 0 24 24", root.Attribute("viewBox")?.Value);
        Assert.Equal("currentColor", root.Attribute("fill")?.Value);

        XElement[] descendants = root.Descendants().ToArray();
        Assert.Equal(6, descendants.Length);
        Assert.All(descendants, el => Assert.Equal("polygon", el.Name.LocalName));

        string[] points = descendants.Select(e => e.Attribute("points")?.Value ?? string.Empty).ToArray();
        Assert.Equal(ExpectedMicroAhriPolygons, points);
    }

    [Fact]
    public void AppIconOptionA_UsesOfficialColorsAndGeometry()
    {
        string iconPath = Path.Combine(RepoRoot, "assets", "brand", "wolfware-mail-bridge-icon-obsidian.svg");
        string svg = File.ReadAllText(iconPath);

        Assert.Contains("viewBox=\"0 0 512 512\"", svg, StringComparison.Ordinal);
        Assert.Contains("rx=\"96\"", svg, StringComparison.Ordinal);
        Assert.Contains("#0B0F17", svg, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("#263143", svg, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("#F8FAFC", svg, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("#141B26", svg, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("#34D399", svg, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BrandAndSourceFiles_ContainZeroForbiddenColors()
    {
        string[] scanRoots =
        [
            Path.Combine(RepoRoot, "assets", "brand"),
            Path.Combine(RepoRoot, "src"),
        ];

        string[] extensions = [".svg", ".xaml", ".cs", ".json", ".xml"];

        foreach (string root in scanRoots)
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
            {
                if (IsBuildOutputPath(file) || !extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                string content = File.ReadAllText(file);
                Assert.False(
                    ForbiddenColorsRegex().IsMatch(content),
                    $"Color prohibido por Brand Kit v3.1 detectado en {Path.GetRelativePath(RepoRoot, file)}");
            }
        }
    }

    [Fact]
    public void WinUiApp_ContainsZeroWebViewReferences()
    {
        string appDir = Path.Combine(RepoRoot, "src", "WolfWare.MailBridge.App");

        foreach (string file in Directory.EnumerateFiles(appDir, "*.*", SearchOption.AllDirectories))
        {
            string ext = Path.GetExtension(file);
            if (IsBuildOutputPath(file) || (ext != ".cs" && ext != ".xaml" && ext != ".csproj"))
            {
                continue;
            }

            string content = File.ReadAllText(file);
            Assert.False(
                WebViewRegex().IsMatch(content),
                $"WebView prohibido en UI nativa WinUI 3: {Path.GetRelativePath(RepoRoot, file)}");
        }
    }

    [Fact]
    public void CoreProject_HasNoDependencyOnWinUiOrMcpServer()
    {
        string coreCsproj = File.ReadAllText(
            Path.Combine(RepoRoot, "src", "WolfWare.MailBridge.Core", "WolfWare.MailBridge.Core.csproj"));

        Assert.DoesNotContain("Microsoft.WindowsAppSDK", coreCsproj, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ModelContextProtocol", coreCsproj, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WolfWare.MailBridge.App", coreCsproj, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WolfWare.MailBridge.McpServer", coreCsproj, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MsixManifest_DeclaresMcpAppExecutionAliasAndRequiredAssetsExist()
    {
        string appDir = Path.Combine(RepoRoot, "src", "WolfWare.MailBridge.App");
        string manifestPath = Path.Combine(appDir, "Package.appxmanifest");
        Assert.True(File.Exists(manifestPath));

        string manifest = File.ReadAllText(manifestPath);
        Assert.Contains("wolfware-mail-bridge-mcp.exe", manifest, StringComparison.Ordinal);
        Assert.Contains("desktop4:Subsystem=\"console\"", manifest, StringComparison.Ordinal);
        Assert.Contains("desktop4:SupportsMultipleInstances=\"true\"", manifest, StringComparison.Ordinal);
        Assert.Contains("AppListEntry=\"none\"", manifest, StringComparison.Ordinal);
        Assert.Contains("Category=\"windows.startupTask\"", manifest, StringComparison.Ordinal);
        Assert.Contains("TaskId=\"WolfWareMailBridgeStartup\"", manifest, StringComparison.Ordinal);
        Assert.Contains("Enabled=\"true\"", manifest, StringComparison.Ordinal);
        Assert.Contains("unvirtualizedResources", manifest, StringComparison.Ordinal);
        Assert.Contains("FileSystemWriteVirtualization", manifest, StringComparison.Ordinal);
        Assert.Contains("$(KnownFolder:RoamingAppData)\\Claude", manifest, StringComparison.Ordinal);
        Assert.Contains("$(KnownFolder:RoamingAppData)\\Code", manifest, StringComparison.Ordinal);

        string appCsproj = File.ReadAllText(Path.Combine(appDir, "WolfWare.MailBridge.App.csproj"));
        Assert.Contains("DISABLE_XAML_GENERATED_MAIN", appCsproj, StringComparison.Ordinal);
        Assert.Contains("..\\..\\LICENSE", appCsproj, StringComparison.Ordinal);
        Assert.Contains("..\\..\\NOTICE", appCsproj, StringComparison.Ordinal);
        Assert.Contains("*.pdb", appCsproj, StringComparison.Ordinal);

        XDocument manifestDoc = XDocument.Load(manifestPath);
        XElement? aliasContainer = manifestDoc
            .Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "AppExecutionAlias");
        Assert.NotNull(aliasContainer);
        Assert.Equal(
            "console",
            aliasContainer.Attributes().FirstOrDefault(a => a.Name.LocalName == "Subsystem")?.Value);

        XElement? executionAlias = aliasContainer
            .Elements()
            .FirstOrDefault(e => e.Name.LocalName == "ExecutionAlias");
        Assert.NotNull(executionAlias);
        Assert.Equal("wolfware-mail-bridge-mcp.exe", executionAlias.Attribute("Alias")?.Value);

        int enIndex = manifest.IndexOf("<Resource Language=\"en-us\" />", StringComparison.Ordinal);
        int esIndex = manifest.IndexOf("<Resource Language=\"es-es\" />", StringComparison.Ordinal);
        Assert.True(enIndex > 0 && esIndex > enIndex, "Package.appxmanifest debe declarar en-us antes de es-es como idioma fallback.");

        string[] requiredAssets =
        [
            "AppIcon.ico",
            "StoreLogo.png",
            "Square44x44Logo.png",
            "Square150x150Logo.png",
            "Wide310x150Logo.png",
            "SplashScreen.png",
        ];

        foreach (string asset in requiredAssets)
        {
            string assetPath = Path.Combine(appDir, "Assets", asset);
            Assert.True(File.Exists(assetPath), $"Falta activo MSIX/WinUI 3 requerido: Assets/{asset}");
            Assert.True(new FileInfo(assetPath).Length > 0, $"Activo MSIX vacío: Assets/{asset}");
        }
    }

    [Fact]
    public void Solution_ContainsZeroLocalMailCacheDatabasePackages()
    {
        string[] forbiddenDatabasePackages = ["SQLite", "LiteDB", "EntityFrameworkCore", "DuckDB"];
        List<string> filesToCheck = [Path.Combine(RepoRoot, "Directory.Packages.props")];
        filesToCheck.AddRange(Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), "*.csproj", SearchOption.AllDirectories));

        foreach (string file in filesToCheck)
        {
            string content = File.ReadAllText(file);
            foreach (string pkg in forbiddenDatabasePackages)
            {
                Assert.DoesNotContain(pkg, content, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void BrandThemeMetadataAndReleaseWorkflow_EnforceHardeningContracts()
    {
        Assert.False(string.IsNullOrWhiteSpace(MailBridgeMetadata.Version));
        Assert.DoesNotContain("+", MailBridgeMetadata.Version, StringComparison.Ordinal);

        string brandTheme = File.ReadAllText(
            Path.Combine(RepoRoot, "src", "WolfWare.MailBridge.App", "Themes", "BrandTheme.xaml"));
        Assert.Contains("AccentButtonBackgroundPointerOver", brandTheme, StringComparison.Ordinal);
        Assert.Contains("BrandAccentHoverBrush", brandTheme, StringComparison.Ordinal);
        Assert.Contains("BasedOn=\"{StaticResource AccentButtonStyle}\"", brandTheme, StringComparison.Ordinal);
        Assert.Contains("NavigationViewSelectionIndicatorForeground", brandTheme, StringComparison.Ordinal);
        Assert.Contains("ToggleSwitchFillOn", brandTheme, StringComparison.Ordinal);

        string mainWindowXaml = File.ReadAllText(
            Path.Combine(RepoRoot, "src", "WolfWare.MailBridge.App", "MainWindow.xaml"));
        Assert.Contains("MicaBackdrop Kind=\"BaseAlt\"", mainWindowXaml, StringComparison.Ordinal);
        Assert.Contains("CornerRadius=\"8,0,0,0\"", mainWindowXaml, StringComparison.Ordinal);

        string mainWindowCs = File.ReadAllText(
            Path.Combine(RepoRoot, "src", "WolfWare.MailBridge.App", "MainWindow.xaml.cs"));
        Assert.Contains("TitleBarHeightOption.Tall", mainWindowCs, StringComparison.Ordinal);
        Assert.Contains("DesktopAcrylicBackdrop", mainWindowCs, StringComparison.Ordinal);
        Assert.Contains("EntranceNavigationTransitionInfo", mainWindowCs, StringComparison.Ordinal);

        string tempRoot = Path.Combine(Path.GetTempPath(), $"wwmb-prefs-{Guid.NewGuid():N}");
        try
        {
            AppDataPaths tempPaths = new(tempRoot);
            AppPreferencesStore store = new(tempPaths);
            AppPreferences defaults = store.Load();
            Assert.Equal(AppBackdropPreference.MicaAlt, defaults.Backdrop);
            Assert.Equal(AppThemePreference.System, defaults.Theme);

            store.Save(defaults with { Backdrop = AppBackdropPreference.Acrylic, Theme = AppThemePreference.Dark });
            AppPreferences reloaded = store.Load();
            Assert.Equal(AppBackdropPreference.Acrylic, reloaded.Backdrop);
            Assert.Equal(AppThemePreference.Dark, reloaded.Theme);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }

        string releaseWorkflow = File.ReadAllText(
            Path.Combine(RepoRoot, ".github", "workflows", "release.yml"));
        Assert.Contains("permissions:\n  contents: read", releaseWorkflow.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("-p:PackageCertificatePassword=", releaseWorkflow, StringComparison.Ordinal);
    }

    [Fact]
    public void AppIconAndSystemTray_UseNativeWin32DibBmpFramesAndValidLoadSequence()
    {
        string icoPath = Path.Combine(RepoRoot, "src", "WolfWare.MailBridge.App", "Assets", "AppIcon.ico");
        byte[] bytes = File.ReadAllBytes(icoPath);
        Assert.True(bytes.Length > 1024);
        Assert.Equal(0, BitConverter.ToUInt16(bytes, 0));
        Assert.Equal(1, BitConverter.ToUInt16(bytes, 2));

        ushort count = BitConverter.ToUInt16(bytes, 4);
        Assert.True(count >= 6, "AppIcon.ico debe contener tamaños nativos (16..256 px).");

        bool has16Bmp = false;
        bool has32Bmp = false;
        for (int i = 0; i < count; i++)
        {
            int entryOffset = 6 + (i * 16);
            byte width = bytes[entryOffset];
            uint dataOffset = BitConverter.ToUInt32(bytes, entryOffset + 12);
            uint headerDword = BitConverter.ToUInt32(bytes, (int)dataOffset);

            if (width == 16 && headerDword == 40)
            {
                has16Bmp = true;
            }

            if (width == 32 && headerDword == 40)
            {
                has32Bmp = true;
            }
        }

        Assert.True(has16Bmp, "El frame 16x16 de AppIcon.ico debe estar en formato DIB BMP nativo Win32.");
        Assert.True(has32Bmp, "El frame 32x32 de AppIcon.ico debe estar en formato DIB BMP nativo Win32.");

        if (OperatingSystem.IsWindows())
        {
            foreach (int size in new[] { 16, 24, 32 })
            {
                nint gdiIcon = LoadImageWTest(nint.Zero, icoPath, 1, size, size, 0x0010);
                Assert.NotEqual(nint.Zero, gdiIcon);
                Assert.True(DestroyIconTest(gdiIcon));
            }
        }

        string traySource = File.ReadAllText(
            Path.Combine(RepoRoot, "src", "WolfWare.MailBridge.App", "Platform", "TrayIconController.cs"));
        Assert.Contains("LoadImageW", traySource, StringComparison.Ordinal);
        Assert.Contains("ExtractIconExW", traySource, StringComparison.Ordinal);
        Assert.Contains("NimSetVersion", traySource, StringComparison.Ordinal);
        Assert.DoesNotContain("LoadIconWithScaleDown", traySource, StringComparison.Ordinal);
    }

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint LoadImageWTest(nint hInst, string name, uint type, int cx, int cy, uint fuLoad);

    [LibraryImport("user32.dll", EntryPoint = "DestroyIcon")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIconTest(nint hIcon);

    private static bool IsBuildOutputPath(string filePath)
    {
        string normalized = filePath.Replace('\\', '/');
        return normalized.Contains("/bin/", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("/obj/", StringComparison.OrdinalIgnoreCase);
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "WolfWare.MailBridge.sln")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("No se encontró la raíz de la solución WolfWare.MailBridge.sln.");
    }
}

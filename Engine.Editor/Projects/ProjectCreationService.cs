using Engine.Serialization.SaveLoad.Ecs;
using Engine.Serialization.SaveLoad.Worlds;
using Engine.Worlds.Spatial;
using System.Text;
using BuildTools.Core.Runtime;

namespace Engine.Editor.Projects;

/// <summary>
/// Creates a runnable empty game project using a prepared
/// binary distribution of VibeEngine2.
/// </summary>
public sealed class ProjectCreationService
{
    private const string EmptyTemplateId = "empty";
    private const string EcsTemplateId = "ecs";
    private const string BrowserTemplateId = "browser";

    private readonly string? _browserRuntimeDirectory;
    private readonly string? _engineRuntimeDirectory;


    private readonly Func<string, bool> _rootDirectoryExists;

    public ProjectCreationService(
        string? engineRuntimeDirectory = null,
        Func<string, bool>? rootDirectoryExists = null,
        string? browserRuntimeDirectory = null)
    {
        _engineRuntimeDirectory =
            string.IsNullOrWhiteSpace(engineRuntimeDirectory)
                ? null
                : Path.GetFullPath(engineRuntimeDirectory);

        _browserRuntimeDirectory =
            string.IsNullOrWhiteSpace(browserRuntimeDirectory)
                ? null
                : Path.GetFullPath(browserRuntimeDirectory);

        _rootDirectoryExists =
            rootDirectoryExists ?? Directory.Exists;
    }

    public string Create(ProjectCreationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var name = request.Name?.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException(
                "Project name cannot be empty.",
                nameof(request));
        }

        ValidateProjectName(name);

        var templateId =
            request.TemplateId?.Trim().ToLowerInvariant();

        if (templateId != EmptyTemplateId &&
            templateId != EcsTemplateId &&
            templateId != BrowserTemplateId)
        {
            throw new NotSupportedException(
                $"Project template '{request.TemplateId}' is not supported.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(
            request.ParentDirectory);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            request.ProjectDirectory);

        var parentDirectory =
            Path.GetFullPath(request.ParentDirectory);

        var parentRoot =
            Path.GetPathRoot(parentDirectory);

        if (string.IsNullOrWhiteSpace(parentRoot) ||
            !_rootDirectoryExists(parentRoot))
        {
            throw new DirectoryNotFoundException(
                $"Drive or root directory does not exist: '{parentRoot}'.");
        }

        if (File.Exists(parentDirectory))
        {
            throw new IOException(
                $"A file exists at the parent directory path: '{parentDirectory}'.");
        }

        var projectDirectory =
            Path.GetFullPath(
                Path.Combine(parentDirectory, name));

        var requestedProjectDirectory =
            Path.GetFullPath(request.ProjectDirectory);

        if (!PathsEqual(
                projectDirectory,
                requestedProjectDirectory))
        {
            throw new ArgumentException(
                "Project directory does not match the project name and parent directory.",
                nameof(request));
        }

        if (Directory.Exists(projectDirectory) ||
            File.Exists(projectDirectory))
        {
            throw new IOException(
                $"A file or directory already exists at '{projectDirectory}'.");
        }

        // Resolve all required binaries before creating any project files.
        var isBrowser = templateId == BrowserTemplateId;



        var runtimeDirectory = isBrowser
            ? ResolveBrowserRuntimeDirectory()
            : ResolveEngineRuntimeDirectory();

        var runtimeAssemblies = isBrowser
            ? GetBrowserRuntimeAssemblies(runtimeDirectory)
            : Directory.GetFiles(
                    runtimeDirectory,
                    "*.dll",
                    SearchOption.TopDirectoryOnly)
                .OrderBy(
                    Path.GetFileName,
                    StringComparer.OrdinalIgnoreCase)
                .ToArray();

        var browserManifest = isBrowser
    ? BrowserRuntimeManifest.Load(runtimeDirectory)
    : null;

        var desktopRuntimeAssemblies = isBrowser
            ? Array.Empty<string>()
            : Directory.GetFiles(
                runtimeDirectory,
                "*.dll",
                SearchOption.TopDirectoryOnly)
                .OrderBy(
                    Path.GetFileName,
                    StringComparer.OrdinalIgnoreCase)
                .ToArray();

        if (!isBrowser && desktopRuntimeAssemblies.Length == 0)
        {
            throw new InvalidOperationException(
                $"No runtime assemblies were found in '{runtimeDirectory}'.");
        }

        var referenceAssemblies = isBrowser
    ? GetBrowserRuntimeReferenceAssemblies(runtimeDirectory)
    : Array.Empty<string>();

        if (isBrowser)
        {
            var referenceNames = referenceAssemblies
                .Select(Path.GetFileName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var missingReferences = runtimeAssemblies
                .Select(Path.GetFileName)
                .Where(name => !referenceNames.Contains(name))
                .ToArray();

            if (missingReferences.Length > 0)
            {
                throw new InvalidOperationException(
                    "Browser runtime has no reference assemblies for: " +
                    string.Join(", ", missingReferences));
            }
        }

        if (runtimeAssemblies.Length == 0)
        {
            throw new InvalidOperationException(
                $"No runtime assemblies were found in '{runtimeDirectory}'.");
        }

        // Create missing parent directories only after the
        // engine runtime has been validated.
        Directory.CreateDirectory(parentDirectory);

        var stagingDirectory =
            Path.Combine(
                parentDirectory,
                $".vibeengine-project-{Guid.NewGuid():N}.tmp");

        Directory.CreateDirectory(stagingDirectory);

        try
        {
            var engineDirectory =
                Path.Combine(stagingDirectory, "Engine");

            if (isBrowser)
            {
                foreach (var assembly in browserManifest!.RuntimeAssemblies)
                {
                    CopyDistributionFile(
                        runtimeDirectory,
                        assembly.RelativePath,
                        stagingDirectory);
                }

                foreach (var assembly in browserManifest.CompileReferences)
                {
                    CopyDistributionFile(
                        runtimeDirectory,
                        assembly.RelativePath,
                        stagingDirectory);
                }

                CopyDirectory(
                    Path.Combine(runtimeDirectory, "_content"),
                    Path.Combine(stagingDirectory, "wwwroot", "_content"));
            }
            else
            {
                CopyDirectory(
                    runtimeDirectory,
                    Path.Combine(stagingDirectory, "Engine"));
            }

            Directory.CreateDirectory(
                Path.Combine(stagingDirectory, "Assets"));

            var projectFileName = $"{name}.csproj";

            WriteFile(
                Path.Combine(stagingDirectory, projectFileName),
                isBrowser
                        ? CreateBrowserProjectFileContents(browserManifest!)
                    : CreateProjectFileContents(runtimeAssemblies));

            WriteFile(
                Path.Combine(stagingDirectory, $"{name}.vibeproject"),
                new VibeProjectManifest
                {
                    FormatVersion = VibeProjectManifest.CurrentFormatVersion,
                    Name = name,
                    StartupProject = projectFileName,
                }.ToJson());

            if (isBrowser)
            {
                WriteFile(
                    Path.Combine(stagingDirectory, "Program.cs"),
                    CreateBrowserProgramContents());

                WriteFile(
                    Path.Combine(stagingDirectory, "BrowserEntryPoint.cs"),
                    CreateBrowserEntryPointContents());

                WriteFile(
                    Path.Combine(stagingDirectory, "BrowserGame.cs"),
                    CreateBrowserGameContents());

                WriteFile(
                    Path.Combine(stagingDirectory, "wwwroot", "index.html"),
                    CreateBrowserIndexContents(name));

                WriteFile(
                    Path.Combine(stagingDirectory, "wwwroot", "main.js"),
                    CreateBrowserMainJsContents());

                WriteFile(
                    Path.Combine(stagingDirectory, "wwwroot", "styles.css"),
                    CreateBrowserStylesContents());

                WriteFile(
                    Path.Combine(stagingDirectory, "serve.ps1"),
                    CreateBrowserServeScriptContents());
            }
            else
            {
                WriteFile(
                    Path.Combine(stagingDirectory, "Program.cs"),
                    CreateProgramContents(name));

                WriteFile(
                    Path.Combine(stagingDirectory, "GameMain.cs"),
                    templateId == EcsTemplateId
                        ? CreateEcsGameContents()
                        : CreateGameContents());

                if (templateId == EcsTemplateId)
                {
                    CreateEcsTemplateScaffolding(stagingDirectory);
                }
            }

            if (request.CreateSolution)
            {
                WriteFile(
                    Path.Combine(
                        stagingDirectory,
                        $"{name}.sln"),
                    CreateSolutionContents(
                        name,
                        projectFileName));
            }

            Directory.Move(
                stagingDirectory,
                projectDirectory);

            return projectDirectory;
        }
        catch
        {
            try
            {
                if (Directory.Exists(stagingDirectory))
                {
                    Directory.Delete(
                        stagingDirectory,
                        recursive: true);
                }
            }
            catch
            {
                // Preserve the original exception.
            }

            throw;
        }
    }

    private static void CopyDistributionFile(
    string sourceRoot,
    string relativePath,
    string destinationRoot)
    {
        var normalizedPath = relativePath.Replace(
            '/',
            Path.DirectorySeparatorChar);

        var source = Path.Combine(sourceRoot, normalizedPath);
        var destination = Path.Combine(destinationRoot, normalizedPath);

        if (!File.Exists(source))
        {
            throw new FileNotFoundException(
                $"Distribution file was not found: {relativePath}",
                source);
        }

        Directory.CreateDirectory(
            Path.GetDirectoryName(destination)!);

        File.Copy(source, destination);
    }

    private static void CreateEmptyStartupScene(
    string projectDirectory)
    {
        var scenePath = Path.Combine(
            projectDirectory,
            VibeProjectManifest.DefaultStartupScenePath);

        var sceneDirectory =
            Path.GetDirectoryName(scenePath)
            ?? throw new InvalidOperationException(
                "Cannot determine the startup scene directory.");

        Directory.CreateDirectory(sceneDirectory);

        using var ecsWorld =
            new Engine.ECS.World();

        var world =
            new Engine.Worlds.World(
                new ChunkSize(32, 32),
                ecsWorld);

        var serializers =
            new EcsComponentSerializerRegistry();

        serializers.RegisterEngineComponents();

        var saveLoad =
            new WorldSaveLoadService(serializers);

        saveLoad.Save(
            scenePath,
            world);
    }

    private string ResolveEngineRuntimeDirectory()
    {
        // Явно заданный путь имеет приоритет.
        // Если он неверный, показываем ошибку вместо скрытого fallback.
        if (_engineRuntimeDirectory is not null)
        {
            return ValidateRuntimeDirectory(
                _engineRuntimeDirectory);
        }

        var configuredDirectory =
            Environment.GetEnvironmentVariable(
                "VIBEENGINE_RUNTIME_DIR");

        if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            return ValidateRuntimeDirectory(
                Path.GetFullPath(configuredDirectory));
        }

        // Установленный редактор:
        // Editor.Sandbox.exe
        // EngineRuntime\win-x64\*.dll
        var besideEditor = Path.Combine(
            AppContext.BaseDirectory,
            "EngineRuntime",
            "win-x64");

        if (ContainsRequiredAssemblies(besideEditor))
        {
            return Path.GetFullPath(besideEditor);
        }

        // Разработка из клона репозитория:
        // artifacts\engine-runtime\win-x64
        for (
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            current is not null;
            current = current.Parent)
        {
            var candidate = Path.Combine(
                current.FullName,
                "artifacts",
                "engine-runtime",
                "win-x64");

            if (ContainsRequiredAssemblies(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        // Готовой поставки нет. Ищем исходники и собираем runtime.
        var sourceRoot = ResolveEngineSourceRoot();

        var buildOutputDirectory = Path.Combine(
            sourceRoot,
            "artifacts",
            "engine-runtime",
            "win-x64");

        // Повторная проверка нужна, если каталог находится
        // в найденном исходном репозитории, но не попал в поиск выше.
        if (!ContainsRequiredAssemblies(buildOutputDirectory))
        {
            EngineRuntimeBuilder.BuildAsync(
                    sourceRoot,
                    buildOutputDirectory,
                    "Debug")
                .GetAwaiter()
                .GetResult();
        }

        return ValidateRuntimeDirectory(
            buildOutputDirectory);
    }

    private static string ResolveEngineSourceRoot()
    {
        var configuredSource =
            Environment.GetEnvironmentVariable(
                "VIBEENGINE_SOURCE_DIR");

        if (!string.IsNullOrWhiteSpace(configuredSource))
        {
            var root = Path.GetFullPath(configuredSource);

            if (!EngineRuntimeBuilder.IsSourceRoot(root))
            {
                throw new DirectoryNotFoundException(
                    $"VIBEENGINE_SOURCE_DIR does not point to a valid " +
                    $"VibeEngine2 source repository: {root}");
            }

            return root;
        }

        // Поддерживаем запуск редактора из Visual Studio
        // и из каталога внутри репозитория.
        foreach (var startPath in new[]
                 {
                 Environment.CurrentDirectory,
                 AppContext.BaseDirectory
             })
        {
            for (
                var current = new DirectoryInfo(
                    Path.GetFullPath(startPath));
                current is not null;
                current = current.Parent)
            {
                if (EngineRuntimeBuilder.IsSourceRoot(
                        current.FullName))
                {
                    return current.FullName;
                }
            }
        }

        throw new DirectoryNotFoundException(
            "The VibeEngine2 runtime distribution was not found, " +
            "and the engine source repository could not be located. " +
            "Set VIBEENGINE_SOURCE_DIR to the VibeEngine2 source root.");
    }

    private static string ValidateRuntimeDirectory(
        string directory)
    {
        if (!ContainsRequiredAssemblies(directory))
        {
            var missing =
                EngineRuntimeBuilder.GetMissingAssemblies(
                    directory);

            throw new DirectoryNotFoundException(
                $"Engine runtime directory '{directory}' is incomplete. " +
                $"Missing: {string.Join(", ", missing)}");
        }

        return Path.GetFullPath(directory);
    }

    private static bool ContainsRequiredAssemblies(
        string directory)
    {
        return EngineRuntimeBuilder.ContainsRequiredAssemblies(
            directory);
    }

    private static string CreateProjectFileContents(
    IReadOnlyList<string> runtimeAssemblies)
    {
        var lines = new List<string>
    {
        "<Project Sdk=\"Microsoft.NET.Sdk\">",
        "  <PropertyGroup>",
        "    <OutputType>Exe</OutputType>",
        "    <TargetFramework>net8.0</TargetFramework>",
        "    <PlatformTarget>x64</PlatformTarget>",
        "    <ImplicitUsings>enable</ImplicitUsings>",
        "    <Nullable>enable</Nullable>",
        "  </PropertyGroup>",
        "",
        "  <ItemGroup>"
    };

        // Managed assemblies are referenced by the game project.
        foreach (var assemblyPath in runtimeAssemblies)
        {
            if (!IsManagedAssembly(assemblyPath))
            {
                continue;
            }

            var assemblyFile =
                Path.GetFileName(assemblyPath);

            var assemblyName =
                Path.GetFileNameWithoutExtension(assemblyFile);

            lines.Add(
                $"    <Reference Include=\"{XmlEscape(assemblyName)}\">");

            lines.Add(
                $"      <HintPath>Engine\\{XmlEscape(assemblyFile)}</HintPath>");

            lines.Add(
                "      <Private>true</Private>");

            lines.Add(
                "    </Reference>");
        }

        lines.AddRange(
            new[]
            {
            "  </ItemGroup>",
            "",
            "  <ItemGroup>"
            });

        // Native DLLs are copied beside the generated game executable.
        foreach (var nativePath in runtimeAssemblies)
        {
            if (IsManagedAssembly(nativePath))
            {
                continue;
            }

            var nativeFile =
                Path.GetFileName(nativePath);

            lines.Add(
                $"    <None Update=\"Engine\\{XmlEscape(nativeFile)}\">");

            lines.Add(
                "      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>");

            lines.Add(
                "      <CopyToPublishDirectory>PreserveNewest</CopyToPublishDirectory>");

            lines.Add(
                $"      <TargetPath>{XmlEscape(nativeFile)}</TargetPath>");

            lines.Add(
                "    </None>");
        }

        // Copy project assets to the game output directory.
        lines.Add(
            "    <None Update=\"Assets/**/*\">");

        lines.Add(
            "      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>");

        lines.Add(
            "      <CopyToPublishDirectory>PreserveNewest</CopyToPublishDirectory>");

        lines.Add(
            "    </None>");

        // Copy the project manifest beside the game executable.
        lines.Add(
            "    <None Update=\"*.vibeproject\">");

        lines.Add(
            "      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>");

        lines.Add(
            "      <CopyToPublishDirectory>PreserveNewest</CopyToPublishDirectory>");

        lines.Add(
            "    </None>");

        lines.AddRange(
            new[]
            {
            "  </ItemGroup>",
            "</Project>"
            });

        return string.Join(
            Environment.NewLine,
            lines) + Environment.NewLine;
    }

    private static bool IsManagedAssembly(string path)
    {
        try
        {
            _ = System.Reflection.AssemblyName.GetAssemblyName(path);
            return true;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    private static string CreateProgramContents(
    string projectName)
    {
        var title = EscapeCSharpString(projectName);

        return $$"""
    using Engine.Hosting.Desktop;
    using Engine.Hosting.Desktop.SilkNet;
    using Engine.Serialization.Content;
    using Engine.Serialization.UI;
    using Engine.UI.Assets;

    namespace GameProject;

    internal static class Program
    {
        private static void Main(string[] args)
        {
            SilkNetDesktopHost.Run(
                (DesktopGameHostContext context) =>
                    new GameMain(context.Runtime),
                new DesktopGameHostOptions
                {
                    Title = "{{title}}",

                    ConfigureContentLoaders = loaders =>
                    {
                        loaders.Register(
                            new BinaryContentLoader<UiAsset>(
                                new UiAssetSerializer(),
                                asset => asset.Extension.Equals(
                                    ".ui",
                                    StringComparison.OrdinalIgnoreCase)));
                    }
                });
        }
    }
    """ + Environment.NewLine;
    }

    private static void CreateEcsTemplateScaffolding(
    string projectDirectory)
    {
        var componentsDirectory =
            Path.Combine(projectDirectory, "Components");

        var systemsDirectory =
            Path.Combine(projectDirectory, "Systems");

        Directory.CreateDirectory(componentsDirectory);
        Directory.CreateDirectory(systemsDirectory);

        WriteFile(
            Path.Combine(
                componentsDirectory,
                "ExampleComponent.cs"),
            """
        namespace GameProject.Components;

        public struct ExampleComponent
        {
            public int UpdateCount;
        }
        """ + Environment.NewLine);

        WriteFile(
            Path.Combine(
                systemsDirectory,
                "ExampleSystem.cs"),
            """
        using Engine.Core.Systems;
        using Engine.ECS;
        using GameProject.Components;

        namespace GameProject.Systems;

        internal sealed class ExampleSystem : IUpdateSystem
        {
            private readonly World _world;

            public ExampleSystem(World world)
            {
                ArgumentNullException.ThrowIfNull(world);
                _world = world;
            }

            public void Update(SystemContext context)
            {
                var enumerator =
                    _world.Query<ExampleComponent>().GetEnumerator();

                while (enumerator.MoveNext())
                {
                    ref var component =
                        ref enumerator.Current.Component;

                    component.UpdateCount++;
                }
            }
        }
        """ + Environment.NewLine);
    }

    private static string CreateEcsGameContents()
    {
        return """
    using Engine.Core.Math;
    using Engine.Core.Systems;
    using Engine.Graphics.Commands;
    using Engine.Graphics.DebugGraphics;
    using Engine.Runtime;
    using GameProject.Components;
    using GameProject.Systems;

    namespace GameProject;

    internal sealed class GameMain : EngineGame
    {
        private readonly ExampleSystem _exampleSystem;

        public GameMain(EngineRuntime runtime)
            : base(runtime)
        {
            _exampleSystem =
                new ExampleSystem(runtime.EcsWorld);
        }

        protected override void ConfigureRuntime()
        {
            Runtime.Scheduler.Add(
                _exampleSystem,
                SystemPhase.Update);
        }

        protected override void OnInitialize()
        {
            var entity =
                Runtime.EcsWorld.CreateEntity();

            Runtime.EcsWorld.Add(
                entity,
                new ExampleComponent());

            Console.WriteLine(
                "VibeEngine2 ECS game initialized.");
        }

        protected override void OnRender(
            double interpolationAlpha)
        {
            Runtime.Services.Graphics.Submit(
                new DrawDebugTextCommand(
                    "VibeEngine2 ECS game is running",
                    new Vector2(24.0f, 24.0f),
                    DebugColor.White,
                    2.0f,
                    DebugRenderSpace.Screen));
        }

        protected override void OnShutdown()
        {
            Console.WriteLine(
                "VibeEngine2 ECS game stopped.");
        }
    }
    """ + Environment.NewLine;
    }

    private string ResolveBrowserRuntimeDirectory()
    {
        if (_browserRuntimeDirectory is not null)
        {
            return ValidateBrowserRuntimeDirectory(
                _browserRuntimeDirectory);
        }

        var configuredDirectory =
            Environment.GetEnvironmentVariable(
                "VIBEENGINE_BROWSER_RUNTIME_DIR");

        if (!string.IsNullOrWhiteSpace(configuredDirectory))
        {
            return ValidateBrowserRuntimeDirectory(
                Path.GetFullPath(configuredDirectory));
        }

        var besideEditor = Path.Combine(
            AppContext.BaseDirectory,
            "EngineRuntime",
            "browser");

        if (ContainsRequiredBrowserRuntime(besideEditor))
        {
            return Path.GetFullPath(besideEditor);
        }

        for (
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            current is not null;
            current = current.Parent)
        {
            var candidate = Path.Combine(
                current.FullName,
                "artifacts",
                "engine-runtime",
                "browser");

            if (ContainsRequiredBrowserRuntime(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        var sourceRoot = ResolveEngineSourceRoot();

        var buildOutputDirectory = Path.Combine(
            sourceRoot,
            "artifacts",
            "engine-runtime",
            "browser");

        if (!ContainsRequiredBrowserRuntime(buildOutputDirectory))
        {
            BrowserRuntimeBuilder.BuildAsync(
                    sourceRoot,
                    buildOutputDirectory,
                    "Release")
                .GetAwaiter()
                .GetResult();
        }

        return ValidateBrowserRuntimeDirectory(
            buildOutputDirectory);
    }

    private static bool ContainsRequiredBrowserRuntime(
        string directory)
    {
        return BrowserRuntimeBuilder.ContainsRequiredFiles(directory)
               && GetBrowserRuntimeAssemblies(directory).Length > 0;
    }

    private static string ValidateBrowserRuntimeDirectory(
        string directory)
    {
        var missing = BrowserRuntimeBuilder
            .GetMissingFiles(directory)
            .ToList();

        var assemblies = GetBrowserRuntimeAssemblies(directory);

        if (assemblies.Length == 0)
        {
            missing.Add("_framework/Engine.*.dll");
        }

        if (missing.Count > 0)
        {
            throw new DirectoryNotFoundException(
                $"Browser runtime directory '{directory}' is incomplete. "
                + $"Missing: {string.Join(", ", missing)}");
        }

        return Path.GetFullPath(directory);
    }

    private static string CreateBrowserProjectFileContents(
    BrowserRuntimeManifest manifest)
    {
        var lines = new List<string>
    {
        "<Project Sdk=\"Microsoft.NET.Sdk.WebAssembly\">",
        "  <PropertyGroup>",
        "    <TargetFramework>net8.0</TargetFramework>",
        "    <ImplicitUsings>enable</ImplicitUsings>",
        "    <Nullable>enable</Nullable>",
        "    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>",
        "    <WasmEnableWebcil>false</WasmEnableWebcil>",
        "  </PropertyGroup>",
        "",
        "  <ItemGroup>"
    };

        // Compile-time references.
        foreach (var assembly in manifest.CompileReferences)
        {
            var path = assembly.RelativePath.Replace('/', '\\');

            lines.Add(
                $"    <Reference Include=\"{XmlEscape(assembly.AssemblyName)}\">");

            lines.Add(
                $"      <HintPath>{XmlEscape(path)}</HintPath>");

            lines.Add("      <Private>false</Private>");
            lines.Add("    </Reference>");
        }

        lines.AddRange(new[]
        {
        "  </ItemGroup>",
        "",
        "  <ItemGroup>",
        "    <None Update=\"Engine\\**\\*.dll\">",
        "      <CopyToPublishDirectory>PreserveNewest</CopyToPublishDirectory>",
        "    </None>"
    });

        // Runtime assemblies are bundled explicitly.
        foreach (var assembly in manifest.RuntimeAssemblies)
        {
            var path = assembly.RelativePath.Replace('/', '\\');

            lines.Add(
                $"    <WasmAssembliesToBundle Include=\"{XmlEscape(path)}\" />");
        }

        lines.AddRange(new[]
        {
        "  </ItemGroup>",
        "</Project>"
    });

        return string.Join(
            Environment.NewLine,
            lines) + Environment.NewLine;
    }

    private static string CreateBrowserProgramContents()
    {
        return """
    namespace GameProject;

    internal static class Program
    {
        private static void Main()
        {
            // BrowserEntryPoint управляет жизненным циклом игры.
            // Игровой цикл запускается из JavaScript.
        }
    }
    """ + Environment.NewLine;
    }

    private static string CreateBrowserEntryPointContents()
    {
        return """
    using Engine.Hosting.Browser;
    using Engine.Runtime;
    using System.Runtime.InteropServices.JavaScript;
    using System.Runtime.Versioning;

    namespace GameProject.Browser;

    [SupportedOSPlatform("browser")]
    public static partial class BrowserEntryPoint
    {
        private static BrowserGameHostSession? _session;
        private static bool _starting;

        [JSExport]
        public static async Task StartAsync()
        {
            if (_starting)
            {
                throw new InvalidOperationException(
                    "Browser game startup is already in progress.");
            }

            if (_session is { IsShutdown: false })
            {
                throw new InvalidOperationException(
                    "Browser game is already running.");
            }

            _session = null;
            _starting = true;

            try
            {
                _session = await BrowserGameHost.StartAsync(
                    runtime => new BrowserGame(runtime),
                    new BrowserGraphicsOptions
                    {
                        CanvasElementId = "game-canvas",
                        WebGLModuleUrl =
                            "/_content/Engine.Graphics.WebGL/webgl.js"
                    });
            }
            finally
            {
                _starting = false;
            }
        }

        [JSExport]
        public static bool Frame(double deltaSeconds)
        {
            var session = _session;

            if (session is null || session.IsShutdown)
            {
                return false;
            }

            return session.Frame(deltaSeconds);
        }

        [JSExport]
        public static void Stop()
        {
            var session = _session;
            _session = null;

            session?.Shutdown();
        }
    }
    """ + Environment.NewLine;
    }

    private static string CreateBrowserGameContents()
    {
        return """
    using Engine.Runtime;

    namespace GameProject;

    internal sealed class BrowserGame : EngineGame
    {
        public BrowserGame(EngineRuntime runtime)
            : base(runtime)
        {
        }

        protected override void OnInitialize()
        {
            Console.WriteLine(
                "VibeEngine2 Browser game initialized.");
        }

        protected override void OnShutdown()
        {
            Console.WriteLine(
                "VibeEngine2 Browser game stopped.");
        }
    }
    """ + Environment.NewLine;
    }

    private static string CreateBrowserIndexContents(string projectName)
    {
        var title = System.Net.WebUtility.HtmlEncode(projectName);

        return $$"""
    <!DOCTYPE html>
    <html lang="en">
    <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{{title}}</title>
        <link rel="stylesheet" href="./styles.css">
        <script type="module" src="./main.js"></script>
    </head>
    <body>
        <header class="toolbar">
            <div class="title">{{title}}</div>

            <div class="controls">
                <button id="start-button">Start</button>
                <button id="stop-button" disabled>Stop</button>
                <span id="status">Stopped</span>
            </div>
        </header>

        <main>
            <canvas id="game-canvas"></canvas>
        </main>

        <pre id="error-output" hidden></pre>
    </body>
    </html>
    """ + Environment.NewLine;
    }

    private static string CreateBrowserMainJsContents()
    {
        return """
    import { dotnet } from "./_framework/dotnet.js";

    const startButton = document.getElementById("start-button");
    const stopButton = document.getElementById("stop-button");
    const statusElement = document.getElementById("status");
    const errorOutput = document.getElementById("error-output");

    let browserEntryPoint = null;
    let runtimePromise = null;

    let animationFrameId = 0;
    let running = false;
    let previousTimestamp = null;

    function setStatus(value) {
        statusElement.textContent = value;
    }

    function showError(error) {
        console.error(error);

        errorOutput.hidden = false;
        errorOutput.textContent = error?.stack ?? String(error);

        setStatus("Error");
    }

    function clearError() {
        errorOutput.hidden = true;
        errorOutput.textContent = "";
    }

    async function getBrowserEntryPoint() {
        if (!runtimePromise) {
            runtimePromise = (async () => {
                const runtime = await dotnet.create();
                const config = runtime.getConfig();

                const assemblyExports =
                    await runtime.getAssemblyExports(
                        config.mainAssemblyName);

                return assemblyExports.GameProject
                    .Browser.BrowserEntryPoint;
            })();
        }

        return runtimePromise;
    }

    function stopAnimationLoop() {
        running = false;
        previousTimestamp = null;

        if (animationFrameId !== 0) {
            cancelAnimationFrame(animationFrameId);
            animationFrameId = 0;
        }
    }

    function stopGame() {
        stopAnimationLoop();

        try {
            browserEntryPoint?.Stop();
        }
        catch (error) {
            showError(error);
        }

        startButton.disabled = false;
        stopButton.disabled = true;

        if (errorOutput.hidden) {
            setStatus("Stopped");
        }
    }

    function frame(timestamp) {
        animationFrameId = 0;

        if (!running) {
            return;
        }

        const deltaSeconds = previousTimestamp === null
            ? 0
            : (timestamp - previousTimestamp) / 1000;

        previousTimestamp = timestamp;

        try {
            const keepRunning =
                browserEntryPoint.Frame(deltaSeconds);

            if (!keepRunning) {
                stopGame();
                return;
            }
        }
        catch (error) {
            stopAnimationLoop();

            try {
                browserEntryPoint?.Stop();
            }
            catch {
                // Preserve the original frame error.
            }

            startButton.disabled = false;
            stopButton.disabled = true;

            showError(error);
            return;
        }

        animationFrameId = requestAnimationFrame(frame);
    }

    async function startGame() {
        startButton.disabled = true;
        clearError();
        setStatus("Starting...");

        try {
            browserEntryPoint ??=
                await getBrowserEntryPoint();

            await browserEntryPoint.StartAsync();

            previousTimestamp = null;
            running = true;

            stopButton.disabled = false;
            setStatus("Running");

            animationFrameId = requestAnimationFrame(frame);
        }
        catch (error) {
            running = false;

            startButton.disabled = false;
            stopButton.disabled = true;

            showError(error);
        }
    }

    startButton.addEventListener("click", startGame);
    stopButton.addEventListener("click", stopGame);

    window.addEventListener("pagehide", stopGame);
    """ + Environment.NewLine;
    }

    private static string CreateBrowserStylesContents()
    {
        return """
    * {
        box-sizing: border-box;
    }

    html,
    body {
        width: 100%;
        height: 100%;
        margin: 0;
    }

    body {
        display: grid;
        grid-template-rows: 48px minmax(0, 1fr);
        overflow: hidden;
        background: #17191e;
        color: #e5e7eb;
        font-family: Arial, sans-serif;
    }

    .toolbar {
        display: flex;
        align-items: center;
        justify-content: space-between;
        padding: 0 16px;
        background: #242830;
        border-bottom: 1px solid #383d46;
    }

    .title {
        font-weight: 600;
    }

    .controls {
        display: flex;
        align-items: center;
        gap: 8px;
    }

    button {
        padding: 6px 14px;
        border: 1px solid #505866;
        border-radius: 4px;
        background: #343a46;
        color: white;
        cursor: pointer;
    }

    button:disabled {
        opacity: 0.4;
        cursor: default;
    }

    #status {
        min-width: 90px;
        margin-left: 8px;
        color: #aab3c1;
        font-size: 13px;
    }

    main {
        min-height: 0;
        min-width: 0;
        position: relative;
    }

    #game-canvas {
        display: block;
        width: 100%;
        height: 100%;
        touch-action: none;
    }

    #error-output {
        position: absolute;
        left: 16px;
        right: 16px;
        bottom: 16px;
        max-height: 30%;
        overflow: auto;
        padding: 12px;
        background: #401f25;
        color: #ffb8bd;
        white-space: pre-wrap;
    }
    """ + Environment.NewLine;
    }

    private static string CreateBrowserServeScriptContents()
    {
        return """
    [CmdletBinding()]
    param(
        [ValidateSet("Debug", "Release")]
        [string]$Configuration = "Debug",

        [ValidateRange(1, 65535)]
        [int]$Port = 8090
    )

    $ErrorActionPreference = "Stop"

    $projects = @(
        Get-ChildItem `
            -LiteralPath $PSScriptRoot `
            -Filter "*.csproj" `
            -File
    )

    if ($projects.Count -ne 1) {
        throw "Expected exactly one project file in $PSScriptRoot"
    }

    $project = $projects[0].FullName

    Write-Host "`n=== Publishing Browser Game ===" -ForegroundColor Cyan

    & dotnet publish $project -c $Configuration

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE"
    }

    $site = Join-Path `
        $PSScriptRoot `
        "bin\$Configuration\net8.0\publish\wwwroot"

    if (-not (Test-Path -LiteralPath $site -PathType Container)) {
        throw "Published wwwroot not found: $site"
    }

    $requiredFiles = @(
        "index.html",
        "main.js",
        "_framework/dotnet.js",
        "_framework/dotnet.native.wasm",
        "_content/Engine.Graphics.WebGL/webgl.js",
        "_content/Engine.Hosting.Browser/browser-input.js"
    )

    Write-Host "`n=== Checking published files ===" -ForegroundColor Cyan

    $check = foreach ($file in $requiredFiles) {
        [PSCustomObject]@{
            File   = $file
            Exists = Test-Path -LiteralPath (Join-Path $site $file)
        }
    }

    $check | Format-Table -AutoSize

    $missing = @($check | Where-Object { -not $_.Exists })

    if ($missing.Count -gt 0) {
        throw "Published site is incomplete. Missing files: $($missing.File -join ', ')"
    }

    Write-Host "`n=== Starting HTTP server ===" -ForegroundColor Cyan
    Write-Host "URL: http://localhost:$Port/"
    Write-Host "Root: $site"
    Write-Host "Press Ctrl+C to stop the server.`n"

    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = "Continue"

    try {
        if (Get-Command py -ErrorAction SilentlyContinue) {
            py -m http.server $Port --directory $site
        }
        elseif (Get-Command python -ErrorAction SilentlyContinue) {
            python -m http.server $Port --directory $site
        }
        else {
            throw "Python launcher not found. Install Python or add it to PATH."
        }
    }
    finally {
        $ErrorActionPreference = $previousPreference
    }
    """ + Environment.NewLine;
    }

    private static string[] GetBrowserRuntimeAssemblies(
        string directory)
    {
        var frameworkDirectory = Path.Combine(
            directory,
            "_framework");

        if (!Directory.Exists(frameworkDirectory))
        {
            return Array.Empty<string>();
        }

        return Directory
            .GetFiles(
                frameworkDirectory,
                "Engine.*.dll",
                SearchOption.TopDirectoryOnly)
            .Where(IsManagedAssembly)
            .OrderBy(
                Path.GetFileName,
                StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string[] GetBrowserRuntimeReferenceAssemblies(
    string directory)
    {
        var referenceDirectory = Path.Combine(
            directory,
            "Engine.Reference");

        if (!Directory.Exists(referenceDirectory))
        {
            return Array.Empty<string>();
        }

        return Directory
            .GetFiles(
                referenceDirectory,
                "Engine.*.dll",
                SearchOption.TopDirectoryOnly)
            .Where(IsManagedAssembly)
            .OrderBy(
                Path.GetFileName,
                StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string CreateGameContents()
    {
        return """
    using Engine.Core.Math;
    using Engine.Graphics.Commands;
    using Engine.Graphics.DebugGraphics;
    using Engine.Runtime;

    namespace GameProject;

    internal sealed class GameMain : EngineGame
    {
        public GameMain(EngineRuntime runtime)
            : base(runtime)
        {
        }

        protected override void OnInitialize()
        {
            Console.WriteLine(
                "VibeEngine2 game initialized.");
        }

        protected override void OnRender(
            double interpolationAlpha)
        {
            Runtime.Services.Graphics.Submit(
                new DrawDebugTextCommand(
                    "VibeEngine2 game is running",
                    new Vector2(24.0f, 24.0f),
                    DebugColor.White,
                    2.0f,
                    DebugRenderSpace.Screen));
        }

        protected override void OnShutdown()
        {
            Console.WriteLine(
                "VibeEngine2 game stopped.");
        }
    }
    """ + Environment.NewLine;
    }

    private static void CopyDirectory(
        string sourceDirectory,
        string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);

        foreach (var file in Directory.EnumerateFiles(
                     sourceDirectory,
                     "*",
                     SearchOption.AllDirectories))
        {
            var relativePath =
                Path.GetRelativePath(
                    sourceDirectory,
                    file);

            var destinationFile =
                Path.Combine(
                    destinationDirectory,
                    relativePath);

            var destinationParent =
                Path.GetDirectoryName(destinationFile);

            if (!string.IsNullOrWhiteSpace(destinationParent))
            {
                Directory.CreateDirectory(destinationParent);
            }

            File.Copy(
                file,
                destinationFile);
        }
    }

    private static string EscapeCSharpString(
        string value)
    {
        return value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
    }

    private static string XmlEscape(
        string value)
    {
        return value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&apos;", StringComparison.Ordinal);
    }

    private static void ValidateProjectName(string name)
    {
        if (name is "." or ".." ||
            name.EndsWith(' ') ||
            name.EndsWith('.') ||
            name.Any(character =>
                char.IsControl(character) ||
                Path.GetInvalidFileNameChars().Contains(character)))
        {
            throw new ArgumentException(
                "Project name contains characters that are not valid in a folder name.");
        }
    }

    private static void WriteFile(
        string path,
        string contents)
    {
        File.WriteAllText(
            path,
            contents,
            new UTF8Encoding(
                encoderShouldEmitUTF8Identifier: false));
    }

    private static string CreateSolutionContents(
        string name,
        string projectFileName)
    {
        const string projectTypeGuid =
            "{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}";

        var projectGuid =
            Guid.NewGuid()
                .ToString("B")
                .ToUpperInvariant();

        var lines = new[]
        {
            "Microsoft Visual Studio Solution File, Format Version 12.00",
            "# Visual Studio Version 17",
            "VisualStudioVersion = 17.0.31903.59",
            "MinimumVisualStudioVersion = 10.0.40219.1",

            $"Project(\"{projectTypeGuid}\") = \"{name}\", \"{projectFileName}\", \"{projectGuid}\"",
            "EndProject",

            "Global",
            "\tGlobalSection(SolutionConfigurationPlatforms) = preSolution",
            "\t\tDebug|Any CPU = Debug|Any CPU",
            "\t\tRelease|Any CPU = Release|Any CPU",
            "\tEndGlobalSection",

            "\tGlobalSection(ProjectConfigurationPlatforms) = postSolution",
            $"\t\t{projectGuid}.Debug|Any CPU.ActiveCfg = Debug|Any CPU",
            $"\t\t{projectGuid}.Debug|Any CPU.Build.0 = Debug|Any CPU",
            $"\t\t{projectGuid}.Release|Any CPU.ActiveCfg = Release|Any CPU",
            $"\t\t{projectGuid}.Release|Any CPU.Build.0 = Release|Any CPU",
            "\tEndGlobalSection",
            "EndGlobal"
        };

        return string.Join(
            Environment.NewLine,
            lines) + Environment.NewLine;
    }

    private static bool PathsEqual(
        string left,
        string right)
    {
        return string.Equals(
            left,
            right,
            OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal);
    }
}
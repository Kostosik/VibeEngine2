using BuildTools.Core.Runtime;
using Engine.Editor.Projects;

namespace Engine.Tests.Editor;

public sealed class ProjectCreationServiceTests
{
    [Fact]
    public void Create_WhenRuntimeCopyFails_RemovesStagingDirectoryAndDoesNotPublishPartialProject()
    {
        using var root = new TemporaryDirectory();

        var runtimeDirectory = Path.Combine(root.Path, "Runtime");
        Directory.CreateDirectory(runtimeDirectory);

        foreach (var assemblyName in EngineRuntimeBuilder.RequiredAssemblies)
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, assemblyName),
                "test");
        }

        // Файл существует, но не разрешает другим процессам читать его.
        var lockedFilePath = Path.Combine(runtimeDirectory, "Locked.dll");
        File.WriteAllText(lockedFilePath, "locked");

        using var lockedFile = new FileStream(
            lockedFilePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.None);

        var parentDirectory = Path.Combine(root.Path, "Projects");
        var projectDirectory = Path.Combine(parentDirectory, "MyGame");

        var service = new ProjectCreationService(runtimeDirectory);

        var exception = Record.Exception(() => service.Create(
            new ProjectCreationRequest(
                "MyGame",
                parentDirectory,
                projectDirectory)));

        Assert.NotNull(exception);

        Assert.True(
            exception is IOException or UnauthorizedAccessException,
            $"Unexpected exception type: {exception.GetType().FullName}");

        // Незавершённый проект не должен появиться по целевому пути.
        Assert.False(Directory.Exists(projectDirectory));
        Assert.False(File.Exists(projectDirectory));

        // Временная директория должна быть удалена после ошибки.
        Assert.Empty(
            Directory.EnumerateDirectories(
                parentDirectory,
                ".vibeengine-project-*.tmp",
                SearchOption.TopDirectoryOnly));
    }

    [Fact]
    public void Create_CreatesMissingParentDirectories()
    {
        using var root = new TemporaryDirectory();

        var runtimeDirectory =
            Path.Combine(root.Path, "Runtime");

        Directory.CreateDirectory(runtimeDirectory);

        foreach (var assemblyName in EngineRuntimeBuilder.RequiredAssemblies)
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, assemblyName),
                "test");
        }

        var parentDirectory =
            Path.Combine(
                root.Path,
                "NewParent",
                "Nested");

        var projectDirectory =
            Path.Combine(
                parentDirectory,
                "MyGame");

        var request = new ProjectCreationRequest(
            "MyGame",
            parentDirectory,
            projectDirectory);

        var service =
            new ProjectCreationService(runtimeDirectory);

        var createdDirectory =
            service.Create(request);

        Assert.Equal(
            Path.GetFullPath(projectDirectory),
            createdDirectory);

        Assert.True(
            Directory.Exists(parentDirectory));

        Assert.True(
            File.Exists(
                Path.Combine(
                    projectDirectory,
                    "MyGame.csproj")));

        Assert.True(
            File.Exists(
                Path.Combine(
                    projectDirectory,
                    "MyGame.vibeproject")));
    }

    [Fact]
    public void Create_RejectsMissingRootDirectory()
    {
        using var root = new TemporaryDirectory();

        var parentDirectory =
            Path.Combine(
                root.Path,
                "NewParent");

        var projectDirectory =
            Path.Combine(
                parentDirectory,
                "MyGame");

        var request = new ProjectCreationRequest(
            "MyGame",
            parentDirectory,
            projectDirectory);

        var service =
            new ProjectCreationService(
                rootDirectoryExists: static _ => false);

        Assert.Throws<DirectoryNotFoundException>(
            () => service.Create(request));

        Assert.False(
            Directory.Exists(parentDirectory));
    }

    [Fact]
    public void Create_EcsTemplate_CreatesEcsScaffold()
    {
        using var root = new TemporaryDirectory();

        var runtimeDirectory =
            Path.Combine(root.Path, "Runtime");

        Directory.CreateDirectory(runtimeDirectory);

        foreach (var assemblyName in EngineRuntimeBuilder.RequiredAssemblies)
        {
            File.WriteAllText(
                Path.Combine(runtimeDirectory, assemblyName),
                "test");
        }

        var parentDirectory =
            Path.Combine(root.Path, "Projects");

        var projectDirectory =
            Path.Combine(parentDirectory, "MyGame");

        var service =
            new ProjectCreationService(runtimeDirectory);

        service.Create(
            new ProjectCreationRequest(
                "MyGame",
                parentDirectory,
                projectDirectory,
                TemplateId: "ecs"));

        Assert.True(
            File.Exists(
                Path.Combine(
                    projectDirectory,
                    "Components",
                    "ExampleComponent.cs")));

        Assert.True(
            File.Exists(
                Path.Combine(
                    projectDirectory,
                    "Systems",
                    "ExampleSystem.cs")));

        var gameMain = File.ReadAllText(
            Path.Combine(projectDirectory, "GameMain.cs"));

        Assert.Contains("Runtime.EcsWorld", gameMain);
        Assert.Contains("SystemPhase.Update", gameMain);

        Assert.False(
            File.Exists(
                Path.Combine(
                    projectDirectory,
                    "Assets",
                    "Scenes",
                    "Main.world")));

        var manifest = File.ReadAllText(
            Path.Combine(
                projectDirectory,
                "MyGame.vibeproject"));

        Assert.False(
            manifest.Contains(
                "\"startupScene\"",
                StringComparison.OrdinalIgnoreCase));
    }


    [Fact]
    public void Create_BrowserTemplate_CreatesBrowserProjectScaffold()
    {
        using var root = new TemporaryDirectory();
        var runtimeDirectory = CreateBrowserRuntime(root.Path);
        var parentDirectory = Path.Combine(root.Path, "Projects");
        var projectDirectory = Path.Combine(parentDirectory, "BrowserGame");

        var service = new ProjectCreationService(
            browserRuntimeDirectory: runtimeDirectory);

        service.Create(new ProjectCreationRequest(
            "BrowserGame", parentDirectory, projectDirectory, TemplateId: "browser"));

        Assert.True(File.Exists(Path.Combine(projectDirectory, "BrowserGame.csproj")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "BrowserGame.vibeproject")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "BrowserGame.sln")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "Program.cs")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "BrowserEntryPoint.cs")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "BrowserGame.cs")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "serve.ps1")));

        Assert.True(File.Exists(Path.Combine(projectDirectory, "Engine", "Engine.Core.dll")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "Engine", "Engine.Hosting.Browser.dll")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "Engine", "Engine.Graphics.WebGL.dll")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "Engine", "Engine.Content.Browser.dll")));

        Assert.True(File.Exists(Path.Combine(projectDirectory, "wwwroot", "index.html")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "wwwroot", "main.js")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "wwwroot", "styles.css")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "wwwroot", "_content", "Engine.Graphics.WebGL", "webgl.js")));
        Assert.True(File.Exists(Path.Combine(projectDirectory, "wwwroot", "_content", "Engine.Hosting.Browser", "browser-input.js")));

        var projectFile = File.ReadAllText(Path.Combine(projectDirectory, "BrowserGame.csproj"));
        Assert.Contains("<Project Sdk=\"Microsoft.NET.Sdk.WebAssembly\">", projectFile);
        Assert.Contains(
            "<_VibeEngineAssembly Include=\"Engine\\Engine.Hosting.Browser.dll\" />",
            projectFile);

        Assert.Contains(
            "<Reference Include=\"@(_VibeEngineAssembly->'%(FullPath)')\">",
            projectFile);

        Assert.Contains("<Private>true</Private>", projectFile);
        Assert.DoesNotContain("<HintPath>", projectFile);
        Assert.DoesNotContain("WasmAssembliesToBundle", projectFile);
        Assert.Contains("<Private>true</Private>", projectFile);
        Assert.DoesNotContain("<HintPath>", projectFile);
        Assert.DoesNotContain("WasmAssembliesToBundle", projectFile);
        Assert.DoesNotContain("EnableDefaultWasmAssembliesToBundle", projectFile);

        Assert.False(
            Directory.Exists(
                Path.Combine(projectDirectory, "Engine.Reference")));
        Assert.DoesNotContain("Engine.Hosting.Desktop", projectFile);

        var entryPoint = File.ReadAllText(Path.Combine(projectDirectory, "BrowserEntryPoint.cs"));
        Assert.Contains("GameProject.Browser", entryPoint);
        Assert.Contains("[JSExport]", entryPoint);

        var mainJs = File.ReadAllText(Path.Combine(projectDirectory, "wwwroot", "main.js"));
        Assert.Contains("assemblyExports.GameProject", mainJs);
        Assert.False(File.Exists(Path.Combine(projectDirectory, "GameMain.cs")));
    }

    [Fact]
    public void Create_BrowserTemplate_RejectsIncompleteRuntimeBeforeCreatingParentDirectory()
    {
        using var root = new TemporaryDirectory();
        var runtimeDirectory = Path.Combine(root.Path, "BrowserRuntime");
        Directory.CreateDirectory(runtimeDirectory);

        var parentDirectory = Path.Combine(root.Path, "Projects");
        var projectDirectory = Path.Combine(parentDirectory, "BrowserGame");

        var service = new ProjectCreationService(
            browserRuntimeDirectory: runtimeDirectory);

        Assert.Throws<DirectoryNotFoundException>(() =>
            service.Create(new ProjectCreationRequest(
                "BrowserGame", parentDirectory, projectDirectory, TemplateId: "browser")));

        Assert.False(Directory.Exists(parentDirectory));
        Assert.False(Directory.Exists(projectDirectory));
    }

    private static string CreateBrowserRuntime(string rootDirectory)
    {
        var runtimeDirectory = Path.Combine(
            rootDirectory,
            "BrowserRuntime");

        var frameworkDirectory = Path.Combine(
            runtimeDirectory,
            "_framework");

        var engineDirectory = Path.Combine(
            runtimeDirectory,
            "Engine");

        var referenceDirectory = Path.Combine(
            runtimeDirectory,
            "Engine.Reference");

        Directory.CreateDirectory(frameworkDirectory);
        Directory.CreateDirectory(engineDirectory);
        Directory.CreateDirectory(referenceDirectory);

        // Используем настоящую managed DLL тестовой сборки.
        // Этот тест проверяет создание структуры проекта,
        // а не компиляцию игровых зависимостей.
        var testAssembly = typeof(ProjectCreationServiceTests).Assembly.Location;

        var identity = System.Reflection.AssemblyName.GetAssemblyName(
            testAssembly);

        var assemblyNames = new[]
        {
        "Engine.Core.dll",
        "Engine.Content.dll",
        "Engine.Content.Browser.dll",
        "Engine.Camera.dll",
        "Engine.Graphics.dll",
        "Engine.Graphics2D.dll",
        "Engine.Input.dll",
        "Engine.Runtime.dll",
        "Engine.Hosting.Browser.dll",
        "Engine.Graphics.WebGL.dll",
        "SharpGLTF.Core.dll",
        "StbiSharp.dll"
    };

        var compileReferences =
            new List<BrowserRuntimeAssembly>();

        var runtimeAssemblies =
            new List<BrowserRuntimeAssembly>();

        foreach (var assemblyName in assemblyNames)
        {
            // Browser framework files.
            File.Copy(
                testAssembly,
                Path.Combine(frameworkDirectory, assemblyName));

            // Runtime distribution.
            File.Copy(
                testAssembly,
                Path.Combine(engineDirectory, assemblyName));

            // Compile-time references.
            File.Copy(
                testAssembly,
                Path.Combine(referenceDirectory, assemblyName));

            compileReferences.Add(
                new BrowserRuntimeAssembly(
                    identity.Name!,
                    identity.FullName!,
                    $"Engine.Reference/{assemblyName}"));

            runtimeAssemblies.Add(
                new BrowserRuntimeAssembly(
                    identity.Name!,
                    identity.FullName!,
                    $"Engine/{assemblyName}"));
        }

        // Create Browser Runtime manifest.
        var manifest = new BrowserRuntimeManifest
        {
            CompileReferences = compileReferences,
            RuntimeAssemblies = runtimeAssemblies
        };

        manifest.Save(runtimeDirectory);

        WriteBrowserRuntimeFile(
            runtimeDirectory,
            "_framework/dotnet.js");

        WriteBrowserRuntimeFile(
            runtimeDirectory,
            "_framework/dotnet.native.wasm");

        WriteBrowserRuntimeFile(
            runtimeDirectory,
            "_content/Engine.Graphics.WebGL/webgl.js");

        WriteBrowserRuntimeFile(
            runtimeDirectory,
            "_content/Engine.Hosting.Browser/browser-input.js");

        return runtimeDirectory;
    }

    private static void WriteBrowserRuntimeFile(
        string runtimeDirectory,
        string relativePath)
    {
        var path = Path.Combine(
            runtimeDirectory,
            relativePath.Replace('/', Path.DirectorySeparatorChar));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "test");
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly DirectoryInfo _directory =
            Directory.CreateTempSubdirectory();

        public string Path => _directory.FullName;

        public void Dispose()
        {
            if (_directory.Exists)
            {
                _directory.Delete(recursive: true);
            }
        }
    }
}
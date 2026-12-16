
using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace BuildTools.Core.Runtime;

public static class BrowserRuntimeBuilder
{
    private const string IntegrationProject =
        "Game.Browser.Integration/Game.Browser.Integration.csproj";

    private static readonly string[] RequiredFiles =
    {
        "_framework/dotnet.js",
        "_framework/dotnet.native.wasm",

        "_framework/Engine.Core.dll",
        "_framework/Engine.Camera.dll",
        "_framework/Engine.Graphics.dll",
        "_framework/Engine.Graphics2D.dll",
        "_framework/Engine.Input.dll",
        "_framework/Engine.Runtime.dll",
        "_framework/Engine.Hosting.Browser.dll",
        "_framework/Engine.Graphics.WebGL.dll",

        "_content/Engine.Graphics.WebGL/webgl.js",
        "_content/Engine.Hosting.Browser/browser-input.js"
    };

    private static readonly SemaphoreSlim BuildLock = new(1, 1);

    public static IReadOnlyList<string> GetMissingFiles(
        string directory)
    {
        var missing = RequiredFiles
            .Where(file => !File.Exists(
                Path.Combine(
                    directory,
                    file.Replace('/', Path.DirectorySeparatorChar))))
            .ToList();

        var manifestPath = Path.Combine(
    directory,
    "BrowserRuntimeManifest.json");

        if (!File.Exists(manifestPath))
        {
            missing.Add("BrowserRuntimeManifest.json");
        }
        else
        {
            try
            {
                _ = BrowserRuntimeManifest.Load(directory);
            }
            catch (Exception exception) when (
                exception is IOException
                    or InvalidDataException
                    or System.Text.Json.JsonException
                    or BadImageFormatException)
            {
                missing.Add(
                    $"BrowserRuntimeManifest.json: {exception.Message}");
            }
        }

        var frameworkDirectory = Path.Combine(
            directory,
            "_framework");

        if (!Directory.Exists(frameworkDirectory))
        {
            return missing;
        }

        var runtimeAssemblies = Directory.GetFiles(
            frameworkDirectory,
            "Engine.*.dll",
            SearchOption.TopDirectoryOnly);

        if (runtimeAssemblies.Length == 0)
        {
            missing.Add("_framework/Engine.*.dll");
            return missing;
        }

        var referenceDirectory = Path.Combine(
            directory,
            "Engine.Reference");

        foreach (var assembly in runtimeAssemblies)
        {
            var fileName = Path.GetFileName(assembly);

            if (!File.Exists(Path.Combine(referenceDirectory, fileName)))
            {
                missing.Add($"Engine.Reference/{fileName}");
            }
        }

        return missing;
    }

    public static bool ContainsRequiredFiles(string directory)
    {
        return Directory.Exists(directory)
               && GetMissingFiles(directory).Count == 0;
    }

    public static async Task BuildAsync(
        string sourceRoot,
        string outputDirectory,
        string configuration = "Release",
        Action<string, bool>? onOutput = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        if (configuration is not ("Debug" or "Release"))
        {
            throw new ArgumentException(
                "Configuration must be Debug or Release.",
                nameof(configuration));
        }

        sourceRoot = Path.GetFullPath(sourceRoot);
        outputDirectory = Path.GetFullPath(outputDirectory);

        var projectPath = Path.Combine(
            sourceRoot,
            IntegrationProject);

        if (!File.Exists(projectPath))
        {
            throw new FileNotFoundException(
                "Browser integration project was not found.",
                projectPath);
        }

        await BuildLock.WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var parent = Path.GetDirectoryName(outputDirectory)
                ?? throw new InvalidOperationException(
                    "Cannot determine output parent directory.");

            Directory.CreateDirectory(parent);

            var workspace = Path.Combine(
                parent,
                $".BrowserRuntimeBuild-{Guid.NewGuid():N}");

            Directory.CreateDirectory(workspace);

            var inventoryFile = Path.Combine(
                workspace,
                "browser-runtime.items");

            var inventoryTargetsFile = Path.Combine(
                workspace,
                "BrowserRuntimeInventory.targets");

            CopyInventoryTargets(inventoryTargetsFile);

            var publishDirectory = Path.Combine(
                workspace,
                "publish");

            var runtimeDirectory = Path.Combine(
                workspace,
                "runtime");

            Directory.CreateDirectory(publishDirectory);
            Directory.CreateDirectory(runtimeDirectory);

            try
            {
                onOutput?.Invoke(
                    "Publishing Browser Integration...",
                    false);

                await PublishAsync(
                    sourceRoot,
                    projectPath,
                    publishDirectory,
                    configuration,
                    inventoryFile,
                    inventoryTargetsFile,
                    onOutput,
                    cancellationToken).ConfigureAwait(false);

                var publishedSite = Path.Combine(
                    publishDirectory,
                    "wwwroot");

                if (!Directory.Exists(publishedSite))
                {
                    throw new DirectoryNotFoundException(
                        $"Published wwwroot was not found: {publishedSite}");
                }

                CopyDirectory(
                    Path.Combine(publishedSite, "_framework"),
                    Path.Combine(runtimeDirectory, "_framework"));

                CopyDirectory(
                    Path.Combine(publishedSite, "_content"),
                    Path.Combine(runtimeDirectory, "_content"));

                var manifest = CreateRuntimeManifest(
                    inventoryFile,
                    Path.Combine(publishedSite, "_framework"),
                    runtimeDirectory);

                manifest.Save(runtimeDirectory);

                var missing = GetMissingFiles(runtimeDirectory);

                if (missing.Count > 0)
                {
                    throw new InvalidOperationException(
                        "Browser runtime is incomplete. Missing files: "
                        + string.Join(", ", missing));
                }

                EngineRuntimeBuilder.InstallDirectory(
                    runtimeDirectory,
                    outputDirectory);

                onOutput?.Invoke(
                    $"Browser runtime is ready: {outputDirectory}",
                    false);
            }
            finally
            {
                TryDeleteDirectory(workspace);
            }
        }
        finally
        {
            BuildLock.Release();
        }
    }

    private static async Task PublishAsync(
        string sourceRoot,
        string projectPath,
        string outputDirectory,
        string configuration,
        string inventoryFile,
        string inventoryTargetsFile,
        Action<string, bool>? onOutput,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = sourceRoot,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };

        startInfo.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";

        startInfo.ArgumentList.Add("publish");
        startInfo.ArgumentList.Add(projectPath);
        startInfo.ArgumentList.Add("--configuration");
        startInfo.ArgumentList.Add(configuration);
        startInfo.ArgumentList.Add("--output");
        startInfo.ArgumentList.Add(outputDirectory);
        startInfo.ArgumentList.Add("-p:PublishTrimmed=false");
        startInfo.ArgumentList.Add("-p:ProduceReferenceAssembly=true");

        startInfo.ArgumentList.Add(
    "-p:RuntimeIdentifier=browser-wasm");

        startInfo.ArgumentList.Add(
            $"-p:VibeEngineInventoryProject={Path.GetFullPath(projectPath)}");

        startInfo.ArgumentList.Add(
            $"-p:VibeEngineInventoryFile={inventoryFile}");

        startInfo.ArgumentList.Add(
            $"-p:CustomAfterMicrosoftCommonTargets={inventoryTargetsFile}");

        using var process = new Process
        {
            StartInfo = startInfo
        };

        if (!process.Start())
        {
            throw new InvalidOperationException(
                "Failed to start Browser Integration publish.");
        }

        var log = new StringBuilder();
        var logLock = new object();

        async Task PumpAsync(
            StreamReader reader,
            bool isError)
        {
            while (await reader.ReadLineAsync().ConfigureAwait(false)
                   is { } line)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                lock (logLock)
                {
                    log.AppendLine(line);
                }

                onOutput?.Invoke(line, isError);
            }
        }

        var stdout = PumpAsync(process.StandardOutput, false);
        var stderr = PumpAsync(process.StandardError, true);

        using var registration = cancellationToken.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Process may have exited.
            }
        });

        try
        {
            await process.WaitForExitAsync(cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Process may have exited.
            }

            await process.WaitForExitAsync().ConfigureAwait(false);
            await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
            throw;
        }

        await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        if (process.ExitCode != 0)
        {
            string details;

            lock (logLock)
            {
                details = log.ToString();
            }

            throw new InvalidOperationException(
                $"Browser publish exited with code {process.ExitCode}."
                + Environment.NewLine
                + details);
        }
    }

    private static void CopyInventoryTargets(string destination)
    {
        const string resourceName =
            "BuildTools.Core.Runtime.BrowserRuntimeInventory.targets";

        using var resource = typeof(BrowserRuntimeBuilder)
            .Assembly
            .GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Embedded resource was not found: {resourceName}");

        using var output = File.Create(destination);

        resource.CopyTo(output);
    }

    private static BrowserRuntimeManifest CreateRuntimeManifest(
    string inventoryFile,
    string publishedFrameworkDirectory,
    string runtimeDirectory)
    {
        if (!File.Exists(inventoryFile))
        {
            throw new FileNotFoundException(
                "Browser dependency inventory was not generated.",
                inventoryFile);
        }

        var compileReferences = new Dictionary<string, BrowserRuntimeAssembly>(
            StringComparer.OrdinalIgnoreCase);

        var runtimeAssemblies = new Dictionary<string, BrowserRuntimeAssembly>(
            StringComparer.OrdinalIgnoreCase);

        var lines = File.ReadAllLines(inventoryFile);

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var parts = line.Split('|', 3);

            if (parts.Length < 2)
                throw new InvalidDataException(
                    $"Invalid dependency inventory entry: {line}");

            var source = Path.GetFullPath(parts[1]);

            if (!File.Exists(source))
                throw new FileNotFoundException(
                    "Resolved dependency was not found.",
                    source);

            if (!string.Equals(
                    Path.GetExtension(source),
                    ".dll",
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            AssemblyName identity;

            try
            {
                identity = AssemblyName.GetAssemblyName(source);
            }
            catch (BadImageFormatException)
            {
                // Native DLLs are not managed assembly references.
                continue;
            }

            if (string.IsNullOrWhiteSpace(identity.Name))
                continue;

            if (parts[0] == "C")
            {
                if (identity.Name.EndsWith(
                        ".resources",
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                AddCompileReference(
                    source,
                    identity,
                    runtimeDirectory,
                    compileReferences);
            }
            else if (parts[0] == "R")
            {
                var destinationSubPath =
                    parts.Length >= 3 && !string.IsNullOrWhiteSpace(parts[2])
                        ? parts[2]
                        : Path.GetFileName(source);

                AddRuntimeAssembly(
                    source,
                    identity,
                    destinationSubPath,
                    publishedFrameworkDirectory,
                    runtimeDirectory,
                    runtimeAssemblies);
            }
            else
            {
                throw new InvalidDataException(
                    $"Unknown dependency inventory type: {parts[0]}");
            }
        }

        if (compileReferences.Count == 0)
            throw new InvalidOperationException(
                "No compile-time browser dependencies were resolved.");

        if (runtimeAssemblies.Count == 0)
            throw new InvalidOperationException(
                "No runtime browser dependencies were resolved.");

        return new BrowserRuntimeManifest
        {
            CompileReferences = compileReferences.Values
                .OrderBy(x => x.AssemblyName, StringComparer.OrdinalIgnoreCase)
                .ToArray(),

            RuntimeAssemblies = runtimeAssemblies.Values
                .OrderBy(x => x.RelativePath, StringComparer.OrdinalIgnoreCase)
                .ToArray()
        };
    }

    private static void AddCompileReference(
    string source,
    AssemblyName identity,
    string runtimeDirectory,
    IDictionary<string, BrowserRuntimeAssembly> result)
    {
        var name = identity.Name!;

        var relativePath = $"Engine.Reference/{Path.GetFileName(source)}";

        var entry = new BrowserRuntimeAssembly(
            name,
            identity.FullName!,
            relativePath);

        if (result.TryGetValue(name, out var existing))
        {
            if (!string.Equals(
                    existing.AssemblyIdentity,
                    entry.AssemblyIdentity,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Conflicting compile references for '{name}'.");
            }

            return;
        }

        var destination = GetDistributionPath(
            runtimeDirectory,
            relativePath);

        Directory.CreateDirectory(
            Path.GetDirectoryName(destination)!);

        File.Copy(source, destination, overwrite: true);

        result.Add(name, entry);
    }

    private static void AddRuntimeAssembly(
        string source,
        AssemblyName identity,
        string destinationSubPath,
        string publishedFrameworkDirectory,
        string runtimeDirectory,
        IDictionary<string, BrowserRuntimeAssembly> result)
    {
        var normalizedSubPath = NormalizeRelativePath(
            destinationSubPath);

        var publishedPath = Path.Combine(
            publishedFrameworkDirectory,
            normalizedSubPath.Replace(
                '/',
                Path.DirectorySeparatorChar));

        if (!File.Exists(publishedPath))
        {
            var candidates = Directory.GetFiles(
                    publishedFrameworkDirectory,
                    Path.GetFileName(source),
                    SearchOption.AllDirectories)
                .Where(path => HasAssemblyIdentity(
                    path,
                    identity.FullName!))
                .ToArray();

            if (candidates.Length != 1)
            {
                throw new FileNotFoundException(
                    $"Published browser assembly was not found: " +
                    $"{destinationSubPath}");
            }

            publishedPath = candidates[0];

            normalizedSubPath = Path.GetRelativePath(
                    publishedFrameworkDirectory,
                    publishedPath)
                .Replace('\\', '/');
        }

        if (!HasAssemblyIdentity(
                publishedPath,
                identity.FullName!))
        {
            throw new InvalidDataException(
                $"Published assembly identity differs from resolved dependency: " +
                $"{identity.FullName}");
        }

        var relativePath = $"Engine/{normalizedSubPath}";

        var entry = new BrowserRuntimeAssembly(
            identity.Name!,
            identity.FullName!,
            relativePath);

        // A managed assembly can have only one selected runtime identity
        // for a given culture.
        var key = $"{identity.Name}|{identity.CultureName}";

        if (result.TryGetValue(key, out var existing))
        {
            if (!string.Equals(
                    existing.AssemblyIdentity,
                    entry.AssemblyIdentity,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Conflicting runtime assemblies: {identity.Name}");
            }

            return;
        }

        var destination = GetDistributionPath(
            runtimeDirectory,
            relativePath);

        Directory.CreateDirectory(
            Path.GetDirectoryName(destination)!);

        File.Copy(publishedPath, destination, overwrite: true);

        result.Add(key, entry);
    }

    private static string NormalizeRelativePath(string path)
    {
        var normalized = path.Replace('\\', '/');

        if (Path.IsPathRooted(path) ||
            normalized.Split('/').Any(
                part => part is "." or ".."))
        {
            throw new InvalidDataException(
                $"Invalid runtime destination path: {path}");
        }

        return normalized;
    }

    private static string GetDistributionPath(
        string root,
        string relativePath)
    {
        return Path.GetFullPath(
            Path.Combine(
                root,
                relativePath.Replace(
                    '/',
                    Path.DirectorySeparatorChar)));
    }

    private static bool HasAssemblyIdentity(
        string path,
        string expectedIdentity)
    {
        try
        {
            var actual = AssemblyName.GetAssemblyName(path);

            return string.Equals(
                actual.FullName,
                expectedIdentity,
                StringComparison.OrdinalIgnoreCase);
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    private static void CopyDirectory(
        string source,
        string destination)
    {
        if (!Directory.Exists(source))
        {
            throw new DirectoryNotFoundException(
                $"Required directory was not found: {source}");
        }

        Directory.CreateDirectory(destination);

        foreach (var file in Directory.EnumerateFiles(
                     source,
                     "*",
                     SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(source, file);
            var destinationFile = Path.Combine(destination, relativePath);

            Directory.CreateDirectory(
                Path.GetDirectoryName(destinationFile)!);

            File.Copy(file, destinationFile, overwrite: true);
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Preserve original build result.
        }
    }
}

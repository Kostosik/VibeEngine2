
using System.Diagnostics;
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
        return RequiredFiles
            .Where(file => !File.Exists(
                Path.Combine(
                    directory,
                    file.Replace('/', Path.DirectorySeparatorChar))))
            .ToArray();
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

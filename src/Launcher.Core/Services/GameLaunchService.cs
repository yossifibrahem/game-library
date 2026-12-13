using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using Launcher.Core.Models;

namespace Launcher.Core.Services;

public enum LaunchStatus { Ready, Started, AlreadyRunning, MissingFile, InvalidSettings, Cancelled, Failed }

public sealed record LaunchResult(LaunchStatus Status, string? Message = null, Task? Completion = null);
public sealed record GameStartInfo(string Target, string Arguments, string WorkingDirectory, bool RunAsAdmin, bool IsBatch);

public interface IGameProcess : IDisposable
{
    Task WaitForExitAsync();
}

public interface IProcessStarter
{
    IGameProcess Start(GameStartInfo startInfo);
}

public interface IGameLaunchService
{
    LaunchResult Check(Game game);
    LaunchResult Start(Game game, bool scriptConfirmed = false);
}

public sealed class GameLaunchService(IProcessStarter processStarter) : IGameLaunchService
{
    private readonly ConcurrentDictionary<Guid, byte> running = new();

    public LaunchResult Check(Game game) => Validate(game, out _);

    public LaunchResult Start(Game game, bool scriptConfirmed = false)
    {
        if (!running.TryAdd(game.Id, 0))
            return new(LaunchStatus.AlreadyRunning);

        var started = false;
        try
        {
            var result = Validate(game, out var startInfo);
            if (result.Status != LaunchStatus.Ready)
                return result;
            if (startInfo!.IsBatch && !scriptConfirmed)
                return new(LaunchStatus.Cancelled);

            var process = processStarter.Start(startInfo);
            var track = TrackAsync(game.Id, process);
            started = true;
            return new(LaunchStatus.Started, Completion: track);
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == 1223)
        {
            return new(LaunchStatus.Cancelled);
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException
            or UnauthorizedAccessException or ArgumentException)
        {
            return new(LaunchStatus.Failed, exception.Message);
        }
        finally
        {
            if (!started)
                running.TryRemove(game.Id, out _);
        }
    }

    private static LaunchResult Validate(Game game, out GameStartInfo? startInfo)
    {
        startInfo = null;
        try
        {
            var path = LaunchTarget.Normalize(game.LaunchPath);
            if (LaunchTarget.UsesStoreProtocol(game.Arguments))
                return new(LaunchStatus.InvalidSettings, "Store launcher protocols are unsupported.");
            if (!File.Exists(path))
                return new(LaunchStatus.MissingFile, path);
            var isBatch = Path.GetExtension(path).Equals(".bat", StringComparison.OrdinalIgnoreCase);
            if (isBatch && path.Contains('%'))
                return new(LaunchStatus.InvalidSettings, "Move this batch file to a path without percent signs before launching it.");
            var workingDirectory = string.IsNullOrWhiteSpace(game.WorkingDirectory)
                ? Path.GetDirectoryName(path)!
                : LaunchTarget.NormalizeDirectory(game.WorkingDirectory);
            if (!Directory.Exists(workingDirectory))
                return new(LaunchStatus.InvalidSettings, "The working folder is missing. Edit the game to choose another folder.");
            startInfo = new(path, game.Arguments, workingDirectory, game.RunAsAdmin, isBatch);
            return new(LaunchStatus.Ready);
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return new(LaunchStatus.InvalidSettings, exception.Message);
        }
    }

    private async Task TrackAsync(Guid id, IGameProcess process)
    {
        try
        {
            using (process)
                await process.WaitForExitAsync().ConfigureAwait(false);
        }
        finally
        {
            running.TryRemove(id, out _);
        }
    }
}

public sealed class WindowsProcessStarter : IProcessStarter
{
    public IGameProcess Start(GameStartInfo startInfo)
    {
        var options = CreateOptions(startInfo);
        return new WindowsGameProcess(Process.Start(options)
            ?? throw new InvalidOperationException("Windows did not return a process for this game."));
    }

    public static ProcessStartInfo CreateOptions(GameStartInfo startInfo)
    {
        var executable = startInfo.Target;
        var arguments = startInfo.Arguments;
        if (startInfo.IsBatch)
        {
            executable = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            // /s removes the outer pair, leaving the script path quoted. Disable AutoRun and delayed expansion.
            arguments = $"/d /s /v:off /c \"\"{startInfo.Target}\" {arguments}\"";
        }

        return new ProcessStartInfo(executable, arguments)
        {
            WorkingDirectory = startInfo.WorkingDirectory,
            UseShellExecute = startInfo.RunAsAdmin,
            Verb = startInfo.RunAsAdmin ? "runas" : ""
        };
    }

    private sealed class WindowsGameProcess(Process process) : IGameProcess
    {
        public Task WaitForExitAsync() => process.WaitForExitAsync();
        public void Dispose() => process.Dispose();
    }
}

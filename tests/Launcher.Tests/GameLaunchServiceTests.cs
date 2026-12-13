using System.ComponentModel;
using Launcher.Core.Models;
using Launcher.Core.Services;

namespace Launcher.Tests;

public sealed class GameLaunchServiceTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("CozyLauncher.Tests-").FullName;
    private readonly FakeStarter starter = new();

    [Theory]
    [InlineData("My_Soft-Game-Win64-Shipping.exe", "My Soft Game")]
    [InlineData("cozy.game.launcher.exe", "cozy game")]
    [InlineData("launcher.exe", "launcher")]
    public void SuggestsCleanTitle(string file, string expected) => Assert.Equal(expected, LaunchTarget.SuggestTitle(file));

    [Theory]
    [InlineData(@"C:\Games\Steam.url")]
    [InlineData("steam://rungameid/1")]
    [InlineData(@"\\server\share\game.exe")]
    [InlineData(@"C:\Games\未対応.lnk")]
    public void RejectsUnsupportedTargets(string path) => Assert.Throws<ArgumentException>(() => LaunchTarget.Normalize(path));

    [Fact]
    public async Task UsesTargetFolderIncludingAfterRelocating()
    {
        var service = new GameLaunchService(starter);
        var game = MakeGame("old/painter.exe") with { WorkingDirectory = "   " };
        var otherPath = MakeGame("new/painter.exe").LaunchPath;
        await StartAndExit(service, game);
        await StartAndExit(service, game with { LaunchPath = otherPath });
        Assert.Equal(Path.Combine(root, "old"), starter.Starts[0].WorkingDirectory);
        Assert.Equal(Path.Combine(root, "new"), starter.Starts[1].WorkingDirectory);
    }

    [Fact]
    public async Task KeepsExplicitFolderArgumentsAndElevation()
    {
        var service = new GameLaunchService(starter);
        var game = MakeGame("new/painter.exe") with { WorkingDirectory = root, RunAsAdmin = true, Arguments = "\"two words\" -MODE" };
        await StartAndExit(service, game);
        var info = Assert.Single(starter.Starts);
        Assert.Equal(root, info.WorkingDirectory);
        Assert.Equal(game.Arguments, info.Arguments);
        var windowsOptions = WindowsProcessStarter.CreateOptions(info);
        Assert.True(windowsOptions.UseShellExecute);
        Assert.Equal("runas", windowsOptions.Verb);
        Assert.Equal(game.LaunchPath, windowsOptions.FileName);
    }

    [Fact]
    public async Task BlocksOnlyTheSameGameAndAllowsRestartAfterExit()
    {
        var service = new GameLaunchService(starter);
        var game = MakeGame("painter.exe");
        var other = MakeGame("gardener.exe");
        var firstResult = service.Start(game);
        Assert.Equal(LaunchStatus.Started, firstResult.Status);
        Assert.Equal(LaunchStatus.AlreadyRunning, service.Start(game).Status);

        var otherResult = service.Start(other);
        Assert.Equal(LaunchStatus.Started, otherResult.Status);
        starter.Processes[0].Stop();
        await firstResult.Completion!;
        await StartAndExit(service, game);

        Assert.Equal(LaunchStatus.AlreadyRunning, service.Start(other).Status);
        starter.Processes[1].Stop();
        await otherResult.Completion!;
    }

    [Fact]
    public async Task BatchLaunchRequiresConfirmationAndKeepsThePathQuoted()
    {
        var service = new GameLaunchService(starter);
        var game = MakeGame("two words/script.bat") with { Arguments = "\"hello world\"" };
        Assert.Equal(LaunchStatus.Cancelled, service.Start(game).Status);
        Assert.Empty(starter.Starts);
        await StartAndExit(service, game, true);

        var options = WindowsProcessStarter.CreateOptions(Assert.Single(starter.Starts));
        Assert.EndsWith("cmd.exe", options.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal($"/d /s /v:off /c \"\"{game.LaunchPath}\" \"hello world\"\"", options.Arguments);
    }

    [Fact]
    public async Task WindowsBatchRunsInItsOwnFolderAndReceivesArguments()
    {
        var game = MakeGame("batch with spaces/test game.bat") with { Arguments = "\"hello world\"" };
        File.WriteAllLines(game.LaunchPath, ["@echo off", "echo %~1>result.txt"]);
        var result = new GameLaunchService(new WindowsProcessStarter()).Start(game, scriptConfirmed: true);
        Assert.Equal(LaunchStatus.Started, result.Status);
        await result.Completion!.WaitAsync(TimeSpan.FromSeconds(15));
        var output = Path.Combine(Path.GetDirectoryName(game.LaunchPath)!, "result.txt");
        Assert.Equal("hello world", File.ReadAllText(output).Trim());
    }

    [Fact]
    public async Task ReportsMissingFileBadWorkingFolderAndProtocol()
    {
        var service = new GameLaunchService(starter);
        var game = MakeGame("painter.exe");
        Assert.Equal(LaunchStatus.InvalidSettings, service.Start(game with { Arguments = "steam://rungameid/1" }).Status);
        Assert.Equal(LaunchStatus.InvalidSettings, service.Start(game with { WorkingDirectory = Path.Combine(root, "missing") }).Status);
        Assert.Equal(LaunchStatus.MissingFile, service.Start(game with { LaunchPath = Path.Combine(root, "missing.exe") }).Status);
        Assert.Empty(starter.Starts);
        await StartAndExit(service, game);
    }

    [Theory]
    [InlineData(1223, LaunchStatus.Cancelled)]
    [InlineData(5, LaunchStatus.Failed)]
    public async Task FailedOrCancelledStartAllowsRetry(int errorCode, LaunchStatus expected)
    {
        var service = new GameLaunchService(starter);
        var game = MakeGame("painter.exe");
        starter.Error = new Win32Exception(errorCode);
        Assert.Equal(expected, service.Start(game).Status);
        starter.Error = null;
        await StartAndExit(service, game);
    }

    private async Task StartAndExit(GameLaunchService service, Game game, bool confirmed = false)
    {
        var result = service.Start(game, confirmed);
        Assert.Equal(LaunchStatus.Started, result.Status);
        starter.Processes[^1].Stop();
        await result.Completion!;
    }

    private Game MakeGame(string fileName)
    {
        var path = Path.GetFullPath(Path.Combine(root, fileName));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return new Game { Title = fileName, LaunchPath = path };
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private sealed class FakeStarter : IProcessStarter
    {
        public Win32Exception? Error { get; set; }
        public List<GameStartInfo> Starts { get; } = [];
        public List<FakeProcess> Processes { get; } = [];

        public IGameProcess Start(GameStartInfo startInfo)
        {
            if (Error is not null)
                throw Error;
            Starts.Add(startInfo);
            var process = new FakeProcess();
            Processes.Add(process);
            return process;
        }
    }

    private sealed class FakeProcess : IGameProcess
    {
        private readonly TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task WaitForExitAsync() => exited.Task;
        public void Stop() => exited.SetResult();
        public void Dispose() { }
    }
}

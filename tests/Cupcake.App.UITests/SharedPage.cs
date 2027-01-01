using System.Diagnostics;

namespace Cupcake.App.UITests;

public static class SharedPage
{
    private const string Edge = @"Microsoft\Edge\Application\msedge.exe";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    public static async Task<string> ReadAsync(string address, CancellationToken cancellationToken)
    {
        var profile = Directory.CreateTempSubdirectory("cupcake-ui-edge-").FullName;
        try
        {
            var browser = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Edge);
            using var process = Process.Start(new ProcessStartInfo(
                browser,
                ["--headless=new", "--disable-gpu", "--no-first-run", $"--user-data-dir={profile}", "--virtual-time-budget=10000", "--dump-dom", address])
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            })!;
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            patience.CancelAfter(Patience);
            try
            {
                var errors = process.StandardError.ReadToEndAsync(patience.Token);
                var page = await process.StandardOutput.ReadToEndAsync(patience.Token);
                await errors;
                await process.WaitForExitAsync(patience.Token);
                return page;
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
                throw;
            }
        }
        finally
        {
            Remove(profile);
        }
    }

    private static void Remove(string profile)
    {
        try
        {
            Directory.Delete(profile, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
